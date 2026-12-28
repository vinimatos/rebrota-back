using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// O solo de cada pasto (vale a resposta mais recente; as anteriores ficam) e os exames de solo, com os pastos em que cada
/// um vale. Nada se apaga: o exame excluído fica com <c>cancelado_em</c>.
/// </summary>
public sealed class RepositorioSolo(FabricaConexao fabrica)
{
    private sealed record LinhaSolo(Guid AreaId, string? Terra, string? Pedra, bool? Rasa, bool? Empoca, bool? PartesDiferentes, string? Capim,
        string? CapimOutro, string Quem, DateOnly Em);

    private sealed record LinhaExame(long Id, DateOnly Data, string? Laboratorio, decimal? Areia, decimal? Argila, string? TexturaUnidade, decimal? Ph,
        string? PhMedidoEm, decimal? Fosforo, decimal? Potassio, string? PotassioUnidade, decimal? Aluminio, string? AluminioUnidade,
        decimal? SaturacaoBases, string? Observacao, string? ArquivoTipo);

    private sealed record LinhaPasto(long ExameId, Guid AreaId, string Nome);

    /// <summary>A resposta que vale em cada área pedida (a que nunca respondeu não vem). O dia é o da fazenda (Bahia).</summary>
    public async Task<IReadOnlyDictionary<Guid, SoloDoPasto>> DasAreasAsync(IReadOnlyCollection<Guid> areas, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaSolo>("""
            SELECT DISTINCT ON (s.area_id) s.area_id AS AreaId, s.terra, s.pedra, s.rasa, s.empoca, s.partes_diferentes AS PartesDiferentes, s.capim,
                   s.capim_outro AS CapimOutro, u.nome AS Quem, (s.criado_em AT TIME ZONE 'America/Bahia')::date AS Em
            FROM solo_pasto s JOIN usuario u ON u.id = s.usuario_id
            WHERE s.area_id = ANY (@areas)
            ORDER BY s.area_id, s.id DESC
            """, new { areas = areas.ToArray() });
        return linhas.ToDictionary(l => l.AreaId, l => new SoloDoPasto(l.AreaId, new(Ler<TipoDeTerra>(l.Terra), Ler<QuantaPedra>(l.Pedra), l.Rasa,
            l.Empoca, l.PartesDiferentes, Ler<CapimDoPasto>(l.Capim), l.CapimOutro), l.Quem, l.Em));
    }

