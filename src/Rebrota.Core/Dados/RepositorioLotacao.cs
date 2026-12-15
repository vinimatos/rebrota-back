using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Uma medida do capim de um pasto: kg de capim seco por tarefa, na data. <paramref name="DoCorte"/>: veio do corte de
/// 1 m² (confirmada pela pessoa), com quantos <paramref name="Cortes"/> entraram na média. Pela altura (migration 0104):
/// <paramref name="Altura"/>, <paramref name="Cobertura"/> e <paramref name="Estado"/> como o banco grava ("rente_ao_chao"),
/// com <paramref name="KgSecoPorTarefa"/> a ponta de baixo da estimativa e <paramref name="KgAte"/> a de cima. Senão, à mão.
/// </summary>
public sealed record MedidaDeCapim(long Id, Guid AreaId, DateOnly Data, decimal KgSecoPorTarefa, string? Observacao, string Usuario,
    bool DoCorte = false, int? Cortes = null, string? Altura = null, string? Cobertura = null, string? Estado = null, decimal? KgAte = null)
{
    public MedidaEmUso EmUso => new(Data, KgSecoPorTarefa, DoCorte, Cortes);

    /// <summary>A medida pela altura, já como enums (nula: a medida não veio da altura).</summary>
    public (AlturaPeloCorpo Altura, CoberturaDoChao Cobertura, EstadoDoCapim Estado, decimal Ate)? PelaAltura =>
        ValoresBanco.TentarDoBanco(Altura, out AlturaPeloCorpo altura) && ValoresBanco.TentarDoBanco(Cobertura, out CoberturaDoChao cobertura)
            && ValoresBanco.TentarDoBanco(Estado, out EstadoDoCapim estado) && KgAte is { } ate
            ? (altura, cobertura, estado, ate)
            : null;
}

/// <summary>
/// O que o ajuste de lotação e o rebanho guardam a mais: o capim medido de cada pasto (<c>area_forragem</c>), os detalhes
/// do lote (<c>lote_detalhe</c>: raça, fase das fêmeas, descarte), o Famacha das cabras e ovelhas (<c>famacha</c>) e a
/// marca de água salobra da fazenda. Lançado por engano sai com cancelado_em; nada se apaga. O mesmo envio grava uma vez só.
/// </summary>
public sealed class RepositorioLotacao(FabricaConexao fabrica)
{
    // Capim medido ----------------------------------------------------------------------------------------------------

