using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>Como ficou a gravação do desenho.</summary>
/// <remarks>FormaInvalida: uma área que o banco não aceita (linhas cruzadas), mesmo depois da conferência do <c>ServicoMelhorias</c>.</remarks>
public enum ResultadoDesenho { Salvo, NaoEncontrado, AlteradoPorOutro, ForaDaFazenda, FormaInvalida }

/// <summary>
/// Melhorias e obras: a obra planejada, o desenho (as peças das camadas "hoje" e "plano"), o orçamento e as fotos. A
/// obra e as fotos não se apagam (saem da lista); o desenho se troca inteiro a cada gravação e a linha do orçamento
/// se tira.
/// </summary>
public sealed class RepositorioMelhorias(FabricaConexao fabrica)
{
    private const string Consulta = """
        SELECT m.id, m.nome, m.tipo, m.situacao, m.previsao, m.descricao, m.pronta_em AS ProntaEm, m.estrutura_id AS EstruturaId,
               m.desenho_em AS DesenhoEm, m.arquivada_em IS NOT NULL AS Arquivada,
               m.represa_id AS RepresaId, r.nome AS RepresaNome, round(ST_Area(r.geom::geography)::numeric) AS RepresaM2,
               (SELECT count(*) FROM melhoria_peca p WHERE p.melhoria_id = m.id)::int AS Pecas,
               coalesce((SELECT sum(o.total) FROM melhoria_orcamento o WHERE o.melhoria_id = m.id), 0) AS Orcado,
               coalesce((SELECT sum(d.valor) FROM despesa d WHERE d.melhoria_id = m.id AND d.cancelado_em IS NULL), 0) AS Gasto
        FROM melhoria m
        LEFT JOIN area r ON r.id = m.represa_id
        """;

