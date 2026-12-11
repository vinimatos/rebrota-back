using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// A situação do estoque de ração da fazenda (o que deve ter e até quando dá), lida do banco e calculada num lugar
/// só: o painel ("Ração acabando") e a tela de Alimentação e estoque mostram sempre o mesmo número.
/// </summary>
/// O corte da palma e da capineira plantadas (reserva no campo) entra como entrada sem custo; a comida das engordas do
/// confinamento sai do estoque pelo trato (<see cref="ServicoComidaDaEngorda"/>).
public sealed class EstoqueDaFazenda(RepositorioEstoque estoque, RepositorioVendaEComida campo, ServicoEstoque regra, EngordasDaFazenda engordas)
{
    public async Task<IReadOnlyList<SituacaoEstoque>> SituacaoAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento)
    {
        var (consumos, saidas) = await ConsumosESaidasAsync(fazendaId, hoje, cancelamento);
        return regra.Calcular(await ComprasEEntradasAsync(fazendaId, cancelamento), await estoque.ContagensAsync(fazendaId, cancelamento),
            consumos, hoje, saidas, await estoque.MinimosAsync(fazendaId, cancelamento));
    }

    /// <summary>O que os lotes comem e as saídas avulsas, com a comida das engordas (o que já comeram e o que comem por dia).</summary>
    public async Task<(IReadOnlyList<ConsumoRacao> Consumos, IReadOnlyList<SaidaRacao> Saidas)> ConsumosESaidasAsync(Guid fazendaId, DateOnly hoje,
        CancellationToken cancelamento) =>
        (await engordas.LerAsync(fazendaId, cancelamento)).NoEstoque(await estoque.ConsumosAsync(fazendaId, cancelamento),
            await estoque.SaidasAsync(fazendaId, cancelamento), hoje);

    /// <summary>As compras e, junto, os cortes das reservas no campo (entradas sem custo).</summary>
    public async Task<IReadOnlyList<CompraRacao>> ComprasEEntradasAsync(Guid fazendaId, CancellationToken cancelamento) =>
        [.. await estoque.ComprasAsync(fazendaId, cancelamento), .. ServicoVendaEComida.ComoEntradas(await campo.CortesAsync(fazendaId, cancelamento))];
}
