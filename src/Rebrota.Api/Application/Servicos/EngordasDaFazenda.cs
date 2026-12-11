using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>Uma engorda da fazenda na conta: a engorda (para o estoque e os alertas), a projeção e o nome do lote.</summary>
public sealed record EngordaDaFazenda(EngordaNaConta Conta, CicloProjetado Projetado, string Lote);

/// <summary>
/// As engordas em andamento e as encerradas da fazenda, os números do confinamento e o produto do estoque de cada
/// alimento ligado.
/// </summary>
public sealed record EngordasNaFazenda(ParametrosConfinamento Numeros, IReadOnlyList<EngordaDaFazenda> Lista,
    IReadOnlyDictionary<long, ProdutoRacao> Produtos)
{
    /// <summary>O que os lotes comem e as saídas do depósito com a comida das engordas (<see cref="ServicoComidaDaEngorda"/>).</summary>
    public (IReadOnlyList<ConsumoRacao> Consumos, IReadOnlyList<SaidaRacao> Saidas) NoEstoque(IReadOnlyList<ConsumoRacao> consumos,
        IReadOnlyList<SaidaRacao> saidas, DateOnly hoje) =>
        Lista.Count == 0 ? (consumos, saidas) : ServicoComidaDaEngorda.NoEstoque(consumos, saidas, Lista.Select(e => e.Conta), Produtos, Numeros, hoje);
}

/// <summary>
/// Lê as engordas da fazenda que comem do estoque (em andamento e encerradas, com lote), com a projeção de cada uma
/// (<see cref="ContasDoCiclo"/>) e os tratos lançados. Lido uma vez por pedido: o estoque e a autonomia da mesma tela
/// usam a mesma leitura.
/// </summary>
public sealed class EngordasDaFazenda(RepositorioCiclos ciclos, RepositorioIngredientes ingredientes, RepositorioGado gado, ContasDoCiclo contas)
{
    private readonly Dictionary<Guid, EngordasNaFazenda> lidas = [];

    public async Task<EngordasNaFazenda> LerAsync(Guid fazendaId, CancellationToken cancelamento)
    {
        if (lidas.TryGetValue(fazendaId, out var lida)) return lida;
        var comLote = (await ciclos.ListarAsync(fazendaId, cancelamento))
            .Where(c => c.Status is StatusCiclo.Andamento or StatusCiclo.Encerrado && c.Dados.LoteId is not null).ToList();
        var (numeros, projetados) = await contas.ProjetarAsync(fazendaId, comLote, cancelamento);
        var lista = new List<EngordaDaFazenda>();
        if (projetados.Count > 0)
        {
            var lotes = (await gado.ListarDaFazendaAsync(fazendaId, cancelamento)).ToDictionary(l => l.Id);
            foreach (var p in projetados)
            {
                var c = p.Ciclo;
                var lote = lotes.GetValueOrDefault(c.Dados.LoteId!.Value);
                var cabecas = c.Status == StatusCiclo.Andamento && lote is not null ? lote.Quantidade : c.Dados.Cabecas;
                var tratos = await ciclos.TratosAsync(c.Id, cancelamento);
                lista.Add(new(new EngordaNaConta(c, cabecas, p.Fases, tratos, p.Ganho, p.Projecao.DataSaida), p, lote?.Nome ?? c.Nome));
            }
        }
        var produtos = lista.Count == 0 ? new Dictionary<long, ProdutoRacao>()
            : (await ingredientes.ComPrecoAsync(fazendaId, cancelamento)).Where(i => i.Ingrediente.Produto is not null)
                .ToDictionary(i => i.Ingrediente.Id, i => i.Ingrediente.Produto!);
        return lidas[fazendaId] = new(numeros, lista, produtos);
    }
}
