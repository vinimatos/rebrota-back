using Rebrota.Api.Infrastructure;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Jobs;

/// <summary>
/// A cada 15 minutos, recalcula a faixa normal das áreas que ganharam leitura do job diário do satélite
/// (<c>pipeline/job_satelite.py</c>, que grava direto no banco) e, na virada do ano, a de todas (a faixa usa só os anos
/// anteriores ao atual). A conta é a mesma da importação do arquivo (<see cref="RepositorioFaixaNormal"/>). Igual à do
/// protótipo; só roda com <c>Rotinas:Ligadas</c>.
/// </summary>
public sealed class RecalculoDaFaixaNormal(IServiceScopeFactory escopos, Relogio relogio, ILogger<RecalculoDaFaixaNormal> logger) : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        using var relogioDaFila = new PeriodicTimer(Intervalo);
        do
        {
            await RecalcularAsync(stoppingToken);
        } while (await relogioDaFila.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Uma rodada: as áreas com leitura nova (ou todas, no ano novo).</summary>
    public async Task RecalcularAsync(CancellationToken parar)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var faixas = escopo.ServiceProvider.GetRequiredService<RepositorioFaixaNormal>();
            var ano = relogio.Hoje.Year;
            var areas = await faixas.AreasParaRecalcularAsync(ano, relogio.Fuso.Id, parar);
            if (areas.Count == 0) return;
            await faixas.RecalcularAsync(areas, ano, parar);
            logger.FaixaRecalculada(areas.Count);
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            logger.FaixaFalhou(erro);
        }
    }
}
