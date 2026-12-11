using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

using Rebrota.Api.Infrastructure;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Um ciclo com o plano de alimentação (fases com os alimentos e preços de hoje) e a projeção. Na engorda em andamento,
/// o <see cref="Ganho"/> medido nas pesagens do lote; quando ele refaz a engorda, a <see cref="Projecao"/> é a refeita e
/// a <see cref="Planejada"/>, a do plano.
/// </summary>
public sealed record CicloProjetado(CicloConfinamento Ciclo, IReadOnlyList<FasePlanejada> Fases, ProjecaoCiclo Projecao)
{
    public GanhoDoCiclo? Ganho { get; init; }
    public ProjecaoCiclo Planejada { get; init; } = Projecao;
}

/// <summary>
/// Junta o que a projeção do ciclo precisa (os números do confinamento da fazenda, os alimentos com o preço em uso e as
/// cotações da arroba e do boi magro) e chama a conta (<see cref="ServicoProjecao"/>). Na engorda em andamento, as
/// pesagens do lote refazem a conta com o ganho de verdade (<see cref="ServicoGanhoDoCiclo"/>). Serve à lista e ao plano.
/// </summary>
public sealed class ContasDoCiclo(RepositorioParametros parametros, RepositorioIngredientes ingredientes, RepositorioCotacoes cotacoes, RepositorioGado gado,
    Relogio relogio)
{
    /// <summary>A arroba da categoria e o boi magro de hoje, como nas contas da engorda (sem praça: a mais perto da fazenda).</summary>
    public async Task<(PrecoDeReferencia? Arroba, PrecoDeReferencia? Magro)> PrecosAsync(Guid fazendaId, CategoriaCotacao categoria,
        ParametrosConfinamento numeros, CancellationToken cancelamento = default)
    {
        var (hoje, validade) = (relogio.Hoje, (int)numeros.CotacaoValidadeDias);
        var arroba = ServicoCotacao.Referencia(await cotacoes.ParaContasAsync(fazendaId, categoria, UnidadeCotacao.Arroba, cancelamento),
            categoria, UnidadeCotacao.Arroba, hoje, validade, null);
        // Sem a cotação da vaca ou da novilha, a do boi gordo (como na tela de venda)
        if (arroba is null && categoria != CategoriaCotacao.BoiGordo)
            arroba = ServicoCotacao.Referencia(await cotacoes.ParaContasAsync(fazendaId, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, cancelamento),
                CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, hoje, validade, null);
        var magro = ServicoCotacao.Referencia(await cotacoes.ParaContasAsync(fazendaId, CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca, cancelamento),
                CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca, hoje, validade, null)
            ?? ServicoCotacao.Referencia(await cotacoes.ParaContasAsync(fazendaId, CategoriaCotacao.BoiMagro, UnidadeCotacao.Arroba, cancelamento),
                CategoriaCotacao.BoiMagro, UnidadeCotacao.Arroba, hoje, validade, null);
        return (arroba, magro);
    }

    public async Task<(ParametrosConfinamento Numeros, IReadOnlyList<CicloProjetado> Ciclos)> ProjetarAsync(Guid fazendaId,
        IReadOnlyList<CicloConfinamento> ciclos, CancellationToken cancelamento = default)
    {
        var numeros = await parametros.ParametrosAsync(fazendaId, cancelamento);
        if (ciclos.Count == 0) return (numeros, []);
        var alimentos = (await ingredientes.ComPrecoAsync(fazendaId, cancelamento)).ToDictionary(a => a.Ingrediente.Id, AlimentoNaDieta.De);
        var faltando = new Dictionary<long, AlimentoNaDieta>();
        foreach (var id in ciclos.SelectMany(c => c.Fases).SelectMany(f => f.Itens).Select(i => i.IngredienteId).Distinct().Where(i => !alimentos.ContainsKey(i)))
            if (await ingredientes.ObterAsync(fazendaId, id, cancelamento) is { } excluido)
                faltando[id] = new(excluido.Nome, excluido.Classe, excluido.Caroco, excluido.NaoUsual, excluido.Composicao, null, excluido.Id);

        var hoje = relogio.Hoje;
        var validade = (int)numeros.CotacaoValidadeDias;
        var porCategoria = new Dictionary<CategoriaCotacao, IReadOnlyList<Cotacao>>();
        foreach (var categoria in ciclos.Select(c => c.Dados.CategoriaVenda).Distinct())
            porCategoria[categoria] = await cotacoes.ParaContasAsync(fazendaId, categoria, UnidadeCotacao.Arroba, cancelamento);
        var magroPorCabeca = await cotacoes.ParaContasAsync(fazendaId, CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca, cancelamento);
        var magroPorArroba = await cotacoes.ParaContasAsync(fazendaId, CategoriaCotacao.BoiMagro, UnidadeCotacao.Arroba, cancelamento);
        var lotesEmAndamento = ciclos.Where(c => c.Status == StatusCiclo.Andamento && c.Dados.LoteId is not null).Select(c => c.Dados.LoteId!.Value).ToList();
        var pesagens = lotesEmAndamento.Count > 0 ? await gado.PesagensDosLotesAsync(lotesEmAndamento, cancelamento)
            : new Dictionary<Guid, IReadOnlyList<Pesagem>>();

        var lista = new List<CicloProjetado>();
        foreach (var ciclo in ciclos)
        {
            var d = ciclo.Dados;
            var fases = ServicoProjecao.Fases(ciclo.Fases, alimentos, id => faltando.GetValueOrDefault(id)
                ?? new AlimentoNaDieta("Alimento excluído", ClasseIngrediente.Concentrado, false, false, new(100m, 0m, 0m, 0m, 0m), null, id));
            var arroba = ServicoCotacao.Referencia(porCategoria[d.CategoriaVenda], d.CategoriaVenda, UnidadeCotacao.Arroba, hoje, validade, d.Praca);
            var magro = ServicoCotacao.Referencia(magroPorCabeca, CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca, hoje, validade, d.Praca)
                ?? ServicoCotacao.Referencia(magroPorArroba, CategoriaCotacao.BoiMagro, UnidadeCotacao.Arroba, hoje, validade, d.Praca);
            var planejada = ServicoProjecao.Projetar(d, fases, numeros, arroba, magro);
            if (ciclo.Status != StatusCiclo.Andamento || d.LoteId is not { } lote)
            {
                lista.Add(new(ciclo, fases, planejada));
                continue;
            }
            var ganho = ServicoGanhoDoCiclo.Medir(d, fases, numeros, pesagens.GetValueOrDefault(lote) ?? [], hoje);
            var refeita = ganho.Ajustado is { } ajustado ? ServicoProjecao.Projetar(ajustado, fases, numeros, arroba, magro) : planejada;
            lista.Add(new(ciclo, fases, refeita) { Ganho = ganho, Planejada = planejada });
        }
        return (numeros, lista);
    }
}