    /// <summary>As obras da fazenda, com as arquivadas (a tela separa).</summary>
    public async Task<IReadOnlyList<Melhoria>> ListarAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaMelhoria>($"{Consulta} WHERE m.fazenda_id = @fazendaId ORDER BY m.id", new { fazendaId });
        return [.. linhas.Select(l => l.ParaDominio())];
    }

    public async Task<Melhoria?> ObterAsync(Guid fazendaId, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QuerySingleOrDefaultAsync<LinhaMelhoria>($"{Consulta} WHERE m.fazenda_id = @fazendaId AND m.id = @id",
            new { fazendaId, id }))?.ParaDominio();
    }

    /// <summary>
    /// As limpezas de represa na lista (não arquivadas), por represa: a que ainda não ficou pronta primeiro, senão a
    /// última pronta. Para o cartão da represa.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, Melhoria>> LimpezasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaMelhoria>($"""
            {Consulta}
            WHERE m.fazenda_id = @fazendaId AND m.tipo = 'limpeza_represa' AND m.represa_id IS NOT NULL AND m.arquivada_em IS NULL
            ORDER BY (m.situacao = 'pronto'), m.pronta_em DESC NULLS LAST, m.id DESC
            """, new { fazendaId });
        var porRepresa = new Dictionary<Guid, Melhoria>();
        foreach (var obra in linhas.Select(l => l.ParaDominio())) porRepresa.TryAdd(obra.RepresaId!.Value, obra);
        return porRepresa;
    }

    /// <summary>
    /// Cria a obra e devolve o número dela (o mesmo envio de novo devolve a já criada). A represa só vale na limpeza
    /// de represa (o banco confere que é uma represa da mesma fazenda).
    /// </summary>
    public async Task<long> CriarAsync(Guid fazendaId, TipoMelhoria tipo, string nome, Guid usuarioId, Guid? envio, Guid? represaId = null,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var id = await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO melhoria (fazenda_id, nome, tipo, usuario_id, envio, represa_id) VALUES (@fazendaId, @nome, @tipo, @usuarioId, @envio, @represaId)
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING RETURNING id
            """, new { fazendaId, nome = nome.Trim(), tipo = tipo.Banco(), usuarioId, envio,
                       represaId = tipo == TipoMelhoria.LimpezaRepresa ? represaId : null });
        return id ?? await conexao.ExecuteScalarAsync<long>("SELECT id FROM melhoria WHERE fazenda_id = @fazendaId AND envio = @envio", new { fazendaId, envio });
    }

    /// <summary>O desenho, com os metros (linha: comprimento; área: perímetro) e a área calculados no banco.</summary>
    public async Task<IReadOnlyList<PecaMelhoria>> PecasAsync(Guid fazendaId, long melhoriaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaPeca>("""
            SELECT id, camada, modelo, ST_AsGeoJSON(geom, 8) AS GeoJson, rotulo, largura_m AS LarguraM, comprimento_m AS ComprimentoM, rotacao,
                   altura_m AS AlturaM,
                   CASE GeometryType(geom) WHEN 'LINESTRING' THEN round(ST_Length(geom::geography)::numeric, 1)
                                           WHEN 'POLYGON' THEN round(ST_Perimeter(geom::geography)::numeric, 1) END AS Metros,
                   CASE WHEN GeometryType(geom) = 'POLYGON' THEN round(ST_Area(geom::geography)::numeric, 1) END AS AreaM2
            FROM melhoria_peca
            WHERE fazenda_id = @fazendaId AND melhoria_id = @melhoriaId
            ORDER BY ordem, id
            """, new { fazendaId, melhoriaId });
        return [.. linhas.Select(l => new PecaMelhoria(l.Id, ValoresBanco.DoBanco<CamadaPeca>(l.Camada), ValoresBanco.DoBanco<ModeloPeca>(l.Modelo), l.GeoJson,
            l.Rotulo, l.LarguraM, l.ComprimentoM, l.Rotacao, l.AlturaM, l.Metros, l.AreaM2))];
    }

    /// <summary>
    /// Troca o desenho inteiro. Recusa (<see cref="ResultadoDesenho.AlteradoPorOutro"/>) quando outra pessoa gravou o
    /// desenho depois que o editor abriu (<paramref name="versao"/>), e não grava nada quando uma peça cai fora da fazenda.
    /// </summary>
    public async Task<ResultadoDesenho> SalvarDesenhoAsync(Guid fazendaId, long melhoriaId, IReadOnlyList<PecaNova> pecas, DateTimeOffset versao,
        Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var atual = await conexao.ExecuteScalarAsync<DateTimeOffset?>(
            "SELECT desenho_em FROM melhoria WHERE id = @melhoriaId AND fazenda_id = @fazendaId AND arquivada_em IS NULL FOR UPDATE",
            new { melhoriaId, fazendaId }, transacao);
        if (atual is null) return ResultadoDesenho.NaoEncontrado;
        // O banco guarda microssegundos: a versão que voltou do formulário compara nessa precisão
        if (Math.Abs((atual.Value - versao).TotalMilliseconds) >= 0.001) return ResultadoDesenho.AlteradoPorOutro;
        await conexao.ExecuteAsync("DELETE FROM melhoria_peca WHERE melhoria_id = @melhoriaId AND fazenda_id = @fazendaId", new { melhoriaId, fazendaId }, transacao);
        try
        {
            for (var i = 0; i < pecas.Count; i++)
            {
                var p = pecas[i];
                await conexao.ExecuteAsync("""
                    INSERT INTO melhoria_peca (melhoria_id, fazenda_id, camada, modelo, geom, rotulo, largura_m, comprimento_m, rotacao, altura_m, ordem)
                    VALUES (@melhoriaId, @fazendaId, @camada, @modelo, ST_SetSRID(ST_GeomFromGeoJSON(@geoJson), 4674), @rotulo, @largura, @comprimento,
                            @rotacao, @altura, @ordem)
                    """, new
                {
                    melhoriaId, fazendaId, camada = p.Camada.Banco(), modelo = p.Modelo.Banco(), geoJson = p.GeoJson, rotulo = p.Rotulo,
                    largura = p.LarguraM, comprimento = p.ComprimentoM, rotacao = p.Rotacao, altura = p.AlturaM, ordem = i,
                }, transacao);
            }
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.CheckViolation)
        {
            await transacao.RollbackAsync(cancelamento);
            return erro.ConstraintName is "ck_melhoria_peca_valida" ? ResultadoDesenho.FormaInvalida : ResultadoDesenho.ForaDaFazenda;
        }
        await conexao.ExecuteAsync("""
            UPDATE melhoria SET desenho_em = clock_timestamp(), atualizado_em = now(), atualizado_por = @usuarioId
            WHERE id = @melhoriaId AND fazenda_id = @fazendaId
            """, new { melhoriaId, fazendaId, usuarioId }, transacao);
        await transacao.CommitAsync(cancelamento);
        return ResultadoDesenho.Salvo;
    }

    /// <summary>Muda o nome, a situação, a previsão e as anotações. Pronta ganha o dia (<paramref name="hoje"/>) uma vez; voltar atrás tira.</summary>
    /// <param name="represa">Limpeza de represa: a represa (Mudar falso deixa a que está).</param>
    public async Task<bool> SalvarSituacaoAsync(Guid fazendaId, long id, string nome, SituacaoMelhoria situacao, DateOnly? previsao, string? descricao,
        DateOnly hoje, Guid usuarioId, (Guid? Id, bool Mudar) represa = default, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE melhoria SET nome = @nome, situacao = @situacao, previsao = @previsao, descricao = @descricao,
                   represa_id = CASE WHEN @mudarRepresa AND tipo = 'limpeza_represa' THEN @represaId ELSE represa_id END,
                   pronta_em = CASE WHEN @situacao = 'pronto' THEN coalesce(pronta_em, @hoje) END,
                   atualizado_em = now(), atualizado_por = @usuarioId
            WHERE id = @id AND fazenda_id = @fazendaId AND arquivada_em IS NULL
            """, new
        {
            id, fazendaId, nome = nome.Trim(), situacao = situacao.Banco(), previsao, descricao = string.IsNullOrWhiteSpace(descricao) ? null : descricao.Trim(),
            hoje, usuarioId, represaId = represa.Id, mudarRepresa = represa.Mudar,
        }) == 1;
    }

    /// <summary>Tira da lista (ou volta). O desenho, o orçamento, as fotos e os gastos ficam guardados.</summary>
    public async Task<bool> ArquivarAsync(Guid fazendaId, long id, bool arquivar, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE melhoria SET arquivada_em = CASE WHEN @arquivar THEN now() END, arquivada_por = CASE WHEN @arquivar THEN @usuarioId::uuid END,
                   atualizado_em = now(), atualizado_por = @usuarioId
            WHERE id = @id AND fazenda_id = @fazendaId AND (arquivada_em IS NULL) = @arquivar
            """, new { id, fazendaId, arquivar, usuarioId }) == 1;
    }

    /// <summary>
    /// A obra pronta vira uma estrutura da manutenção: o tipo que corresponde, o nome da obra, o ponto da peça principal
    /// (ou da primeira peça da melhoria) e, na cerca, os metros desenhados. Uma vez só; devolve o número da estrutura
    /// (a que já existia, se já foi levada). Nulo se a obra não está pronta.
    /// </summary>
    public async Task<long?> LevarParaManutencaoAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var obra = await conexao.QuerySingleOrDefaultAsync<(string Tipo, string Nome, string Situacao, long? EstruturaId)>("""
            SELECT tipo, nome, situacao, estrutura_id FROM melhoria WHERE id = @id AND fazenda_id = @fazendaId AND arquivada_em IS NULL FOR UPDATE
            """, new { id, fazendaId }, transacao);
        if (obra.Tipo is null || obra.Situacao != "pronto") return null;
        if (obra.EstruturaId is { } ja) return ja;
        var tipo = ValoresBanco.DoBanco<TipoMelhoria>(obra.Tipo);
        if (!tipo.VaiParaManutencao()) return null;
        var estruturaId = await conexao.ExecuteScalarAsync<long>("""
            INSERT INTO estrutura (fazenda_id, tipo, nome, ponto, usuario_id, quantidade, extensao_m)
            SELECT @fazendaId, @tipoEstrutura, @nome,
                   (SELECT ST_PointOnSurface(p.geom) FROM melhoria_peca p WHERE p.melhoria_id = @id AND p.camada = 'plano'
                    ORDER BY (p.modelo = @principal) DESC, p.ordem LIMIT 1),
                   @usuarioId, 1,
                   CASE WHEN @tipoEstrutura = 'cerca' THEN
                     (SELECT nullif(round(sum(ST_Length(p.geom::geography)))::int, 0) FROM melhoria_peca p
                      WHERE p.melhoria_id = @id AND p.camada = 'plano' AND p.modelo = 'cerca') END
            RETURNING id
            """, new { fazendaId, id, tipoEstrutura = tipo.Estrutura().Banco(), nome = obra.Nome, principal = tipo.PecaPrincipal().Banco(), usuarioId }, transacao);
        await conexao.ExecuteAsync("""
            UPDATE melhoria SET estrutura_id = @estruturaId, atualizado_em = now(), atualizado_por = @usuarioId WHERE id = @id AND fazenda_id = @fazendaId
            """, new { estruturaId, id, fazendaId, usuarioId }, transacao);
        await transacao.CommitAsync(cancelamento);
        return estruturaId;
    }

    // Orçamento -------------------------------------------------------------------------------------------------------

    public async Task<IReadOnlyList<ItemOrcamento>> ItensAsync(Guid fazendaId, long melhoriaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaItem>("""
            SELECT id, descricao, quantidade, unidade, valor_unitario AS ValorUnitario, total
            FROM melhoria_orcamento WHERE fazenda_id = @fazendaId AND melhoria_id = @melhoriaId ORDER BY id
            """, new { fazendaId, melhoriaId });
        return [.. linhas.Select(l => new ItemOrcamento(l.Id, l.Descricao, l.Quantidade, l.Unidade, l.ValorUnitario, l.Total))];
    }

    /// <summary>Põe a linha no orçamento. Falso quando o mesmo formulário (<paramref name="envio"/>) já foi gravado.</summary>
    public async Task<bool> AdicionarItemAsync(Guid fazendaId, long melhoriaId, ItemOrcamento item, Guid usuarioId, Guid? envio,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO melhoria_orcamento (melhoria_id, fazenda_id, descricao, quantidade, unidade, valor_unitario, usuario_id, envio)
            SELECT @melhoriaId, @fazendaId, @descricao, @quantidade, @unidade, @valorUnitario, @usuarioId, @envio
            WHERE EXISTS (SELECT 1 FROM melhoria WHERE id = @melhoriaId AND fazenda_id = @fazendaId AND arquivada_em IS NULL)
            ON CONFLICT (melhoria_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, new { melhoriaId, fazendaId, item.Descricao, item.Quantidade, item.Unidade, item.ValorUnitario, usuarioId, envio }) == 1;
    }

    /// <summary>Tira a linha do orçamento (o orçamento é um rascunho: não é gasto lançado).</summary>
    public async Task<bool> TirarItemAsync(Guid fazendaId, long melhoriaId, long itemId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(
            "DELETE FROM melhoria_orcamento WHERE id = @itemId AND melhoria_id = @melhoriaId AND fazenda_id = @fazendaId",
            new { itemId, melhoriaId, fazendaId }) == 1;
    }

    // Fotos -----------------------------------------------------------------------------------------------------------

    public async Task<IReadOnlyList<FotoMelhoria>> FotosAsync(Guid fazendaId, long melhoriaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaFoto>("""
            SELECT id, legenda, criado_em AS CriadaEm FROM melhoria_foto
            WHERE fazenda_id = @fazendaId AND melhoria_id = @melhoriaId AND tirada_em IS NULL ORDER BY id
            """, new { fazendaId, melhoriaId });
        return [.. linhas.Select(l => new FotoMelhoria(l.Id, l.Legenda, l.CriadaEm))];
    }

    /// <summary>Guarda a foto. Falso quando o mesmo formulário já foi gravado ou a obra já tem o máximo de fotos.</summary>
    public async Task<bool> GuardarFotoAsync(Guid fazendaId, long melhoriaId, FotoRetorno foto, string? legenda, Guid usuarioId, Guid? envio,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO melhoria_foto (melhoria_id, fazenda_id, tipo, conteudo, legenda, usuario_id, envio)
            SELECT @melhoriaId, @fazendaId, @tipo, @conteudo, @legenda, @usuarioId, @envio
            WHERE EXISTS (SELECT 1 FROM melhoria WHERE id = @melhoriaId AND fazenda_id = @fazendaId AND arquivada_em IS NULL)
              AND (SELECT count(*) FROM melhoria_foto WHERE melhoria_id = @melhoriaId AND tirada_em IS NULL) < @maximo
            ON CONFLICT (melhoria_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, new
        {
            melhoriaId, fazendaId, tipo = foto.Tipo.ToLowerInvariant(), conteudo = foto.Conteudo,
            legenda = string.IsNullOrWhiteSpace(legenda) ? null : legenda.Trim(), usuarioId, envio, maximo = Servicos.ServicoMelhorias.MaximoFotos,
        }) == 1;
    }

    /// <summary>A foto (que vale) de uma obra desta fazenda; nula: 404.</summary>
    public async Task<FotoRetorno?> FotoAsync(Guid fazendaId, long melhoriaId, long fotoId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<(string Tipo, byte[] Conteudo)>("""
            SELECT tipo, conteudo FROM melhoria_foto
            WHERE id = @fotoId AND melhoria_id = @melhoriaId AND fazenda_id = @fazendaId AND tirada_em IS NULL
            """, new { fotoId, melhoriaId, fazendaId });
        return linha.Tipo is null ? null : new FotoRetorno(linha.Tipo, linha.Conteudo);
    }

    /// <summary>Tira a foto da lista (fica guardada).</summary>
    public async Task<bool> TirarFotoAsync(Guid fazendaId, long melhoriaId, long fotoId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE melhoria_foto SET tirada_em = now(), tirada_por = @usuarioId
            WHERE id = @fotoId AND melhoria_id = @melhoriaId AND fazenda_id = @fazendaId AND tirada_em IS NULL
            """, new { fotoId, melhoriaId, fazendaId, usuarioId }) == 1;
    }

    private sealed class LinhaMelhoria
    {
        public long Id { get; init; }
        public string Nome { get; init; } = "";
        public string Tipo { get; init; } = "";
        public string Situacao { get; init; } = "";
        public DateOnly? Previsao { get; init; }
        public string? Descricao { get; init; }
        public DateOnly? ProntaEm { get; init; }
        public long? EstruturaId { get; init; }
        public DateTimeOffset DesenhoEm { get; init; }
        public bool Arquivada { get; init; }
        public int Pecas { get; init; }
        public decimal Orcado { get; init; }
        public decimal Gasto { get; init; }
        public Guid? RepresaId { get; init; }
        public string? RepresaNome { get; init; }
        public decimal? RepresaM2 { get; init; }

        public Melhoria ParaDominio() => new(Id, Nome, ValoresBanco.DoBanco<TipoMelhoria>(Tipo), ValoresBanco.DoBanco<SituacaoMelhoria>(Situacao), Previsao,
            Descricao, ProntaEm, EstruturaId, DesenhoEm, Arquivada, Pecas, Orcado, Gasto, RepresaId, RepresaNome, RepresaM2);
    }

    private sealed class LinhaItem
    {
        public long Id { get; init; }
        public string Descricao { get; init; } = "";
        public decimal Quantidade { get; init; }
        public string? Unidade { get; init; }
        public decimal ValorUnitario { get; init; }
        public decimal Total { get; init; }
    }

    private sealed class LinhaFoto
    {
        public long Id { get; init; }
        public string? Legenda { get; init; }
        public DateTimeOffset CriadaEm { get; init; }
    }

    private sealed class LinhaPeca
    {
        public long Id { get; init; }
        public string Camada { get; init; } = "";
        public string Modelo { get; init; } = "";
        public string GeoJson { get; init; } = "";
        public string? Rotulo { get; init; }
        public decimal? LarguraM { get; init; }
        public decimal? ComprimentoM { get; init; }
        public decimal? Rotacao { get; init; }
        public decimal? AlturaM { get; init; }
        public decimal? Metros { get; init; }
        public decimal? AreaM2 { get; init; }
    }
}
