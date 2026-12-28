using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Lê o banco (lotes, o que comem, chuva e previsão) e passa pelo <see cref="ServicoUreiaNaChuva"/>: o ponto de atenção do
/// Início e a notificação do sino (job de hora em hora) usam a mesma conta. Sem lote com ureia, nem lê a chuva.
/// </summary>
public sealed class UreiaNaChuvaDaFazenda(RepositorioGado gado, RepositorioChuva chuva, ServicoUreiaNaChuva regra)
{
    /// <summary>Os lotes com ureia e a chuva que dispara o aviso (nula: nenhuma).</summary>
    /// <param name="lotes">Os lotes ativos, quando quem chama já leu (o Início); nulo: lê aqui.</param>
    public async Task<(IReadOnlyList<LoteComUreia> Lotes, ChuvaParaUreia? Chuva, EpocaDasChuvas Epoca)> AvaliarAsync(Guid fazendaId, DateOnly hoje,
        IReadOnlyList<LoteResumo>? lotes = null, CancellationToken cancelamento = default)
    {
        lotes ??= await gado.ListarDaFazendaAsync(fazendaId, cancelamento);
        if (lotes.Count == 0) return ([], null, EpocaDasChuvas.DoSertao);
        var comUreia = ServicoUreiaNaChuva.ComUreia(lotes.Select(l => (l.Id, l.Nome)),
            await gado.SuplementosDosLotesAsync(lotes.Select(l => l.Id), cancelamento));
        if (comUreia.Count == 0) return ([], null, EpocaDasChuvas.DoSertao);

        // A série inteira: dela saem a época das chuvas da fazenda e, dentro da época, se a chuva pegou
        var serie = await chuva.ChuvaAsync(fazendaId, ServicoPainel.InicioDoHistorico, hoje, cancelamento);
        var epoca = EpocaDasChuvas.Da(serie, hoje);
        var inverno = epoca.Contem(hoje) ? ServicoInverno.Analisar(serie, epoca, epoca.AnoDe(hoje)) : null;
        var previsao = await chuva.PrevisaoAsync(fazendaId, hoje, cancelamento);
        return (comUreia, ServicoUreiaNaChuva.Gatilho(inverno, serie, previsao, epoca, hoje), epoca);
    }

    /// <summary>Os pontos de atenção do Início: um por lote com ureia, enquanto a chuva dispara.</summary>
    public async Task<IReadOnlyList<PontoDeAtencao>> PontosAsync(Guid fazendaId, DateOnly hoje, IReadOnlyList<LoteResumo> lotes,
        CancellationToken cancelamento = default)
    {
        var (comUreia, gatilho, _) = await AvaliarAsync(fazendaId, hoje, lotes, cancelamento);
        return regra.Pontos(comUreia, gatilho, hoje);
    }

    /// <summary>Grava as notificações do sino (uma por lote e por época). Devolve quantas são novas.</summary>
    public async Task<int> NotificarAsync(Guid fazendaId, RepositorioNotificacoes notificacoes, DateOnly hoje,
        CancellationToken cancelamento = default)
    {
        var (comUreia, gatilho, epoca) = await AvaliarAsync(fazendaId, hoje, null, cancelamento);
        var lista = regra.Notificacoes(comUreia, gatilho, epoca, hoje);
        return lista.Count == 0 ? 0 : await notificacoes.GravarAsync(fazendaId, lista, cancelamento);
    }
}
