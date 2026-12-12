using Rebrota.Core.Servicos;

namespace Rebrota.Api.Infrastructure;

/// <summary>
/// O "Buscar agora" da área técnica (como no protótipo): a rodada roda por trás, num escopo próprio, e a tela mostra o
/// andamento pelas rodadas gravadas em cotacao_busca. Se outra rodada da mesma fonte está executando, a busca não abre outra.
/// </summary>
public sealed class BuscaDeCotacoesAgora(IServiceScopeFactory escopos, IHostApplicationLifetime aplicacao, Relogio relogio,
    ILogger<BuscaDeCotacoesAgora> logger)
{
    /// <summary>As fontes que se busca daqui: o código da rota, o nome na tela e o código das rodadas no banco.</summary>
    public static readonly IReadOnlyList<(string Codigo, string Nome, string CodigoBusca)> Fontes =
        [("seagri", LeitorSeagri.Fonte, LeitorSeagri.CodigoBusca), ("bolsa", LeitorB3.Fonte, LeitorB3.CodigoBusca), ("agrodoc", LeitorAgroDoc.Fonte, LeitorAgroDoc.CodigoBusca)];

    /// <summary>Começa a rodada por trás. Falso: fonte desconhecida.</summary>
    public bool Iniciar(string fonte, Guid quem)
    {
        Func<IServiceProvider, DateOnly, CancellationToken, Task<ResultadoBuscaCotacao>>? buscar = fonte switch
        {
            "seagri" => (escopo, hoje, parar) => escopo.GetRequiredService<BuscaDeCotacoes>().BuscarAsync(hoje, quem, parar),
            "bolsa" => (escopo, hoje, parar) => escopo.GetRequiredService<BuscaDoBoiNaBolsa>().BuscarAsync(hoje, quem, parar),
            "agrodoc" => (escopo, hoje, parar) => escopo.GetRequiredService<BuscaDaAgroDoc>().BuscarAsync(hoje, relogio.Fuso, quem, parar),
            _ => null,
        };
        if (buscar is null) return false;
        var nome = Fontes.First(f => f.Codigo == fonte).Nome;
        var hoje = relogio.Hoje;
        var parar = aplicacao.ApplicationStopping;
        _ = Task.Run(async () =>
        {
            try
            {
                await using var escopo = escopos.CreateAsyncScope();
                var resultado = await buscar(escopo.ServiceProvider, hoje, parar);
                if (!resultado.Rodou) return;
                if (resultado.Motivo is { } motivo) logger.CotacoesForaDoAr(nome, motivo, resultado.Novas);
                else logger.CotacoesBuscadas(nome, resultado.Lidas, resultado.Novas, resultado.UltimaData);
            }
            catch (Exception erro) when (erro is not OperationCanceledException)
            {
                logger.CotacoesFalharam(nome, erro);
            }
        }, CancellationToken.None);
        return true;
    }
}