    /// <param name="envio">Código do formulário: enviado de novo, não grava outra vez.</param>
    /// <returns>Falso quando este envio já tinha sido gravado.</returns>
    public async Task<bool> ResponderAsync(Guid fazendaId, Guid areaId, RespostasDoSolo r, Guid usuarioId, Guid? envio = null,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO solo_pasto (fazenda_id, area_id, terra, pedra, rasa, empoca, partes_diferentes, capim, capim_outro, usuario_id, envio)
            VALUES (@fazendaId, @areaId, @terra, @pedra, @Rasa, @Empoca, @PartesDiferentes, @capim, @CapimOutro, @usuarioId, @envio)
            ON CONFLICT DO NOTHING
            """, new
        {
            fazendaId, areaId, terra = r.Terra?.Banco(), pedra = r.Pedra?.Banco(), r.Rasa, r.Empoca, r.PartesDiferentes, capim = r.Capim?.Banco(),
            r.CapimOutro, usuarioId, envio,
        }) == 1;
    }

    /// <summary>Os exames da fazenda, do mais novo para o mais antigo, sem o arquivo; com <paramref name="areaId"/>, só os que valem para ela.</summary>
    public async Task<IReadOnlyList<ExameSolo>> ExamesAsync(Guid fazendaId, Guid? areaId = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var exames = (await conexao.QueryAsync<LinhaExame>("""
            SELECT e.id, e.data, e.laboratorio, e.areia, e.argila, e.textura_unidade AS TexturaUnidade, e.ph, e.ph_medido_em AS PhMedidoEm, e.fosforo,
                   e.potassio, e.potassio_unidade AS PotassioUnidade, e.aluminio, e.aluminio_unidade AS AluminioUnidade,
                   e.saturacao_bases AS SaturacaoBases, e.observacao, e.arquivo_tipo AS ArquivoTipo
            FROM exame_solo e
            WHERE e.fazenda_id = @fazendaId AND e.cancelado_em IS NULL
              AND (@areaId::uuid IS NULL OR EXISTS (SELECT 1 FROM exame_solo_pasto p WHERE p.exame_id = e.id AND p.area_id = @areaId))
            ORDER BY e.data DESC, e.id DESC
            """, new { fazendaId, areaId })).ToList();
        if (exames.Count == 0) return [];
        var pastos = (await conexao.QueryAsync<LinhaPasto>("""
            SELECT p.exame_id AS ExameId, a.id AS AreaId, a.nome
            FROM exame_solo_pasto p JOIN area a ON a.id = p.area_id
            WHERE p.exame_id = ANY (@ids) ORDER BY a.nome
            """, new { ids = exames.Select(e => e.Id).ToArray() })).ToLookup(p => p.ExameId, p => new PastoDoExame(p.AreaId, p.Nome));
        return [.. exames.Select(e => new ExameSolo(e.Id, e.Data, e.Laboratorio, new(e.Areia, e.Argila, Ler<UnidadeDaTextura>(e.TexturaUnidade), e.Ph,
            Ler<MeioDoPh>(e.PhMedidoEm), e.Fosforo, e.Potassio, Ler<UnidadeDoLaudo>(e.PotassioUnidade), e.Aluminio,
            Ler<UnidadeDoLaudo>(e.AluminioUnidade), e.SaturacaoBases), e.Observacao, e.ArquivoTipo, [.. pastos[e.Id]]))];
    }

    /// <summary>Guarda o exame e os pastos em que ele vale, juntos.</summary>
    /// <returns>O número do exame; nulo quando este envio já tinha sido gravado.</returns>
    public async Task<long?> GuardarExameAsync(Guid fazendaId, DateOnly data, string? laboratorio, NumerosDoExame n, string? observacao,
        FotoRetorno? arquivo, IReadOnlyCollection<Guid> pastos, Guid usuarioId, Guid? envio = null, CancellationToken cancelamento = default)
    {
        static string? Limpo(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var id = await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO exame_solo (fazenda_id, data, laboratorio, areia, argila, textura_unidade, ph, ph_medido_em, fosforo, potassio, potassio_unidade,
                                    aluminio, aluminio_unidade, saturacao_bases, observacao, arquivo, arquivo_tipo, usuario_id, envio)
            VALUES (@fazendaId, @data, @laboratorio, @Areia, @Argila, @texturaUnidade, @Ph, @phMedidoEm, @Fosforo, @Potassio, @potassioUnidade,
                    @Aluminio, @aluminioUnidade, @SaturacaoBases, @observacao, @arquivo, @arquivoTipo, @usuarioId, @envio)
            ON CONFLICT DO NOTHING RETURNING id
            """, new
        {
            fazendaId, data, laboratorio = Limpo(laboratorio), n.Areia, n.Argila, texturaUnidade = n.TexturaUnidade?.Banco(), n.Ph,
            phMedidoEm = n.PhMedidoEm?.Banco(), n.Fosforo, n.Potassio, potassioUnidade = n.PotassioUnidade?.Banco(), n.Aluminio,
            aluminioUnidade = n.AluminioUnidade?.Banco(), n.SaturacaoBases, observacao = Limpo(observacao), arquivo = arquivo?.Conteudo,
            arquivoTipo = arquivo?.Tipo.ToLowerInvariant(), usuarioId, envio,
        }, transacao);
        if (id is null) return null;
        await conexao.ExecuteAsync("""
            INSERT INTO exame_solo_pasto (exame_id, fazenda_id, area_id) SELECT @id, @fazendaId, x FROM unnest(@pastos) x
            """, new { id, fazendaId, pastos = pastos.Distinct().ToArray() }, transacao);
        await transacao.CommitAsync(cancelamento);
        return id;
    }

    /// <summary>A foto ou o PDF do laudo.</summary>
    public async Task<FotoRetorno?> ArquivoAsync(Guid fazendaId, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<FotoRetorno>("""
            SELECT arquivo_tipo AS Tipo, arquivo AS Conteudo FROM exame_solo
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND arquivo IS NOT NULL
            """, new { id, fazendaId });
    }

    public async Task<bool> ExcluirExameAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE exame_solo SET cancelado_em = now(), cancelado_por = @usuarioId WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { id, fazendaId, usuarioId }) == 1;
    }

    private static T? Ler<T>(string? valor) where T : struct, Enum => valor is null ? null : ValoresBanco.DoBanco<T>(valor);
}
