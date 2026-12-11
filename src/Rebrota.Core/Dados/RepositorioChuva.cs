using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>Uma fazenda com desenho, e o ponto dentro dela onde a previsão é pedida.</summary>
public sealed record PontoDaFazenda(Guid Id, double Latitude, double Longitude);

/// <summary>Chuva que caiu (CHIRPS, pelo script) e previsões do tempo (Open-Meteo e MET Norway, pela aplicação).</summary>
public sealed class RepositorioChuva(FabricaConexao fabrica)
{
    public static readonly string FonteOpenMeteo = FontePrevisao.OpenMeteoEcmwf.Banco();

    /// <summary>Grava a série de chuva de uma fonte. Reenviar o arquivo atualiza os dias, sem duplicar.</summary>
    public async Task<int> GravarChuvaAsync(Guid fazendaId, string fonte, IReadOnlyList<ChuvaDia> dias, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var gravados = await conexao.ExecuteAsync("""
            INSERT INTO chuva_diaria (fazenda_id, data, mm, fonte)
            SELECT @fazendaId, d, m, @fonte FROM unnest(@datas::date[], @mms::numeric[]) AS t(d, m)
            ON CONFLICT (fazenda_id, data, fonte) DO UPDATE SET mm = excluded.mm, gravado_em = now()
            WHERE chuva_diaria.mm IS DISTINCT FROM excluded.mm
            """, new
        {
            fazendaId, fonte,
            datas = dias.Select(d => d.Data.ToDateTime(TimeOnly.MinValue)).ToArray(),
            mms = dias.Select(d => (decimal)d.Mm).ToArray(),
        }, transacao);
        await transacao.CommitAsync(cancelamento);
        return gravados;
    }

    /// <summary>
    /// Chuva de cada dia de <paramref name="desde"/> até <paramref name="ate"/> (hoje). Mês com lançamento do
    /// pluviômetro usa só o pluviômetro; os outros, o satélite (regra em <see cref="ServicoChuva.Combinar"/>).
    /// </summary>
    public async Task<IReadOnlyList<ChuvaDia>> ChuvaAsync(Guid fazendaId, DateOnly desde, DateOnly ate, CancellationToken cancelamento = default) =>
        ServicoChuva.Combinar(await GravadasAsync(fazendaId, desde, ate, cancelamento), ate);

    /// <summary>Tudo o que está gravado, de todas as fontes (para a conferência da área técnica).</summary>
    public async Task<IReadOnlyList<ChuvaGravada>> GravadasAsync(Guid fazendaId, DateOnly desde, DateOnly ate, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        // Do começo do mês: a regra do pluviômetro vale para o mês inteiro
        var inicio = new DateOnly(desde.Year, desde.Month, 1);
        var linhas = await conexao.QueryAsync<(DateOnly Data, decimal Mm, string Fonte)>("""
            SELECT data, mm, fonte FROM chuva_diaria
            WHERE fazenda_id = @fazendaId AND data BETWEEN @inicio AND @ate
            ORDER BY data, fonte
            """, new { fazendaId, inicio, ate });
        return [.. linhas
            .Select(l => new ChuvaGravada(l.Data, (double)l.Mm, l.Fonte))];
    }

