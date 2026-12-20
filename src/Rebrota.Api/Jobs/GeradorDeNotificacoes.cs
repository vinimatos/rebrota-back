using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Jobs;

/// <summary>
/// De hora em hora, olha cada fazenda e grava as notificações novas (foto nova do satélite com o que mudou, pasto
/// descansado que ficou mais verde, pasto que não respondeu à chuva, chuva forte) e os avisos do estoque de ração
/// (<see cref="AvisosDoEstoque"/>: vai acabar, acabou, mínimo, validade; por e-mail para quem pediu) e o da chuva no lote que
/// come ureia (<see cref="UreiaNaChuvaDaFazenda"/>, uma vez por lote e por época), e o que pede ação e só aparecia ao abrir
/// a tela (<see cref="AvisosDoSino"/>: dose atrasada, lote sem vacina, pasto muito seco, represa baixa; uma vez por item). Só lê o que o job Python e a busca
/// da chuva já gravaram; a chave de cada notificação impede repetir. Nas fazendas em que alguém pediu, também os avisos
/// do mercado do boi (<see cref="AvisosDoMercado"/>). Para a notificação da foto nova não esperar a próxima hora, também
/// chamam <see cref="ComparacaoDaFazenda.NotificarAsync"/> o <see cref="RecalculoDaFaixaNormal"/> (de 15 em 15 minutos,
/// nas fazendas que ganharam foto do job do satélite) e a importação do resultado do script (área técnica). Igual à do
/// protótipo; só roda com <c>Rotinas:Ligadas</c>.
/// </summary>
public sealed class GeradorDeNotificacoes(IServiceScopeFactory escopos, Relogio relogio, ILogger<GeradorDeNotificacoes> logger) : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);
        using var relogioDaFila = new PeriodicTimer(Intervalo);
        do
        {
            await GerarAsync(stoppingToken);
        } while (await relogioDaFila.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Uma rodada; a falha numa fazenda não para as outras.</summary>
    public async Task GerarAsync(CancellationToken parar)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var fazendas = escopo.ServiceProvider.GetRequiredService<RepositorioFazendas>();
        var comparacao = escopo.ServiceProvider.GetRequiredService<ComparacaoDaFazenda>();
        var notificacoes = escopo.ServiceProvider.GetRequiredService<RepositorioNotificacoes>();
        var mercado = escopo.ServiceProvider.GetRequiredService<AvisosDoMercado>();
        var estoque = escopo.ServiceProvider.GetRequiredService<AvisosDoEstoque>();
        var ureia = escopo.ServiceProvider.GetRequiredService<UreiaNaChuvaDaFazenda>();
        var doSino = escopo.ServiceProvider.GetRequiredService<AvisosDoSino>();
        IReadOnlyList<Fazenda> lista;
        HashSet<Guid> comAvisoDoMercado;
        try
        {
            lista = await fazendas.ListarAsync(null, parar);
            comAvisoDoMercado = [.. await escopo.ServiceProvider.GetRequiredService<RepositorioAvisosDoMercado>().FazendasAsync(parar)];
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            logger.NotificacoesFalharam(Guid.Empty, erro);
            return;
        }
        foreach (var fazenda in lista)
        {
            try { await comparacao.NotificarAsync(fazenda.Id, notificacoes, relogio.Hoje, parar); }
            catch (Exception erro) when (erro is not OperationCanceledException) { logger.NotificacoesFalharam(fazenda.Id, erro); }
            try { await estoque.NotificarAsync(fazenda, parar); }
            catch (Exception erro) when (erro is not OperationCanceledException) { logger.NotificacoesFalharam(fazenda.Id, erro); }
            try { await ureia.NotificarAsync(fazenda.Id, notificacoes, relogio.Hoje, parar); }
            catch (Exception erro) when (erro is not OperationCanceledException) { logger.NotificacoesFalharam(fazenda.Id, erro); }
            try { await doSino.NotificarAsync(fazenda.Id, relogio.Hoje, parar); }
            catch (Exception erro) when (erro is not OperationCanceledException) { logger.NotificacoesFalharam(fazenda.Id, erro); }
            if (!comAvisoDoMercado.Contains(fazenda.Id)) continue;
            try { await mercado.NotificarAsync(fazenda, parar); }
            catch (Exception erro) when (erro is not OperationCanceledException) { logger.NotificacoesFalharam(fazenda.Id, erro); }
        }
    }
}
