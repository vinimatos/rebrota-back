using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

public sealed record ResultadoGravacao(long Processamento, int ImagensNovas, int LeiturasNovas, int LeiturasAtualizadas, int AreasComFaixa);

/// <summary>
/// Grava o resultado do script enviado pela área técnica: imagens, leituras e a faixa normal recalculada
/// das áreas que receberam leitura. Tudo numa transação; a execução fica registrada em
/// <c>processamento</c> (origem "importacao"), com erro se a gravação falhar.
/// </summary>
public sealed class RepositorioImportacao(FabricaConexao fabrica)
{
    public async Task<ResultadoGravacao> GravarAsync(Guid fazendaId, string arquivo, PlanoImportacao plano, Guid autorId, int anoAtual,
        string? observacao = null, CancellationToken cancelamento = default)
    {
        long processamento;
        await using (var conexao = await fabrica.AbrirAsync(cancelamento))
        {
            processamento = await conexao.ExecuteScalarAsync<long>("""
                INSERT INTO processamento (origem, status, pedido_por, inicio, arquivo, fazenda_id)
                VALUES ('importacao', 'executando', @autorId, now(), @arquivo, @fazendaId)
                RETURNING id
                """, new { autorId, arquivo, fazendaId });
        }

        try
        {
            var resultado = await GravarDadosAsync(processamento, plano, anoAtual, cancelamento);
            await FinalizarAsync(processamento, "concluido", resultado.ImagensNovas, plano.CenasRecusadas.Count, Resumo(resultado, plano) + (observacao is null ? "" : " " + observacao));
            return resultado;
        }
        catch (Exception erro)
        {
            await FinalizarAsync(processamento, "erro", 0, plano.CenasRecusadas.Count, $"Nada foi gravado: {erro.Message}");
            throw;
        }
    }

    private async Task<ResultadoGravacao> GravarDadosAsync(long processamento, PlanoImportacao plano, int anoAtual, CancellationToken cancelamento)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);

        var imagensNovas = (await conexao.QueryAsync<bool>("""
            INSERT INTO imagem (data, satelite, cena_id, nuvem_cena)
            SELECT * FROM unnest(@datas::date[], @satelites::text[], @cenas::text[], @nuvens::float8[])
            ON CONFLICT (cena_id) DO UPDATE SET nuvem_cena = coalesce(excluded.nuvem_cena, imagem.nuvem_cena)
            RETURNING (xmax = 0)
            """, new
        {
            datas = plano.Imagens.Select(i => i.Data).ToArray(),
            satelites = plano.Imagens.Select(i => i.Satelite).ToArray(),
            cenas = plano.Imagens.Select(i => i.Cena).ToArray(),
            nuvens = plano.Imagens.Select(i => i.NuvemCena).ToArray(),
        }, transacao)).Count(nova => nova);

        var leituras = (await conexao.QueryAsync<bool>("""
            INSERT INTO leitura (area_id, imagem_id, ndvi, ndti, ndvi_p25, ndvi_p75, pct_limpa, valida)
            SELECT l.area_id, i.id, l.ndvi, l.ndti, l.p25, l.p75, l.pct, l.valida
            FROM unnest(@areas::uuid[], @cenas::text[], @ndvis::float8[], @ndtis::float8[], @p25s::float8[], @p75s::float8[],
                        @pcts::float8[], @validas::boolean[]) AS l(area_id, cena, ndvi, ndti, p25, p75, pct, valida)
            JOIN imagem i ON i.cena_id = l.cena
            ON CONFLICT (area_id, imagem_id) DO UPDATE SET
              ndvi = excluded.ndvi, ndti = excluded.ndti, ndvi_p25 = excluded.ndvi_p25, ndvi_p75 = excluded.ndvi_p75,
              pct_limpa = excluded.pct_limpa, valida = excluded.valida
            RETURNING (xmax = 0)
            """, new
        {
            areas = plano.Leituras.Select(l => l.AreaId).ToArray(),
            cenas = plano.Leituras.Select(l => l.Cena).ToArray(),
            ndvis = plano.Leituras.Select(l => l.Ndvi).ToArray(),
            ndtis = plano.Leituras.Select(l => l.Ndti).ToArray(),
            p25s = plano.Leituras.Select(l => l.NdviP25).ToArray(),
            p75s = plano.Leituras.Select(l => l.NdviP75).ToArray(),
            pcts = plano.Leituras.Select(l => l.PctLimpa).ToArray(),
            validas = plano.Leituras.Select(l => l.Valida).ToArray(),
        }, transacao)).ToList();

        // Faixa normal recalculada com o histórico inteiro de cada área que recebeu leitura
        var areas = plano.Leituras.Select(l => l.AreaId).Distinct().ToArray();
        await RepositorioFaixaNormal.RecalcularAsync(conexao, transacao, areas, anoAtual);

        await transacao.CommitAsync(cancelamento);
        return new ResultadoGravacao(processamento, imagensNovas, leituras.Count(n => n), leituras.Count(n => !n), areas.Length);
    }

    private async Task FinalizarAsync(long id, string status, int imagensNovas, int erros, string mensagem)
    {
        // Sem o cancelamento da requisição: o registro do resultado precisa ser gravado mesmo se o navegador fechar
        await using var conexao = await fabrica.AbrirAsync();
        await conexao.ExecuteAsync("""
            UPDATE processamento SET status = @status, fim = now(), imagens_novas = @imagensNovas, erros = @erros, mensagem = @mensagem
            WHERE id = @id
            """, new { id, status, imagensNovas, erros, mensagem });
    }

    public static string Resumo(ResultadoGravacao r, PlanoImportacao plano)
    {
        var partes = new List<string>
        {
            $"{r.ImagensNovas} imagens novas",
            $"{r.LeiturasNovas} leituras novas e {r.LeiturasAtualizadas} atualizadas",
            $"faixa normal recalculada em {r.AreasComFaixa} {(r.AreasComFaixa == 1 ? "área" : "áreas")}",
        };
        if (plano.CenasRecusadas.Count > 0)
            partes.Add($"{plano.CenasRecusadas.Count} imagens recusadas pela trava de sanidade (índice fora de −1 a 1): {string.Join(", ", plano.CenasRecusadas.Take(5))}");
        if (plano.ZonasIgnoradas.Count > 0)
            partes.Add($"zonas sem área ativa correspondente, ignoradas: {string.Join(", ", plano.ZonasIgnoradas.Select(z => $"{z.Key} ({z.Value})"))}");
        if (plano.LinhasSemPixelLimpo > 0)
            partes.Add($"{plano.LinhasSemPixelLimpo} linhas sem nenhum pixel limpo");
        return string.Join("; ", partes) + ".";
    }
}
