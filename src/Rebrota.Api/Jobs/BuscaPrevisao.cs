using System.Globalization;
using Rebrota.Api.Infrastructure;
using Rebrota.Core.Dados;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Jobs;

/// <summary>
/// Busca, uma vez por dia, a previsão de chuva (e a temperatura máxima e a umidade mínima, para o calor no gado) dos
/// próximos 16 dias de cada fazenda na Open-Meteo (modelo ECMWF), num ponto dentro do desenho, e grava em previsao_chuva.
/// Confere de hora em hora se falta a previsão de hoje; uma falha só espera a próxima rodada. A API gratuita da Open-Meteo
/// é para uso não comercial: quando o produto for vendido, trocar <c>Previsao:Url</c> pelo plano comercial ou por um
/// servidor próprio. Uma vez por semana, a tendência dos próximos meses (previsão sazonal).
/// <para>
/// Segunda fonte: a do Instituto de Meteorologia da Noruega (MET Norway, a do Yr), grátis também para uso comercial,
/// citando a fonte. Os termos dele pedem que o pedido diga quem é o app e um contato (e-mail ou site): sem
/// <c>Previsao:Contato</c> configurado (variável de ambiente <c>Previsao__Contato</c>), ela não é buscada. É pedida a
/// cada 6 horas por fazenda (ele atualiza 4 vezes por dia), com a posição em até 4 casas, como os termos pedem.
/// </para>
/// Igual à do protótipo; só roda com <c>Rotinas:Ligadas</c> (e <c>Previsao:Ligada</c>, que já existia lá).
/// </summary>
public sealed class BuscaPrevisao(IServiceScopeFactory escopos, IHttpClientFactory clientes, IConfiguration configuracao,
    Relogio relogio, ILogger<BuscaPrevisao> logger) : BackgroundService
{
    public const string Cliente = "open-meteo";
    public const string ClienteMet = "met-norway";
    private static readonly TimeSpan Intervalo = TimeSpan.FromHours(1);
    /// <summary>De quanto em quanto tempo a previsão do MET é pedida de novo para a mesma fazenda.</summary>
    public static readonly TimeSpan IntervaloMet = TimeSpan.FromHours(6);

    /// <summary>A identificação do pedido ao MET ("Rebrota/1.0 (contato)"), nula sem o contato configurado.</summary>
    public static string? IdentificacaoMet(IConfiguration configuracao) =>
        configuracao["Previsao:Contato"] is { Length: > 0 } contato ? $"Rebrota/1.0 ({contato.Trim()})" : null;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuracao.GetValue("Previsao:Ligada", true)) return;
        // Deixa a aplicação terminar de subir (migrations, primeiro acesso) antes da primeira busca
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        using var relogioDaFila = new PeriodicTimer(Intervalo);
        do
        {
            await BuscarAsync(stoppingToken);
        } while (await relogioDaFila.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Uma rodada: as fazendas que ainda não têm a previsão de hoje (e a sazonal e a do MET, cada uma no seu prazo).</summary>
    public async Task BuscarAsync(CancellationToken parar)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var chuva = escopo.ServiceProvider.GetRequiredService<RepositorioChuva>();
        var hoje = relogio.Hoje;
        IReadOnlyList<PontoDaFazenda> pendentes;
        try { pendentes = await chuva.SemPrevisaoDeHojeAsync(hoje, parar); }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            logger.PrevisaoFalhou(Guid.Empty, erro);
            return;
        }

        var cliente = clientes.CreateClient(Cliente);
        await BuscarSazonalAsync(chuva, cliente, hoje, parar);
        foreach (var fazenda in pendentes)
        {
            try
            {
                string json;
                // Com a evaporação; se a Open-Meteo recusar o pedido por causa dela, repete sem (a chuva e o calor não podem parar)
                try { json = await cliente.GetStringAsync(Endereco(fazenda, comEvaporacao: true), parar); }
                catch (HttpRequestException recusado) when (recusado.StatusCode == System.Net.HttpStatusCode.BadRequest)
                {
                    json = await cliente.GetStringAsync(Endereco(fazenda, comEvaporacao: false), parar);
                }
                var dias = ServicoChuva.LerOpenMeteo(json);
                await chuva.GravarPrevisaoAsync(fazenda.Id, hoje, dias, parar);
                logger.PrevisaoGravada(fazenda.Id, dias.Count);
            }
            catch (Exception erro) when (erro is not OperationCanceledException)
            {
                logger.PrevisaoFalhou(fazenda.Id, erro);
            }
        }
        await BuscarMetAsync(chuva, hoje, parar);
    }

    /// <summary>A previsão do MET (a do Yr) das fazendas sem uma das últimas 6 horas; só com o contato configurado.</summary>
    private async Task BuscarMetAsync(RepositorioChuva chuva, DateOnly hoje, CancellationToken parar)
    {
        if (IdentificacaoMet(configuracao) is null || !configuracao.GetValue("Previsao:MetLigada", true)) return;
        IReadOnlyList<PontoDaFazenda> pendentes;
        try { pendentes = await chuva.SemPrevisaoDesdeAsync(FontePrevisao.MetNorway, relogio.Agora - IntervaloMet, parar); }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            logger.PrevisaoFalhou(Guid.Empty, erro);
            return;
        }
        var cliente = clientes.CreateClient(ClienteMet);
        var url = configuracao["Previsao:UrlMet"] is { Length: > 0 } u ? u : "https://api.met.no/weatherapi/locationforecast/2.0/complete";
        foreach (var f in pendentes)
        {
            try
            {
                var json = await cliente.GetStringAsync($"{url}?lat={N(Math.Round(f.Latitude, 4))}&lon={N(Math.Round(f.Longitude, 4))}", parar);
                var dias = ServicoPrevisaoDoTempo.LerMetNorway(json, relogio.Fuso);
                await chuva.GravarPrevisaoAsync(f.Id, hoje, dias, FontePrevisao.MetNorway, parar);
                logger.PrevisaoGravada(f.Id, dias.Count);
            }
            catch (Exception erro) when (erro is not OperationCanceledException)
            {
                logger.PrevisaoFalhou(f.Id, erro);
            }
        }
    }

    /// <summary>Tendência dos próximos meses (previsão sazonal): uma vez por semana por fazenda.</summary>
    private async Task BuscarSazonalAsync(RepositorioChuva chuva, HttpClient cliente, DateOnly hoje, CancellationToken parar)
    {
        IReadOnlyList<PontoDaFazenda> pendentes;
        try { pendentes = await chuva.SemSazonalRecenteAsync(hoje, PrevisaoTrimestre.DiasEntreBuscas, parar); }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            logger.PrevisaoFalhou(Guid.Empty, erro);
            return;
        }
        var url = configuracao["Previsao:UrlSazonal"] is { Length: > 0 } u ? u : "https://seasonal-api.open-meteo.com/v1/seasonal";
        foreach (var f in pendentes)
        {
            try
            {
                var json = await cliente.GetStringAsync(
                    $"{url}?latitude={N(f.Latitude)}&longitude={N(f.Longitude)}&monthly=precipitation_mean,precipitation_anomaly", parar);
                var meses = PrevisaoTrimestre.LerOpenMeteo(json);
                await chuva.GravarSazonalAsync(f.Id, hoje, meses, parar);
                logger.PrevisaoGravada(f.Id, meses.Count);
            }
            catch (Exception erro) when (erro is not OperationCanceledException)
            {
                logger.PrevisaoFalhou(f.Id, erro);
            }
        }
    }

    private string Endereco(PontoDaFazenda f, bool comEvaporacao)
    {
        var url = configuracao["Previsao:Url"] is { Length: > 0 } u ? u : "https://api.open-meteo.com/v1/forecast";
        return $"{url}?latitude={N(f.Latitude)}&longitude={N(f.Longitude)}&daily=precipitation_sum,precipitation_probability_max,temperature_2m_max,relative_humidity_2m_min" +
               (comEvaporacao ? ",et0_fao_evapotranspiration" : "") +
               $"&timezone={Uri.EscapeDataString(relogio.Fuso.Id)}&forecast_days=16&models=ecmwf_ifs025";
    }

    private static string N(double valor) => valor.ToString("0.####", CultureInfo.InvariantCulture);
}
