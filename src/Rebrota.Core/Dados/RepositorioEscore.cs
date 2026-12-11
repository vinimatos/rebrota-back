using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>Escore corporal por lote. Lançado por engano sai com cancelado_em; o mesmo envio grava uma vez só.</summary>
public sealed class RepositorioEscore(FabricaConexao fabrica)
{
    private const string Colunas = "id, lote_id AS LoteId, data, nota, animais, observacao";

    /// <summary>As notas do lote, a mais nova primeiro.</summary>
    public async Task<IReadOnlyList<EscoreCorporal>> DoLoteAsync(Guid loteId, int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<EscoreCorporal>($"""
            SELECT {Colunas} FROM escore_corporal WHERE lote_id = @loteId AND cancelado_em IS NULL
            ORDER BY data DESC, id DESC LIMIT @limite
            """, new { loteId, limite })];
    }

    /// <summary>As duas notas mais novas de cada lote ativo da fazenda (o que os pontos de atenção usam).</summary>
    public async Task<IReadOnlyList<LoteComEscore>> UltimasDaFazendaAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>("""
            SELECT l.id AS LoteId, l.nome, l.categoria, e.id, e.data, e.nota, e.animais, e.observacao
            FROM lote l
            JOIN LATERAL (
              SELECT * FROM escore_corporal e WHERE e.lote_id = l.id AND e.cancelado_em IS NULL ORDER BY e.data DESC, e.id DESC LIMIT 2
            ) e ON true
            WHERE l.fazenda_id = @fazendaId AND l.ativo
            ORDER BY l.nome, e.data DESC, e.id DESC
            """, new { fazendaId });
        return [.. linhas.GroupBy(l => (l.LoteId, l.Nome, l.Categoria)).Select(g => new LoteComEscore(g.Key.LoteId, g.Key.Nome,
            ValoresBanco.DoBanco<CategoriaLote>(g.Key.Categoria),
            [.. g.Select(l => new EscoreCorporal(l.Id, l.LoteId, l.Data, l.Nota, l.Animais, l.Observacao))]))];
    }

    private sealed record Linha(Guid LoteId, string Nome, string Categoria, long Id, DateOnly Data, decimal Nota, int? Animais, string? Observacao);

    /// <param name="envio">Código do formulário: enviado de novo, não grava outra vez.</param>
    /// <returns>O número da nota; nulo quando este envio já tinha sido gravado.</returns>
    public async Task<long?> RegistrarAsync(Guid fazendaId, Guid loteId, DateOnly data, decimal nota, int? animais, string? observacao, Guid usuarioId,
        Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO escore_corporal (fazenda_id, lote_id, data, nota, animais, observacao, usuario_id, envio)
            VALUES (@fazendaId, @loteId, @data, @nota, @animais, @observacao, @usuarioId, @envio)
            ON CONFLICT DO NOTHING RETURNING id
            """, new { fazendaId, loteId, data, nota, animais, observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(), usuarioId, envio });
    }

    /// <summary>Lançada por engano: sai da tela e da conta, e fica no banco.</summary>
    public async Task<bool> AnularAsync(Guid loteId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE escore_corporal SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE id = @id AND lote_id = @loteId AND cancelado_em IS NULL
            """, new { loteId, id, usuarioId }) == 1;
    }
}
