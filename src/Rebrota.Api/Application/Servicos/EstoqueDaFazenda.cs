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
    public async Task<IReadOnlyList<SituacaoEstoque>> SituacaoAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento) =>
        (await CalcularAsync(fazendaId, hoje, cancelamento)).Situacao;

    /// <summary>A situação de cada produto e, da mesma leitura, o que os lotes comem sem estar no estoque (o app não desconta).</summary>
    public async Task<EstoqueCalculado> CalcularAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento)
    {
        var (consumos, saidas) = await ConsumosESaidasAsync(fazendaId, hoje, cancelamento);
        var situacao = regra.Calcular(await ComprasEEntradasAsync(fazendaId, cancelamento), await estoque.ContagensAsync(fazendaId, cancelamento),
            consumos, hoje, saidas, await estoque.MinimosAsync(fazendaId, cancelamento));
        return new(situacao, ServicoEstoque.SemEstoque(consumos, [.. situacao.Select(s => s.Produto)], hoje));
    }

    /// <summary>
    /// A situação de cada produto com o que resta das reservas no campo (palma e capineira não cortadas) somado ao estoque,
    /// como na conta da seca: a lotação usa esta, para as duas telas contarem a mesma comida.
    /// </summary>
    public async Task<(IReadOnlyList<SituacaoEstoque> Situacao, IReadOnlyList<ReservaNoCampo> NoCampo)> SituacaoComCampoAsync(Guid fazendaId, DateOnly hoje,
        CancellationToken cancelamento)
    {
        var (consumos, saidas) = await ConsumosESaidasAsync(fazendaId, hoje, cancelamento);
        var noCampo = await campo.ReservasAsync(fazendaId, cancelamento);
        var situacao = regra.Calcular([.. await ComprasEEntradasAsync(fazendaId, cancelamento), .. ServicoVendaEComida.RestoNoCampo(noCampo, hoje)],
            await estoque.ContagensAsync(fazendaId, cancelamento), consumos, hoje, saidas);
        return (situacao, noCampo);
    }

    /// <summary>O que os lotes comem e as saídas avulsas, com a comida das engordas (o que já comeram e o que comem por dia).</summary>
    public async Task<(IReadOnlyList<ConsumoRacao> Consumos, IReadOnlyList<SaidaRacao> Saidas)> ConsumosESaidasAsync(Guid fazendaId, DateOnly hoje,
        CancellationToken cancelamento) =>
        (await engordas.LerAsync(fazendaId, cancelamento)).NoEstoque(await estoque.ConsumosAsync(fazendaId, hoje, cancelamento),
            await estoque.SaidasAsync(fazendaId, cancelamento), hoje);

    /// <summary>As compras e, junto, os cortes das reservas no campo (entradas sem custo).</summary>
    public async Task<IReadOnlyList<CompraRacao>> ComprasEEntradasAsync(Guid fazendaId, CancellationToken cancelamento) =>
        [.. await estoque.ComprasAsync(fazendaId, cancelamento), .. ServicoVendaEComida.ComoEntradas(await campo.CortesAsync(fazendaId, cancelamento))];
}

/// <summary>A conta do estoque da fazenda: cada produto e o que os lotes comem sem estar no estoque.</summary>
public sealed record EstoqueCalculado(IReadOnlyList<SituacaoEstoque> Situacao, IReadOnlyList<ComidaSemEstoque> SemEstoque);
