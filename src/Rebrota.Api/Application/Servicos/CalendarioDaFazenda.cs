using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Monta o calendário da seca da fazenda (<see cref="ServicoCalendario"/>) com a situação dela: palmais, pastos vedados,
/// lotes e lotes sem nota do corpo recente. Usado pela tela do calendário e pelo painel do Início.
/// </summary>
public sealed class CalendarioDaFazenda(RepositorioChuva chuva, RepositorioVendaEComida vendaEComida, RepositorioVedacao vedacoes,
    RepositorioGado gado, RepositorioEscore escores, RepositorioSaude saude, ServicoCalendario regra)
{
    /// <param name="lotes">Os lotes ativos, quando a tela já os buscou (senão, busca aqui).</param>
    /// <param name="vedadas">Os pastos vedados, quando a tela já os buscou.</param>
    public async Task<CalendarioSeca> MontarAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento,
        IReadOnlyList<LoteResumo>? lotes = null, IReadOnlyList<Vedacao>? vedadas = null)
    {
        lotes ??= await gado.ListarDaFazendaAsync(fazendaId, cancelamento);
        vedadas ??= await vedacoes.AbertasAsync(fazendaId, cancelamento);
        var comNotaRecente = (await escores.UltimasDaFazendaAsync(fazendaId, cancelamento))
            .Where(l => l.Notas.Count > 0 && hoje.DayNumber - l.Notas[0].Data.DayNumber <= ServicoEscore.DiasLembrete)
            .Select(l => l.LoteId).ToHashSet();
        var situacao = new SituacaoDaFazenda(
            (await vendaEComida.ReservasAsync(fazendaId, cancelamento)).Count(r => r.Tipo == TipoReserva.Palma),
            vedadas.Count,
            lotes.Count,
            lotes.Count(l => !comNotaRecente.Contains(l.Id)),
            lotes.Any(l => l.Categoria.Especie() == Especie.Bovino)
                ? ServicoCalendario.LotesSemVacina(lotes.Select(l => (l.Id, l.Nome, l.Categoria)), await saude.EventosAsync(fazendaId, cancelamento), hoje)
                : null);
        return regra.Montar(await chuva.ChuvaAsync(fazendaId, ServicoHoraDeMudar.InicioDasFotos, hoje, cancelamento), situacao, hoje);
    }
}
