using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Lê a fazenda e passa pelo <see cref="ServicoAvisosDoSino"/> na rodada de hora em hora do <c>GeradorDeNotificacoes</c>: dose
/// atrasada e lote sem vacina (dos lotes ativos) e, com a mesma conta de "O que merece sua atenção?", pasto muito seco e
/// represa baixa. Grava só o que é novo (a chave da notificação) e guarda a situação avisada em aberto até ela passar.
/// </summary>
public sealed class AvisosDoSino(RepositorioGado gado, RepositorioSaude saude, ServicoPainel painel, RepositorioNotificacoes notificacoes,
    RepositorioAvisosEmAberto abertos, ServicoAvisosDoSino regra)
{
    /// <summary>Grava os avisos novos da fazenda. Devolve quantos entraram.</summary>
    public async Task<int> NotificarAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento = default)
    {
        var novas = new List<NovaNotificacao>();
        var lotes = await gado.ListarDaFazendaAsync(fazendaId, cancelamento);
        if (lotes.Count > 0)
        {
            var ativos = lotes.Select(l => l.Id).ToHashSet();
            var eventos = (await saude.EventosAsync(fazendaId, cancelamento)).Where(e => ativos.Contains(e.LoteId)).ToList();
            novas.AddRange(regra.Doses(eventos, hoje));
            novas.AddRange(regra.SemVacina(lotes.Select(l => (l.Id, l.Nome, l.Categoria)), eventos, hoje));
        }

        var areas = (await painel.DaFazendaAsync(fazendaId, hoje, cancelamento))
            .Where(d => d.Area.Tipo != TipoArea.Represa).Select(d => d.Situacao).ToList();
        var (represas, _) = await painel.RepresasAsync(fazendaId, hoje, mostrarGado: true, cancelamento);
        var (abrir, fechar) = ServicoAvisosDoSino.Episodios(await abertos.AbertosAsync(fazendaId, cancelamento),
            regra.Situacoes(fazendaId, areas, represas, hoje));
        novas.AddRange(abrir.Select(a => a.Aviso));

        // A notificação primeiro: se a rodada cair no meio, o pior é um aviso de novo, nunca um que não saiu
        var gravadas = novas.Count == 0 ? 0 : await notificacoes.GravarAsync(fazendaId, novas, cancelamento);
        await abertos.AtualizarAsync(fazendaId, abrir.Select(a => a.Item), fechar, hoje, cancelamento);
        return gravadas;
    }
}
