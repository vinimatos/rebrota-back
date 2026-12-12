using Rebrota.Api.Infrastructure;
using Rebrota.Core.Dados;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Jobs;

/// <summary>
/// Busca as cotações do boi gordo na SEAGRI-BA uma vez por dia (a partir de <c>Cotacoes:HoraDaBusca</c>). Confere de
/// hora em hora se a rodada do dia já foi; "fora do ar" tenta de novo depois de <c>Cotacoes:HorasAposFalha</c>. Cada
/// rodada fica em cotacao_busca, com o motivo da falha, para a área técnica ver. Na mesma rotina, com as mesmas regras de
/// horário, o boi gordo na bolsa (Boletim Diário público da B3, <see cref="BuscaDoBoiNaBolsa"/>) e a média do boi gordo
/// por estado (cotação pública da AgroDoc AI, <see cref="BuscaDaAgroDoc"/>). Igual à do protótipo; só roda com
/// <c>Rotinas:Ligadas</c> (na virada), para as duas aplicações não buscarem em dobro.
/// </summary>
public sealed class RotinaDeCotacoes(IServiceScopeFactory escopos, ConfiguracaoCotacoes configuracao, Relogio relogio,
    ILogger<RotinaDeCotacoes> logger) : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuracao.Ligada) return;
        // Deixa a aplicação terminar de subir (migrations, primeiro acesso) antes da primeira busca
        await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);
        using var relogioDaFila = new PeriodicTimer(Intervalo);
        do
        {
            await RodarAsync(stoppingToken);
        } while (await relogioDaFila.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RodarAsync(CancellationToken parar)
    {
        await RodarAsync(LeitorSeagri.CodigoBusca, (escopo, hoje) => escopo.GetRequiredService<BuscaDeCotacoes>().BuscarAsync(hoje, null, parar), parar);
        if (configuracao.BolsaLigada)
            await RodarAsync(LeitorB3.CodigoBusca, (escopo, hoje) => escopo.GetRequiredService<BuscaDoBoiNaBolsa>().BuscarAsync(hoje, null, parar), parar);
        if (configuracao.AgroDocLigada)
            await RodarAsync(LeitorAgroDoc.CodigoBusca, (escopo, hoje) => escopo.GetRequiredService<BuscaDaAgroDoc>().BuscarAsync(hoje, relogio.Fuso, null, parar), parar);
    }

    private async Task RodarAsync(string fonte, Func<IServiceProvider, DateOnly, Task<ResultadoBuscaCotacao>> buscar, CancellationToken parar)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var repositorio = escopo.ServiceProvider.GetRequiredService<RepositorioCotacoes>();
            var buscas = await repositorio.BuscasAsync(fonte, 1, parar);
            var ultima = buscas.Count > 0 ? buscas[0] : null;
            if (!BuscaDeCotacoes.DeveBuscar(ultima, relogio.Agora, relogio.Fuso, configuracao)) return;

            var resultado = await buscar(escopo.ServiceProvider, relogio.Hoje);
            if (!resultado.Rodou) return;
            if (resultado.Motivo is { } motivo) logger.CotacoesForaDoAr(fonte, motivo, resultado.Novas);
            else logger.CotacoesBuscadas(fonte, resultado.Lidas, resultado.Novas, resultado.UltimaData);
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            logger.CotacoesFalharam(fonte, erro);
        }
    }
}