    /// <summary>A medida mais nova de cada pasto da fazenda que tem medida.</summary>
    public async Task<IReadOnlyDictionary<Guid, MedidaDeCapim>> UltimasMedidasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<MedidaDeCapim>($"""
            {ConsultaMedida}
            WHERE a.fazenda_id = @fazendaId AND f.cancelado_em IS NULL
            ORDER BY f.area_id, f.data DESC, f.id DESC
            """, new { fazendaId });
        return linhas.ToDictionary(l => l.AreaId);
    }

    /// <summary>A medida mais nova de um pasto (nula: sem medida).</summary>
    public async Task<MedidaDeCapim?> UltimaMedidaAsync(Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<MedidaDeCapim>($"""
            {ConsultaMedida}
            WHERE f.area_id = @areaId AND f.cancelado_em IS NULL
            ORDER BY f.area_id, f.data DESC, f.id DESC
            """, new { areaId });
    }

    private const string ConsultaMedida = """
        SELECT DISTINCT ON (f.area_id) f.id, f.area_id, f.data, f.kg_seco_tarefa AS KgSecoPorTarefa, f.observacao, u.nome AS usuario,
               f.origem = 'corte' AS DoCorte, f.cortes::int AS Cortes, f.altura, f.cobertura, f.estado, f.kg_ate AS KgAte
        FROM area_forragem f JOIN area a ON a.id = f.area_id JOIN usuario u ON u.id = f.usuario_id
        """;

    /// <returns>Falso quando este envio já tinha sido gravado ou a área não é da fazenda (ou é represa).</returns>
    public async Task<bool> RegistrarMedidaAsync(Guid fazendaId, Guid areaId, DateOnly data, decimal kgSecoPorTarefa, string? observacao, Guid usuarioId,
        Guid? envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            return await conexao.ExecuteAsync("""
                INSERT INTO area_forragem (area_id, data, kg_seco_tarefa, observacao, usuario_id, envio)
                SELECT a.id, @data, @kgSecoPorTarefa, @observacao, @usuarioId, @envio FROM area a WHERE a.id = @areaId AND a.fazenda_id = @fazendaId
                ON CONFLICT DO NOTHING
                """, new { fazendaId, areaId, data, kgSecoPorTarefa, observacao = Limpo(observacao), usuarioId, envio }) == 1;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return false;
        }
    }

    /// <summary>
    /// Grava como medida do pasto o capim seco pelos cortes de 1 m² de um dia, depois que a pessoa confirmou (origem
    /// "corte", com quantos cortes entraram). A medida à mão continua igual; a mais nova é a que vale.
    /// </summary>
    /// <returns>Falso quando este envio já tinha sido gravado ou a área não é da fazenda (ou é represa).</returns>
    public async Task<bool> RegistrarMedidaDoCorteAsync(Guid fazendaId, Guid areaId, DateOnly data, decimal kgSecoPorTarefa, int cortes, Guid usuarioId,
        Guid? envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            return await conexao.ExecuteAsync("""
                INSERT INTO area_forragem (area_id, data, kg_seco_tarefa, usuario_id, envio, origem, cortes)
                SELECT a.id, @data, @kgSecoPorTarefa, @usuarioId, @envio, 'corte', @cortes FROM area a WHERE a.id = @areaId AND a.fazenda_id = @fazendaId
                ON CONFLICT DO NOTHING
                """, new { fazendaId, areaId, data, kgSecoPorTarefa, cortes = (short)cortes, usuarioId, envio }) == 1;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return false;
        }
    }

    /// <summary>
    /// Grava a medida pela altura (origem "altura"): o que a pessoa escolheu e a faixa estimada, com a ponta de baixo em
    /// kg_seco_tarefa (a que a conta usa). Como as outras, a mais nova é a que vale.
    /// </summary>
    /// <returns>Falso quando este envio já tinha sido gravado ou a área não é da fazenda (ou é represa).</returns>
    public async Task<bool> RegistrarMedidaPelaAlturaAsync(Guid fazendaId, Guid areaId, DateOnly data, AlturaPeloCorpo altura, CoberturaDoChao cobertura,
        EstadoDoCapim estado, CapimPelaAltura estimativa, string? observacao, Guid usuarioId, Guid? envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            return await conexao.ExecuteAsync("""
                INSERT INTO area_forragem (area_id, data, kg_seco_tarefa, kg_ate, observacao, usuario_id, envio, origem, altura, cobertura, estado)
                SELECT a.id, @data, @de, @ate, @observacao, @usuarioId, @envio, 'altura', @altura, @cobertura, @estado
                FROM area a WHERE a.id = @areaId AND a.fazenda_id = @fazendaId
                ON CONFLICT DO NOTHING
                """, new
            {
                fazendaId, areaId, data, de = estimativa.De, ate = estimativa.Ate, observacao = Limpo(observacao), usuarioId, envio,
                altura = altura.Banco(), cobertura = cobertura.Banco(), estado = estado.Banco(),
            }) == 1;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return false;
        }
    }

    /// <summary>Tira uma medida lançada por engano (fica gravada, com cancelado_em). Falso: não é da fazenda ou já tinha saído.</summary>
    public async Task<bool> CancelarMedidaAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE area_forragem f SET cancelado_em = now(), cancelado_por = @usuarioId
            FROM area a WHERE f.id = @id AND a.id = f.area_id AND a.fazenda_id = @fazendaId AND f.cancelado_em IS NULL
            """, new { fazendaId, id, usuarioId }) == 1;
    }

    // Detalhes do lote ------------------------------------------------------------------------------------------------

    /// <summary>Os detalhes dos lotes da fazenda que têm algum (lote sem linha: nada informado).</summary>
    public async Task<IReadOnlyDictionary<Guid, DetalheLote>> DetalhesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaDetalhe>($"""
            {ConsultaDetalhe} WHERE l.fazenda_id = @fazendaId
            """, new { fazendaId });
        return linhas.ToDictionary(l => l.LoteId, l => l.ParaDominio());
    }

    public async Task<DetalheLote?> DetalheAsync(Guid loteId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<LinhaDetalhe>($"""
            {ConsultaDetalhe} WHERE d.lote_id = @loteId
            """, new { loteId });
        return linha?.ParaDominio();
    }

    /// <summary>Grava os detalhes no lugar (uma linha por lote). Falso: passam da quantidade do lote (o banco recusa).</summary>
    public async Task<bool> GravarDetalheAsync(DetalheLote d, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            await conexao.ExecuteAsync("""
                INSERT INTO lote_detalhe (lote_id, raca, prenhes, paridas, vazias, improdutivos, peso_abate, atualizado_por)
                VALUES (@LoteId, @raca, @Prenhes, @Paridas, @Vazias, @Improdutivos, @PesoAbate, @usuarioId)
                ON CONFLICT (lote_id) DO UPDATE SET raca = excluded.raca, prenhes = excluded.prenhes, paridas = excluded.paridas,
                  vazias = excluded.vazias, improdutivos = excluded.improdutivos, peso_abate = excluded.peso_abate,
                  atualizado_em = now(), atualizado_por = excluded.atualizado_por
                """, new { d.LoteId, raca = d.Raca, d.Prenhes, d.Paridas, d.Vazias, d.Improdutivos, d.PesoAbate, usuarioId });
            return true;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return false;
        }
    }

    private const string ConsultaDetalhe = """
        SELECT d.lote_id, d.raca, d.prenhes, d.paridas, d.vazias, d.improdutivos, d.peso_abate, d.atualizado_em, u.nome AS atualizado_por
        FROM lote_detalhe d JOIN lote l ON l.id = d.lote_id JOIN usuario u ON u.id = d.atualizado_por
        """;

    // Famacha ---------------------------------------------------------------------------------------------------------

    /// <summary>As conferências que valem do lote, a mais nova primeiro.</summary>
    public async Task<IReadOnlyList<ConferenciaFamacha>> FamachaAsync(Guid loteId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<ConferenciaFamacha>("""
            SELECT f.id, f.lote_id, f.data, f.nota1, f.nota2, f.nota3, f.nota4, f.nota5, f.observacao, u.nome AS usuario
            FROM famacha f JOIN usuario u ON u.id = f.usuario_id
            WHERE f.lote_id = @loteId AND f.cancelado_em IS NULL ORDER BY f.data DESC, f.id DESC
            """, new { loteId })];
    }

    /// <returns>Falso quando este envio já tinha sido gravado ou o lote não é de cabras ou ovelhas da fazenda.</returns>
    public async Task<bool> RegistrarFamachaAsync(Guid fazendaId, Guid loteId, DateOnly data, IReadOnlyList<int> notas, string? observacao, Guid usuarioId,
        Guid? envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            return await conexao.ExecuteAsync("""
                INSERT INTO famacha (fazenda_id, lote_id, data, nota1, nota2, nota3, nota4, nota5, observacao, usuario_id, envio)
                VALUES (@fazendaId, @loteId, @data, @n1, @n2, @n3, @n4, @n5, @observacao, @usuarioId, @envio)
                ON CONFLICT DO NOTHING
                """, new
            {
                fazendaId, loteId, data, n1 = notas[0], n2 = notas[1], n3 = notas[2], n4 = notas[3], n5 = notas[4],
                observacao = Limpo(observacao), usuarioId, envio,
            }) == 1;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return false;
        }
    }

    public async Task<bool> CancelarFamachaAsync(Guid loteId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE famacha SET cancelado_em = now(), cancelado_por = @usuarioId WHERE id = @id AND lote_id = @loteId AND cancelado_em IS NULL
            """, new { loteId, id, usuarioId }) == 1;
    }

    // Água salobra ----------------------------------------------------------------------------------------------------

    public async Task<bool> AguaSalobraAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool?>("SELECT agua_salobra FROM fazenda WHERE id = @fazendaId", new { fazendaId }) ?? false;
    }

    public async Task MarcarAguaSalobraAsync(Guid fazendaId, bool salobra, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("UPDATE fazenda SET agua_salobra = @salobra WHERE id = @fazendaId", new { fazendaId, salobra });
    }

    private static string? Limpo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private sealed class LinhaDetalhe
    {
        public Guid LoteId { get; init; }
        public string? Raca { get; init; }
        public int? Prenhes { get; init; }
        public int? Paridas { get; init; }
        public int? Vazias { get; init; }
        public int? Improdutivos { get; init; }
        public int? PesoAbate { get; init; }
        public DateTimeOffset AtualizadoEm { get; init; }
        public string AtualizadoPor { get; init; } = "";

        public DetalheLote ParaDominio() => new(LoteId, Raca, Prenhes, Paridas, Vazias,
            Improdutivos, PesoAbate, AtualizadoEm, AtualizadoPor);
    }
}
