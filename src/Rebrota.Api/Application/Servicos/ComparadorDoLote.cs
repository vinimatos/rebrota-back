using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>O que a partial _Comparacao mostra: a comparação, as frases, o lote, os números da conta, o plano (nulo: sem plano) e a arroba usada.</summary>
/// <param name="LinkConfinar">Sem engorda planejada: onde planejar uma (o link fica no cartão "Confinar").</param>
public sealed record ComparacaoNaTela(Comparacao Cmp, FrasesComparacao F, LoteParaComparar Lote, ParametrosConfinamento Numeros, DadosCiclo? Plano,
    PrecoDeReferencia? Arroba, DateOnly Hoje, string? LinkConfinar = null);

/// <summary>
/// O lote no pasto para o comparador "vender × segurar × confinar" (<see cref="ServicoComparador"/>), usado pelo
/// confinamento, pela ficha do lote e pelo Mercado: o peso de hoje (a última pesagem mais o ganho dela até hoje), o
/// ganho medido, o que ele come por dia em reais (preço do estoque) e o que acaba primeiro onde ele está (o pasto, pela
/// hora de mudar do satélite; a comida guardada; a água).
/// </summary>
public sealed class ComparadorDoLote(RepositorioGado gado, RepositorioAreas areas, EstoqueDaFazenda estoque, AutonomiaDaFazendaWeb autonomia,
    ServicoPainel painel, ServicoGanho regraGanho, Frases frases)
{
    /// <summary>O que o lote come hoje (ração, suplemento, comida guardada) e quanto isso custa por dia, pelo preço do estoque.</summary>
    public async Task<(IReadOnlyList<ConsumoRacao> Come, decimal ReaisDia)> ComidaAsync(Guid fazendaId, Guid loteId, DateOnly hoje,
        CancellationToken cancelamento)
    {
        var (consumos, _) = await estoque.ConsumosESaidasAsync(fazendaId, hoje, cancelamento);
        var compras = await estoque.ComprasEEntradasAsync(fazendaId, cancelamento);
        var come = consumos.Where(c => c.LoteId == loteId && c.Ate is null && c.Desde <= hoje).ToList();
        return (come, Math.Round(come.Sum(c => c.KgDiaPorAnimal * c.Animais * (ServicoEstoque.PrecoDoEstoque(compras, c.Produto) ?? 0m)), 2));
    }

    public async Task<LoteParaComparar> LoteAsync(Guid fazendaId, LoteResumo l, DateOnly hoje, CancellationToken cancelamento)
    {
        var t = frases.Confinamento;
        var pesagens = (await gado.PesagensDosLotesAsync([l.Id], cancelamento)).GetValueOrDefault(l.Id) ?? [];
        var ganho = regraGanho.GanhoParaProjetar(pesagens, hoje)?.GanhoPorDia;
        var desde = l.DataPeso is { } dataPeso ? Math.Clamp(hoje.DayNumber - dataPeso.DayNumber, 0, ServicoRepresa.DiasMaximosDeGanho) : 0;
        var peso = Math.Round(l.PesoKg!.Value + (ganho ?? 0m) * desde, 1, MidpointRounding.AwayFromZero);

        var (come, comidaDia) = await ComidaAsync(fazendaId, l.Id, hoje, cancelamento);

        var acaba = new List<(string OQue, DateOnly Quando)>();
        if (l.AreaId is { } areaId && await areas.ObterAsync(areaId, cancelamento) is { } area && area.FazendaId == fazendaId
            && await painel.HoraDeMudarAsync(area, hoje, cancelamento) is { De: { } pasto })
            acaba.Add((t.CompararAcabaPasto, pasto));
        var entradas = await autonomia.EntradasAsync(fazendaId, hoje, cancelamento);
        var conta = autonomia.Calcular(entradas);
        if (come.Count > 0 && conta.Comida is { NaoAcaba: false, De: { } comida }) acaba.Add((t.CompararAcabaComida, comida));
        if (ServicoAlertasDaEngorda.AguaDoLote(conta, entradas, l.Id) is { NaoAcaba: false, De: { } agua } fonte)
            acaba.Add((Frases.Preencher(t.CompararAcabaAgua, ("fonte", fonte.Nome)), agua));
        return new(l.Nome, l.Quantidade, peso, ganho, comidaDia, acaba.Count > 0 ? acaba.MinBy(a => a.Quando) : ((string, DateOnly)?)null);
    }
}
