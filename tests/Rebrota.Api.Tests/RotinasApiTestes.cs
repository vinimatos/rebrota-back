using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Jobs;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// As rotinas em segundo plano (em <c>Jobs/</c>), rodadas uma vez à mão: nos testes elas não ligam sozinhas
/// (<c>Rotinas:Ligadas</c> fica desligada). A limpeza apaga o histórico de acessos e as sessões da API vencidas há mais de
/// 6 meses; a previsão grava a do dia e a sazonal; a faixa normal e as notificações passam por todas as fazendas sem falhar;
/// a foto nova que o job do satélite grava vira aviso para o dono e a equipe já na rodada da faixa normal; a dose atrasada e o
/// lote sem vacina vão para o sino uma vez só.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RotinasApiTestes(ApiDeTeste api)
{
    [FatoComApi]
    public async Task Limpeza_apaga_acessos_e_sessoes_vencidas_ha_mais_de_6_meses()
    {
        var (usuario, login) = await api.PessoaAsync();
        await using var conexao = await api.Fabrica.AbrirAsync();
        await conexao.ExecuteAsync("""
            INSERT INTO acesso (quando, usuario_id, login, resultado) VALUES (now() - interval '7 months', @usuario, @login, 'entrou');
            INSERT INTO acesso (quando, usuario_id, login, resultado) VALUES (now() - interval '1 month', @usuario, @login, 'entrou');
            INSERT INTO sessao_api (usuario_id, token_hash, carimbo, familia, criada_em, expira_em)
            VALUES (@usuario, sha256(gen_random_uuid()::text::bytea), gen_random_uuid(), gen_random_uuid(), now() - interval '9 months', now() - interval '7 months'),
                   (@usuario, sha256(gen_random_uuid()::text::bytea), gen_random_uuid(), gen_random_uuid(), now() - interval '2 months', now() - interval '1 month');
            """, new { usuario, login });

        var log = new LogDeTeste<LimpezaDeAcessos>();
        await ActivatorUtilities.CreateInstance<LimpezaDeAcessos>(api.Services, log).LimparAsync(CancellationToken.None);

        Assert.Empty(log.Avisos);
        Assert.Equal(1, await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM acesso WHERE usuario_id = @usuario", new { usuario }));
        Assert.Equal(1, await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM sessao_api WHERE usuario_id = @usuario", new { usuario }));
        Assert.Equal(1, await conexao.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM sessao_api WHERE usuario_id = @usuario AND expira_em > now() - interval '6 months'", new { usuario }));
    }

    [FatoComApi]
    public async Task Previsao_grava_a_do_dia_e_a_sazonal_da_fazenda()
    {
        var (dono, _) = await api.PessoaAsync();
        var (fazenda, _, _) = await api.FazendaAsync(dono);
        var hoje = api.Services.GetRequiredService<Relogio>().Hoje;
        PontoDaFazenda ponto;
        await using (var escopo = api.Services.CreateAsyncScope())
            ponto = (await escopo.ServiceProvider.GetRequiredService<RepositorioChuva>().SemPrevisaoDeHojeAsync(hoje)).Single(p => p.Id == fazenda);
        string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        string D(int dias) => hoje.AddDays(dias).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var latitude = $"latitude={N(ponto.Latitude)}&";
        var proximo = hoje.AddMonths(1);
        // Só a fazenda deste teste recebe resposta: as dos outros testes ficam como estavam (a busca delas falha e espera)
        var fontes = new FontesDeTeste(pedido =>
        {
            var url = pedido.RequestUri!.ToString();
            if (!url.Contains(latitude, StringComparison.Ordinal)) return null;
            return url.Contains("monthly=", StringComparison.Ordinal)
                ? $$$"""{"monthly":{"time":["{{{proximo:yyyy-MM}}}-01"],"precipitation_mean":[80.5],"precipitation_anomaly":[-12.25]}}"""
                : $$$"""{"daily":{"time":["{{{D(0)}}}","{{{D(1)}}}","{{{D(2)}}}"],"precipitation_sum":[0,12.4,null],"precipitation_probability_max":[5,80,null],"temperature_2m_max":[33.1,30.2,null],"relative_humidity_2m_min":[30,55,null]}}""";
        });
        var log = new LogDeTeste<BuscaPrevisao>();

        await ActivatorUtilities.CreateInstance<BuscaPrevisao>(api.Services, fontes, log).BuscarAsync(CancellationToken.None);

        await using var conexao = await api.Fabrica.AbrirAsync();
        var mm = (await conexao.QueryAsync<decimal>(
            "SELECT mm FROM previsao_chuva WHERE fazenda_id = @fazenda AND emitida_em = @hoje ORDER BY data_prevista", new { fazenda, hoje })).ToList();
        Assert.Equal([0m, 12.4m], mm);
        Assert.Equal(-12.25m, await conexao.ExecuteScalarAsync<decimal>(
            "SELECT anomalia FROM previsao_trimestre WHERE fazenda_id = @fazenda AND emitida_em = @hoje", new { fazenda, hoje }));
        // Sem Previsao:Contato, a do MET não é pedida
        Assert.DoesNotContain(fontes.Pedidos, p => p.Contains("met.no", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Avisos, a => a.Contains(fazenda.ToString(), StringComparison.Ordinal));

        // Já com a de hoje, a fazenda não é pedida de novo na rodada seguinte
        var antes = fontes.Pedidos.Count(p => p.Contains(latitude, StringComparison.Ordinal));
        await ActivatorUtilities.CreateInstance<BuscaPrevisao>(api.Services, fontes, log).BuscarAsync(CancellationToken.None);
        Assert.Equal(antes, fontes.Pedidos.Count(p => p.Contains(latitude, StringComparison.Ordinal)));
    }

    [FatoComApi]
    public async Task Faixa_normal_e_notificacoes_passam_por_todas_as_fazendas_sem_falhar()
    {
        var (dono, _) = await api.PessoaAsync();
        await api.FazendaAsync(dono);

        var faixa = new LogDeTeste<RecalculoDaFaixaNormal>();
        await ActivatorUtilities.CreateInstance<RecalculoDaFaixaNormal>(api.Services, faixa).RecalcularAsync(CancellationToken.None);
        var notificacoes = new LogDeTeste<GeradorDeNotificacoes>();
        await ActivatorUtilities.CreateInstance<GeradorDeNotificacoes>(api.Services, notificacoes).GerarAsync(CancellationToken.None);

        Assert.Empty(faixa.Avisos);
        Assert.Empty(notificacoes.Avisos);
    }

    [FatoComApi]
    public async Task Foto_nova_do_satelite_avisa_o_dono_e_o_gerente_na_rodada_da_faixa_sem_esperar_a_hora()
    {
        var (dono, loginDono) = await api.PessoaAsync();
        var (fazenda, pasto, caatinga) = await api.FazendaAsync(dono);
        var (gerente, loginGerente) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(fazenda, gerente, PapelEquipe.Gerente, dono);
        var hoje = api.Services.GetRequiredService<Relogio>().Hoje;
        // O que o job do satélite grava direto no banco: a foto de antes e a de hoje, com a leitura de cada pasto
        await using (var conexao = await api.Fabrica.AbrirAsync())
            foreach (var (dia, ndvi) in new[] { (hoje.AddDays(-10), 0.40), (hoje, 0.55) })
            {
                var imagem = await conexao.ExecuteScalarAsync<long>(
                    "INSERT INTO imagem (data, satelite, cena_id) VALUES (@dia, 'sentinel-2c', @cena) RETURNING id", new { dia, cena = Guid.NewGuid().ToString() });
                foreach (var area in new[] { pasto, caatinga })
                    await conexao.ExecuteAsync(
                        "INSERT INTO leitura (area_id, imagem_id, ndvi, ndti, pct_limpa, valida) VALUES (@area, @imagem, @ndvi, 0.1, 100, true)",
                        new { area, imagem, ndvi });
            }
        async Task<List<JsonElement>> FotosNovasAsync(string login) =>
            [.. (await (await (await api.EntrarAsync(login)).GetAsync("/api/v1/notificacoes")).Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json))
                .GetProperty("data").GetProperty("novas").EnumerateArray().Where(n => n.GetProperty("tipo").GetString() == "FotoNova")];
        Assert.Empty(await FotosNovasAsync(loginGerente));

        var log = new LogDeTeste<RecalculoDaFaixaNormal>();
        await ActivatorUtilities.CreateInstance<RecalculoDaFaixaNormal>(api.Services, log).RecalcularAsync(CancellationToken.None);

        Assert.DoesNotContain(log.Avisos, a => a.Contains(fazenda.ToString(), StringComparison.Ordinal));
        foreach (var login in new[] { loginDono, loginGerente })
        {
            var foto = Assert.Single(await FotosNovasAsync(login));
            Assert.Equal(fazenda, foto.GetProperty("fazendaId").GetGuid());
            Assert.Equal(hoje, DateOnly.Parse(foto.GetProperty("data").GetString()!, CultureInfo.InvariantCulture));
        }
        // A rodada de hora em hora não repete o aviso
        await ActivatorUtilities.CreateInstance<GeradorDeNotificacoes>(api.Services, new LogDeTeste<GeradorDeNotificacoes>()).GerarAsync(CancellationToken.None);
        Assert.Single(await FotosNovasAsync(loginGerente));
    }

    [FatoComApi]
    public async Task Dose_atrasada_e_lote_sem_vacina_vao_para_o_sino_uma_vez_so()
    {
        var (dono, login) = await api.PessoaAsync();
        var (fazenda, pasto, _) = await api.FazendaAsync(dono);
        var hoje = api.Services.GetRequiredService<Relogio>().Hoje;
        var gado = new RepositorioGado(api.Fabrica);
        await gado.CriarAsync(fazenda, "Garrotes", CategoriaLote.Garrote, 20, 280, pasto, hoje.AddDays(-90));
        var vacas = await gado.CriarAsync(fazenda, "Vacas", CategoriaLote.Vaca, 10, 400, pasto, hoje.AddDays(-90));
        var saude = new RepositorioSaude(api.Fabrica);
        // Vacas vacinadas, com a segunda dose marcada para dez dias atrás e não dada; os garrotes nunca tiveram vacina lançada
        await saude.RegistrarAsync(fazenda, vacas, TipoSaude.Vacina, hoje.AddDays(-40), "Aftosa", "5 ml", 10, null, null, hoje.AddDays(-10), dono);
        async Task<List<JsonElement>> DoSinoAsync() =>
            [.. (await (await (await api.EntrarAsync(login)).GetAsync("/api/v1/notificacoes")).Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json))
                .GetProperty("data").GetProperty("novas").EnumerateArray().Where(n => n.GetProperty("fazendaId").GetGuid() == fazenda)];

        for (var rodada = 0; rodada < 2; rodada++)
            await ActivatorUtilities.CreateInstance<GeradorDeNotificacoes>(api.Services, new LogDeTeste<GeradorDeNotificacoes>()).GerarAsync(CancellationToken.None);

        var avisos = (await DoSinoAsync()).Select(n => (Tipo: n.GetProperty("tipo").GetString(), Titulo: n.GetProperty("titulo").GetString(),
            Icone: n.GetProperty("icone").GetString())).OrderBy(n => n.Titulo, StringComparer.Ordinal).ToList();
        Assert.Equal([("DoseAtrasada", "Dose atrasada no lote Vacas", "saude"), ("SemVacina", "Lote Garrotes sem vacina lançada", "saude")], avisos);
        await using var conexao = await api.Fabrica.AbrirAsync();
        Assert.Equal(2, await conexao.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM notificacao WHERE fazenda_id = @fazenda AND tipo IN ('dose_atrasada', 'sem_vacina')", new { fazenda }));
    }

    /// <summary>Guarda os avisos e erros do log, com a exceção junto, para o teste ver se a rodada falhou.</summary>
    private sealed class LogDeTeste<T> : ILogger<T>
    {
        public List<string> Avisos { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning) lock (Avisos) Avisos.Add($"{formatter(state, exception)} {exception}");
        }
    }

    /// <summary>As fontes da previsão: responde o que a função devolve; sem resposta, o servidor "falha" (500).</summary>
    private sealed class FontesDeTeste(Func<HttpRequestMessage, string?> responder) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Pedidos { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Pedidos) Pedidos.Add(request.RequestUri!.ToString());
            return Task.FromResult(responder(request) is { } corpo
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(corpo) }
                : new HttpResponseMessage(HttpStatusCode.InternalServerError));
        }
    }
}
