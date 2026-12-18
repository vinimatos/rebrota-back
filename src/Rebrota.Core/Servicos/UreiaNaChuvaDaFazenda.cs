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
    public async Task<(IReadOnlyList<LoteComUreia> Lotes, ChuvaParaUreia? Chuva)> AvaliarAsync(Guid fazendaId, DateOnly hoje,
        IReadOnlyList<LoteResumo>? lotes = null, CancellationToken cancelamento = default)
    {
        lotes ??= await gado.ListarDaFazendaAsync(fazendaId, cancelamento);
        if (lotes.Count == 0) return ([], null);
        var comUreia = ServicoUreiaNaChuva.ComUreia(lotes.Select(l => (l.Id, l.Nome)),
            await gado.SuplementosDosLotesAsync(lotes.Select(l => l.Id), cancelamento));
        if (comUreia.Count == 0) return ([], null);

        // Na época, desde 1º de outubro (para saber se a chuva pegou); fora dela, só os últimos dias
        var naEpoca = ServicoInverno.NaEpoca(hoje);
        var ano = ServicoInverno.AnoDoInverno(hoje);
        var desde = naEpoca ? new DateOnly(ano, ServicoInverno.MesInicio, 1) : hoje.AddDays(-ServicoUreiaNaChuva.DiasDaChuva);
        var serie = await chuva.ChuvaAsync(fazendaId, desde, hoje, cancelamento);
        var inverno = naEpoca ? ServicoInverno.Analisar(serie, ano) : null;
        var previsao = await chuva.PrevisaoAsync(fazendaId, hoje, cancelamento);
        return (comUreia, ServicoUreiaNaChuva.Gatilho(inverno, serie, previsao, hoje));
    }

    /// <summary>Os pontos de atenção do Início: um por lote com ureia, enquanto a chuva dispara.</summary>
    public async Task<IReadOnlyList<PontoDeAtencao>> PontosAsync(Guid fazendaId, DateOnly hoje, IReadOnlyList<LoteResumo> lotes,
        CancellationToken cancelamento = default)
    {
        var (comUreia, gatilho) = await AvaliarAsync(fazendaId, hoje, lotes, cancelamento);
        return regra.Pontos(comUreia, gatilho, hoje);
    }

    /// <summary>Grava as notificações do sino (uma por lote e por época). Devolve quantas são novas.</summary>
    public async Task<int> NotificarAsync(Guid fazendaId, RepositorioNotificacoes notificacoes, DateOnly hoje,
        CancellationToken cancelamento = default)
    {
        var (comUreia, gatilho) = await AvaliarAsync(fazendaId, hoje, null, cancelamento);
        var lista = regra.Notificacoes(comUreia, gatilho, hoje);
        return lista.Count == 0 ? 0 : await notificacoes.GravarAsync(fazendaId, lista, cancelamento);
    }
}