    /// <summary>Quando o satélite (CHIRPS) foi gravado pela última vez e quando a previsão foi buscada (nulos: nunca).</summary>
    public async Task<(DateTimeOffset? Satelite, DateTimeOffset? Previsao)> AtualizacaoAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleAsync<(DateTimeOffset?, DateTimeOffset?)>("""
            SELECT (SELECT max(gravado_em) FROM chuva_diaria WHERE fazenda_id = @fazendaId AND fonte <> 'pluviometro'),
                   (SELECT max(gravado_em) FROM previsao_chuva WHERE fazenda_id = @fazendaId)
            """, new { fazendaId });
    }

    /// <summary>Resumo da chuva gravada, para a área técnica: dias, primeiro e último dia.</summary>
    public async Task<(int Dias, DateOnly? Primeiro, DateOnly? Ultimo)> ResumoAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleAsync<(int, DateOnly?, DateOnly?)>(
            "SELECT count(DISTINCT data)::int, min(data), max(data) FROM chuva_diaria WHERE fazenda_id = @fazendaId", new { fazendaId });
    }

    /// <summary>Grava a previsão da Open-Meteo buscada hoje.</summary>
    public Task GravarPrevisaoAsync(Guid fazendaId, DateOnly emitidaEm, IReadOnlyList<PrevisaoDia> dias, CancellationToken cancelamento = default) =>
        GravarPrevisaoAsync(fazendaId, emitidaEm, dias, FontePrevisao.OpenMeteoEcmwf, cancelamento);

    /// <summary>Grava a previsão de uma fonte buscada hoje (de novo no mesmo dia: a mais nova substitui).</summary>
    public async Task GravarPrevisaoAsync(Guid fazendaId, DateOnly emitidaEm, IReadOnlyList<PrevisaoDia> dias, FontePrevisao fonte,
        CancellationToken cancelamento = default)
    {
        var validos = dias.Where(d => d.Data >= emitidaEm).ToList();
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO previsao_chuva (fazenda_id, emitida_em, data_prevista, mm, chance, fonte, temperatura_max, umidade_min, et0_mm)
            SELECT @fazendaId, @emitidaEm, d, m, c, @fonte, t, u, e
            FROM unnest(@datas::date[], @mms::numeric[], @chances::int[], @temperaturas::numeric[], @umidades::int[], @evaporacoes::numeric[])
              AS x(d, m, c, t, u, e)
            ON CONFLICT (fazenda_id, emitida_em, data_prevista, fonte) DO UPDATE
              SET mm = excluded.mm, chance = excluded.chance, temperatura_max = excluded.temperatura_max, umidade_min = excluded.umidade_min,
                  et0_mm = excluded.et0_mm, gravado_em = now()
            """, new
        {
            fazendaId, emitidaEm, fonte = fonte.Banco(),
            datas = validos.Select(d => d.Data.ToDateTime(TimeOnly.MinValue)).ToArray(),
            mms = validos.Select(d => (decimal)d.Mm).ToArray(),
            chances = validos.Select(d => d.Chance).ToArray(),
            temperaturas = validos.Select(d => (decimal?)d.TemperaturaMax).ToArray(),
            umidades = validos.Select(d => d.UmidadeMin).ToArray(),
            evaporacoes = validos.Select(d => (decimal?)d.Et0Mm).ToArray(),
        });
    }

    /// <summary>
    /// A previsão que o app usa (nula se nunca houve): a mais recente de cada fonte, juntas pela regra do Core, que escolhe
    /// para os primeiros dias a que mais acertou a chuva da fazenda (<see cref="ServicoPrevisaoDoTempo"/>).
    /// </summary>
    public async Task<Previsao?> PrevisaoAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento = default) =>
        (await PrevisaoCombinadaAsync(fazendaId, hoje, cancelamento))?.Previsao;

    /// <summary>A previsão com as fontes, a escolha e o acerto de cada uma (para a aba Chuva e a área técnica).</summary>
    public async Task<PrevisaoCombinada?> PrevisaoCombinadaAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento = default)
    {
        var desde = hoje.AddDays(-ServicoPrevisaoDoTempo.DiasDaComparacao);
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        // A última de cada fonte; o que cada uma previu na véspera nos últimos meses; a chuva medida no mesmo período
        await using var leitor = await conexao.QueryMultipleAsync("""
            SELECT p.fonte, p.emitida_em, max(p.gravado_em) OVER (PARTITION BY p.fonte) AS gravado_em, p.data_prevista, p.mm, p.chance,
                   p.temperatura_max, p.umidade_min, p.et0_mm
            FROM previsao_chuva p
            WHERE p.fazenda_id = @fazendaId
              AND p.emitida_em = (SELECT max(u.emitida_em) FROM previsao_chuva u WHERE u.fazenda_id = @fazendaId AND u.fonte = p.fonte)
            ORDER BY p.fonte, p.data_prevista;
            SELECT fonte, data_prevista, mm FROM previsao_chuva
            WHERE fazenda_id = @fazendaId AND emitida_em >= @desde AND data_prevista = emitida_em + 1 AND data_prevista < @hoje;
            SELECT data, mm, fonte FROM chuva_diaria WHERE fazenda_id = @fazendaId AND data >= @desde AND data < @hoje;
            """, new { fazendaId, desde, hoje });
        var ultimas = (await leitor.ReadAsync<(string Fonte, DateOnly EmitidaEm, DateTimeOffset GravadoEm, DateOnly Data, decimal Mm, int? Chance,
            decimal? Temperatura, int? Umidade, decimal? Et0)>()).ToList();
        if (ultimas.Count == 0) return null;
        var previstos = (await leitor.ReadAsync<(string Fonte, DateOnly Data, decimal Mm)>()).ToList();
        var chuva = (await leitor.ReadAsync<(DateOnly Data, decimal Mm, string Fonte)>()).ToList();

        var fontes = ultimas.GroupBy(l => l.Fonte).Select(g => new PrevisaoDaFonte(ValoresBanco.DoBanco<FontePrevisao>(g.Key), g.First().EmitidaEm,
            g.First().GravadoEm, [.. g.Select(l => new PrevisaoDia(l.Data, (double)l.Mm, l.Chance, (double?)l.Temperatura, l.Umidade, (double?)l.Et0))])).ToList();
        var conferidos = ServicoPrevisaoDoTempo.Conferir(
            previstos.Select(p => (ValoresBanco.DoBanco<FontePrevisao>(p.Fonte), p.Data, (double)p.Mm)),
            chuva.Select(c => new ChuvaGravada(c.Data, (double)c.Mm, c.Fonte)), hoje);
        return ServicoPrevisaoDoTempo.Combinar(fontes, ServicoPrevisaoDoTempo.Acerto(conferidos));
    }

    /// <summary>
    /// Fazendas com desenho sem previsão da fonte buscada desde <paramref name="desde"/>, com um ponto dentro de cada uma (o
    /// MET é pedido de novo a cada 6 horas, quando ele atualiza).
    /// </summary>
    public async Task<IReadOnlyList<PontoDaFazenda>> SemPrevisaoDesdeAsync(FontePrevisao fonte, DateTimeOffset desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<PontoDaFazenda>("""
            SELECT f.id, ST_Y(ST_PointOnSurface(f.geom)) AS latitude, ST_X(ST_PointOnSurface(f.geom)) AS longitude
            FROM fazenda f
            WHERE f.geom IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM previsao_chuva p WHERE p.fazenda_id = f.id AND p.fonte = @fonte AND p.gravado_em >= @desde)
            """, new { fonte = fonte.Banco(), desde })];
    }

    /// <summary>Fazendas com desenho que ainda não têm a previsão de hoje, com um ponto dentro de cada uma.</summary>
    public async Task<IReadOnlyList<PontoDaFazenda>> SemPrevisaoDeHojeAsync(DateOnly hoje, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<PontoDaFazenda>("""
            SELECT f.id, ST_Y(ST_PointOnSurface(f.geom)) AS latitude, ST_X(ST_PointOnSurface(f.geom)) AS longitude
            FROM fazenda f
            WHERE f.geom IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM previsao_chuva p WHERE p.fazenda_id = f.id AND p.fonte = @fonte AND p.emitida_em = @hoje)
            """, new { hoje, fonte = FonteOpenMeteo })];
    }

    /// <summary>Lança (ou corrige) a chuva do pluviômetro num dia: um valor por dia.</summary>
    public async Task GravarPluviometroAsync(Guid fazendaId, DateOnly data, double mm, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO chuva_diaria (fazenda_id, data, mm, fonte) VALUES (@fazendaId, @data, @mm, 'pluviometro')
            ON CONFLICT (fazenda_id, data, fonte) DO UPDATE SET mm = excluded.mm, gravado_em = now()
            """, new { fazendaId, data, mm = (decimal)Math.Round(mm, 1) });
    }

    /// <summary>Lançamentos do pluviômetro desde a data, do mais novo para o mais antigo.</summary>
    public async Task<IReadOnlyList<ChuvaDia>> PluviometroAsync(Guid fazendaId, DateOnly desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(DateOnly Data, decimal Mm)>(
            "SELECT data, mm FROM chuva_diaria WHERE fazenda_id = @fazendaId AND fonte = 'pluviometro' AND data >= @desde ORDER BY data DESC",
            new { fazendaId, desde });
        return [.. linhas.Select(l => new ChuvaDia(l.Data, (double)l.Mm))];
    }

    // ------------------------------------------------------------------ previsão de 3 meses (sazonal)

    public const string FonteSazonal = "open_meteo_seas5";

    public async Task GravarSazonalAsync(Guid fazendaId, DateOnly emitidaEm, IReadOnlyList<MesSazonal> meses, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO previsao_trimestre (fazenda_id, emitida_em, mes, media, anomalia, fonte)
            SELECT @fazendaId, @emitidaEm, m, md, an, @fonte FROM unnest(@meses::date[], @medias::numeric[], @anomalias::numeric[]) AS t(m, md, an)
            ON CONFLICT (fazenda_id, emitida_em, mes, fonte) DO UPDATE SET media = excluded.media, anomalia = excluded.anomalia, gravado_em = now()
            """, new
        {
            fazendaId, emitidaEm, fonte = FonteSazonal,
            meses = meses.Select(m => m.Mes.ToDateTime(TimeOnly.MinValue)).ToArray(),
            medias = meses.Select(m => (decimal)Math.Round(m.Media, 2)).ToArray(),
            anomalias = meses.Select(m => (decimal)Math.Round(m.Anomalia, 2)).ToArray(),
        });
    }

    public async Task<PrevisaoSazonal?> SazonalAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = (await conexao.QueryAsync<(DateOnly EmitidaEm, DateOnly Mes, decimal Media, decimal Anomalia)>("""
            SELECT emitida_em, mes, media, anomalia FROM previsao_trimestre
            WHERE fazenda_id = @fazendaId AND emitida_em = (SELECT max(emitida_em) FROM previsao_trimestre WHERE fazenda_id = @fazendaId)
            ORDER BY mes
            """, new { fazendaId })).ToList();
        return linhas.Count == 0 ? null
            : new PrevisaoSazonal(linhas[0].EmitidaEm, [.. linhas.Select(l => new MesSazonal(l.Mes, (double)l.Media, (double)l.Anomalia))]);
    }

    /// <summary>Fazendas com desenho sem previsão de 3 meses nos últimos <paramref name="dias"/> dias.</summary>
    public async Task<IReadOnlyList<PontoDaFazenda>> SemSazonalRecenteAsync(DateOnly hoje, int dias, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<PontoDaFazenda>("""
            SELECT f.id, ST_Y(ST_PointOnSurface(f.geom)) AS latitude, ST_X(ST_PointOnSurface(f.geom)) AS longitude
            FROM fazenda f
            WHERE f.geom IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM previsao_trimestre p WHERE p.fazenda_id = f.id AND p.emitida_em > @limite)
            """, new { limite = hoje.AddDays(-dias) })];
    }

    /// <summary>Apaga o lançamento do pluviômetro de um dia (no dia volta a valer o CHIRPS, se houver).</summary>
    public async Task<bool> ApagarPluviometroAsync(Guid fazendaId, DateOnly data, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(
            "DELETE FROM chuva_diaria WHERE fazenda_id = @fazendaId AND data = @data AND fonte = 'pluviometro'", new { fazendaId, data }) == 1;
    }
}
