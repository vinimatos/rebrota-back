using Rebrota.Api.Infrastructure;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Jobs;

/// <summary>
/// Privacidade: uma vez por dia, apaga o histórico de acessos (IP e navegador) com mais de 6 meses e as sessões da API
/// (<c>sessao_api</c>) vencidas há mais de 6 meses. O banco só deixa a função limpar_acessos_antigos apagar acessos, e só o
/// que passou do prazo. Igual à do protótipo, mais as sessões da API; só roda com <c>Rotinas:Ligadas</c>.
/// </summary>
public sealed class LimpezaDeAcessos(IServiceScopeFactory escopos, ILogger<LimpezaDeAcessos> logger) : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
        using var relogio = new PeriodicTimer(Intervalo);
        do
        {
            await LimparAsync(stoppingToken);
        } while (await relogio.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Uma rodada; uma falha só espera a do dia seguinte.</summary>
    public async Task LimparAsync(CancellationToken parar)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var acessos = await escopo.ServiceProvider.GetRequiredService<RepositorioPrivacidade>().LimparAcessosAntigosAsync(parar);
            var sessoes = await escopo.ServiceProvider.GetRequiredService<RepositorioSessoesApi>().ApagarVencidasAsync(parar);
            // Códigos de verificação com mais de 30 dias e aparelhos confiáveis vencidos há 6 meses
            sessoes += await escopo.ServiceProvider.GetRequiredService<RepositorioVerificacao>().ApagarAntigosAsync(parar);
            if (acessos > 0 || sessoes > 0) logger.AcessosApagados(acessos, sessoes);
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            logger.LimpezaFalhou(erro);
        }
    }
}
