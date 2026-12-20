using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// As perguntas de um toque sobre a comida dos lotes (<see cref="ServicoComidaDoLote"/>): lê os lotes ativos, tudo o que
/// eles comem, o "só pasto", as trocas combinadas e a conta do estoque de hoje.
/// </summary>
public sealed class ComidaDosLotesWeb(RepositorioGado gado, RepositorioComidaDoLote comidaDoLote, ServicoComidaDoLote regra, ServicoEstoque regraEstoque)
{
    /// <summary>As perguntas a partir das entradas da autonomia (que já trazem o estoque, o "só pasto" e as trocas).</summary>
    public async Task<IReadOnlyList<PerguntaDaComida>> PerguntasAsync(EntradasAutonomia entradas, CancellationToken cancelamento)
    {
        var (lotes, _) = await LotesAsync(entradas.FazendaId, entradas.SoPasto, cancelamento);
        return regra.Perguntas(lotes, entradas.Trocas ?? [], Estoque(entradas), entradas.Hoje);
    }

    /// <summary>A conta do estoque de hoje, a mesma da autonomia.</summary>
    public IReadOnlyList<SituacaoEstoque> Estoque(EntradasAutonomia e) => regraEstoque.Calcular(e.Compras, e.Contagens, e.Consumos, e.Hoje, e.Saidas);

    /// <summary>Os lotes ativos da fazenda com tudo o que comeram e comem (e o "só pasto").</summary>
    public async Task<(IReadOnlyList<LoteParaAComida> Lotes, IReadOnlyList<LoteResumo> Resumos)> LotesAsync(Guid fazendaId, IReadOnlySet<Guid>? soPasto,
        CancellationToken cancelamento)
    {
        var resumos = await gado.ListarDaFazendaAsync(fazendaId, cancelamento);
        if (resumos.Count == 0) return ([], resumos);
        var come = await gado.SuplementosDosLotesAsync(resumos.Select(l => l.Id), cancelamento);
        soPasto ??= await comidaDoLote.SoPastoAsync(fazendaId, cancelamento);
        return ([.. resumos.Select(l => new LoteParaAComida(l.Id, l.Nome, l.Quantidade, come.GetValueOrDefault(l.Id) ?? [], soPasto.Contains(l.Id)))], resumos);
    }
}
