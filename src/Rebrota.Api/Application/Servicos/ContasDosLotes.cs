using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

using Rebrota.Api.Infrastructure;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// "Quanto o lote vai dar" de um lote, pronta para a tela: a conta informada (nula: falta a compra), o resultado (nulo:
/// falta o ganho por dia ou o peso), a arroba usada e de onde veio o custo da fazenda.
/// </summary>
public sealed record ContaNaTela(LoteResumo Lote, ContaDoLote? Conta, ResultadoDoLote? Resultado, PracaComPreco? Arroba, decimal CustoMesCabeca,
    OrigemCustoFazenda OrigemCusto, decimal? GanhoMedido, decimal SuplementoDia = 0)
{
    /// <summary>O suplemento principal que o lote come hoje e a dose dele (nulo: nenhum com preço, ou o lote sem peso).</summary>
    public SuplementoDoLote? Suplemento { get; init; }

    /// <summary>O ganho das pesagens abaixo da meta informada, com o que custa (nulo: não está abaixo ou falta dado).</summary>
    public GanhoAbaixoDaMeta? GanhoAbaixo { get; init; }

    public bool FaltaCompra => Conta is null;
    public bool FaltaGanho => Conta is not null && Resultado is null;
}

/// <summary>
/// Junta o que a conta do lote pede (a compra, o peso e as pesagens, os custos fixos, as despesas do lote e a arroba de
/// hoje na praça mais perto) e chama a regra do Core (<see cref="ServicoResultadoDoLote"/>). A mesma conta serve à
/// página do lote, à lista do rebanho e ao Início, para os números serem os mesmos em todo lugar.
/// </summary>
public sealed class ContasDosLotes(RepositorioContaDoLote contas, RepositorioGado gado, RepositorioCustos custos, RepositorioDespesas despesas,
    PracasDaFazenda pracas, ServicoResultadoDoLote regra, ServicoCustos regraCustos, ServicoGanho ganho, ServicoSuplementoQuePaga regraSuplemento,
    Relogio relogio)
{
    /// <summary>As contas dos lotes de corte ativos da fazenda (lote de leite, cabras e ovelhas ficam fora), na ordem da lista.</summary>
    public async Task<IReadOnlyList<ContaNaTela>> DaFazendaAsync(Core.Dominio.Fazenda fazenda, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var lotes = (await gado.ListarDaFazendaAsync(fazenda.Id, cancelamento))
            .Where(l => l.Finalidade == FinalidadeLote.Corte && ServicoResultadoDoLote.CotacaoDaVenda(l.Categoria) is not null).ToList();
        if (lotes.Count == 0) return [];
        var dasContas = await contas.DaFazendaAsync(fazenda.Id, cancelamento);
        var pesagens = await gado.PesagensDosLotesAsync(lotes.Select(l => l.Id), cancelamento);
        var comidas = await gado.SuplementosDosLotesAsync(lotes.Select(l => l.Id), cancelamento);
        var todasDespesas = await despesas.ValendoAsync(fazenda.Id, cancelamento);
        var mes = new DateOnly(hoje.Year, hoje.Month, 1);
        var partes = regraCustos.DoMes(await custos.ListarAsync(fazenda.Id, cancelamento), await custos.LotesAsync(fazenda.Id, cancelamento), mes,
            todasDespesas.Where(d => d.EhDeslocamento)).Lotes.ToDictionary(p => p.LoteId);
        var arrobas = new Dictionary<CategoriaCotacao, PracaComPreco?>();

        var lista = new List<ContaNaTela>();
        foreach (var l in lotes)
        {
            var medido = ganho.GanhoParaProjetar(pesagens.GetValueOrDefault(l.Id) ?? [], hoje)?.GanhoPorDia;
            var categoria = ServicoResultadoDoLote.CotacaoDaVenda(l.Categoria)!.Value;
            if (!arrobas.TryGetValue(categoria, out var arroba))
                arrobas[categoria] = arroba = (await pracas.CarregarAsync(fazenda, categoria, cancelamento))?.Sugerida;
            // O suplemento principal e o ganho a mais que paga, pela arroba de hoje ("O suplemento se paga?")
            var principal = ServicoSuplementoQuePaga.Principal(comidas.GetValueOrDefault(l.Id));
            SuplementoDoLote? comida = principal is not null && regraSuplemento.DoLote(principal, l.PesoKg, arroba?.Preco) is { } dose
                ? new SuplementoDoLote(principal, dose) : null;
            if (!dasContas.TryGetValue(l.Id, out var conta))
            {
                lista.Add(new(l, null, null, arroba, 0, OrigemCustoFazenda.Nenhum, medido) { Suplemento = comida });
                continue;
            }
            var (custoMes, origem) = conta.CustoMesCabeca is { } informado ? (informado, OrigemCustoFazenda.Informado)
                : partes.TryGetValue(l.Id, out var parte) && parte.PorCabeca > 0 ? (parte.PorCabeca, OrigemCustoFazenda.CustosFixos)
                : (0m, OrigemCustoFazenda.Nenhum);
            // A compra dos animais lançada como despesa (reposição) já está no valor pago: não entra de novo
            var outros = todasDespesas.Where(d => d.LoteId == l.Id && d.Categoria != CategoriaDespesa.Reposicao && d.Data >= conta.DataEntrada).Sum(d => d.Valor);
            // O peso de partida: a pesagem mais nova, se é depois da entrada; senão o peso da entrada
            var (peso, dataPeso) = l is { PesoKg: { } p, DataPeso: { } dp } && dp >= conta.DataEntrada ? (p, dp) : (conta.PesoEntradaKg, conta.DataEntrada);
            // Sem o gasto do suplemento informado na conta, o que o lote come hoje (com preço), de hoje até a venda
            var suplementoDia = conta.Suplemento is null ? CustoDoDia(comidas.GetValueOrDefault(l.Id)) : 0;
            var entrada = new EntradaResultado(l.Quantidade, conta.ValorCompra, conta.DataEntrada, peso, dataPeso, conta.MetaRecriaArrobas,
                conta.MetaVendaArrobas, conta.GanhoRecria, conta.GanhoEngorda, medido, conta.Suplemento ?? 0, custoMes, outros, arroba?.Preco, suplementoDia);
            var resultado = regra.Calcular(entrada, hoje);
            // Ganhando abaixo da meta informada, a conta segue o ganho das pesagens (o aviso diz a diferença)
            var abaixo = resultado is null ? null : regra.GanhoAbaixo(entrada, resultado, hoje);
            lista.Add(new(l, conta, abaixo?.PelasPesagens ?? resultado, arroba, custoMes, origem, medido, suplementoDia)
            {
                Suplemento = comida,
                GanhoAbaixo = abaixo,
            });
        }
        return lista;
    }

    /// <summary>O que o lote come hoje, em reais por animal por dia (só o que tem preço).</summary>
    public static decimal CustoDoDia(IEnumerable<Suplemento>? suplementos) =>
        Math.Round((suplementos ?? []).Where(s => s is { EmUso: true, PrecoKg: > 0 }).Sum(s => s.KgDiaPorAnimal * s.PrecoKg!.Value), 2, MidpointRounding.AwayFromZero);

    /// <summary>A conta de um lote (nula: o lote não tem essa conta, como lote de leite ou de cabras).</summary>
    public async Task<ContaNaTela?> DoLoteAsync(Core.Dominio.Fazenda fazenda, Guid loteId, CancellationToken cancelamento) =>
        (await DaFazendaAsync(fazenda, cancelamento)).FirstOrDefault(c => c.Lote.Id == loteId);

    /// <summary>
    /// O custo da fazenda por cabeça por mês, dos custos fixos lançados, para gado que ainda vai ser comprado: a mesma
    /// divisão da conta do lote (pelo peso de cada lote), com os animais da compra já contados entre os da fazenda. Sem o
    /// número de animais ou o peso, a média por cabeça de hoje. Nula: nada lançado.
    /// </summary>
    public async Task<decimal?> CustoPorCabecaAsync(Guid fazendaId, int? animais, decimal? pesoKg, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var idas = (await despesas.ValendoAsync(fazendaId, cancelamento)).Where(d => d.EhDeslocamento);
        var lotes = (await custos.LotesAsync(fazendaId, cancelamento)).ToList();
        var compra = animais is > 0 && pesoKg is > 0 ? new LoteNoCusto(Guid.Empty, "", animais.Value, pesoKg) : null;
        if (compra is not null) lotes.Add(compra);
        var doMes = regraCustos.DoMes(await custos.ListarAsync(fazendaId, cancelamento), lotes, new DateOnly(hoje.Year, hoje.Month, 1), idas);
        if (compra is not null)
            return doMes.Lotes.FirstOrDefault(l => l.LoteId == Guid.Empty) is { PorCabeca: > 0 } parte ? parte.PorCabeca : null;
        var cabecas = lotes.Where(l => l is { PesoKg: > 0 }).Sum(l => l.Quantidade);
        return doMes.Lotes.Count == 0 || cabecas == 0 ? null : Math.Round(doMes.Lotes.Sum(p => p.Valor) / cabecas, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>O ganho por dia médio dos lotes da fazenda nas últimas pesagens (nulo: nenhum lote com dado).</summary>
    public async Task<decimal?> GanhoMedioAsync(Guid fazendaId, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var lotes = (await gado.ListarDaFazendaAsync(fazendaId, cancelamento)).Where(l => l.Finalidade == FinalidadeLote.Corte).ToList();
        var pesagens = await gado.PesagensDosLotesAsync(lotes.Select(l => l.Id), cancelamento);
        var comidas = await gado.SuplementosDosLotesAsync(lotes.Select(l => l.Id), cancelamento);
        var ganhos = lotes.Select(l => ganho.GanhoParaProjetar(pesagens.GetValueOrDefault(l.Id) ?? [], hoje)).Where(g => g is { GanhoPorDia: > 0 })
            .Select(g => g!.GanhoPorDia).ToList();
        return ganhos.Count == 0 ? null : Math.Round(ganhos.Average(), 2, MidpointRounding.AwayFromZero);
    }
}

/// <summary>A linha da conta no cartão do lote e no Início: o texto, a situação (nula: falta dado) e se é pendência.</summary>
public sealed record LinhaDaConta(string Texto, SituacaoResultado? Situacao, bool Pendente)
{
    public static LinhaDaConta De(ContaNaTela c, ServicoResultadoDoLote regra, FrasesResultadoLote t) =>
        c.FaltaCompra ? new(t.SeloSemConta, null, true)
        : c.Resultado is not { } r ? new(t.FaltaGanhoCurto, null, true)
        : new(regra.Resumo(r), r.Situacao, false);
}

/// <summary>O selo do resultado: lucro em verde, empate em cinza, prejuízo em marrom (o texto diz o que é).</summary>
public static class SeloDoResultado
{
    public static Selo Selo(SituacaoResultado situacao) => situacao switch
    {
        SituacaoResultado.Lucro => Core.Dominio.Selo.Bom,
        SituacaoResultado.Empata => Core.Dominio.Selo.Normal,
        SituacaoResultado.Prejuizo => Core.Dominio.Selo.Critico,
        _ => Core.Dominio.Selo.SemDados,
    };

    public static string Texto(SituacaoResultado situacao, FrasesResultadoLote t) => situacao switch
    {
        SituacaoResultado.Lucro => t.SeloLucro,
        SituacaoResultado.Empata => t.SeloEmpata,
        SituacaoResultado.Prejuizo => t.SeloPrejuizo,
        _ => "",
    };

    /// <summary>A cor da manchete ("Lucro de R$ 32.000"): verde no lucro, vermelho no prejuízo.</summary>
    public static string CorManchete(SituacaoResultado situacao) => situacao switch
    {
        SituacaoResultado.Lucro => "text-verde-800 dark:text-(--fi-green-text)",
        SituacaoResultado.Prejuizo => "text-red-700 dark:text-(--fi-danger-text)",
        _ => "text-stone-950 dark:text-white",
    };
}

/// <summary>
/// "Quanto o gado vai dar" no Início e no Rebanho: a soma pela arroba de hoje (nula: nenhum lote com a conta e o preço),
/// os lotes com conta (os que pedem atenção primeiro: prejuízo, falta o ganho, empate, sem preço, lucro) e os que ainda
/// não têm a compra (um bloco só, com os nomes).
/// </summary>
public sealed record GadoQueDa(string? Total, SituacaoResultado? SituacaoTotal, IReadOnlyList<ContaComLinha> ComConta,
    IReadOnlyList<ContaNaTela> SemCompra)
{
    /// <summary>O lote cujo suplemento mais custa por dia (nulo: nenhum lote come suplemento com preço).</summary>
    public ContaNaTela? Suplemento { get; init; }

    public static GadoQueDa? Montar(IReadOnlyList<ContaNaTela> contas, ServicoResultadoDoLote regra, FrasesResultadoLote t)
    {
        if (contas.Count == 0) return null;
        var soma = ServicoResultadoDoLote.Somar(contas.Where(c => c.Resultado is not null).Select(c => c.Resultado!));
        static int Ordem(LinhaDaConta l) => l.Situacao switch
        {
            SituacaoResultado.Prejuizo => 0,
            null => 1,
            SituacaoResultado.Empata => 2,
            SituacaoResultado.SemPreco => 3,
            _ => 4,
        };
        var comConta = contas.Where(c => !c.FaltaCompra).Select(c => new ContaComLinha(c, LinhaDaConta.De(c, regra, t)))
            .OrderBy(x => Ordem(x.Linha)).ThenBy(x => x.Conta.Resultado?.Resultado ?? 0).ToList();
        // O suplemento que mais pesa por dia no lote todo, para a linha "O suplemento se paga?" do Início
        var suplemento = contas.Where(c => c.Suplemento is not null).OrderByDescending(c => c.Suplemento!.Dose.CustoDia * c.Lote.Quantidade).FirstOrDefault();
        return new(soma is { } s ? regra.Total(s) : null, soma?.Situacao, comConta, [.. contas.Where(c => c.FaltaCompra)]) { Suplemento = suplemento };
    }
}

/// <summary>Um lote com conta e a linha dele em "Quanto o gado vai dar".</summary>
public sealed record ContaComLinha(ContaNaTela Conta, LinhaDaConta Linha);

/// <summary>O suplemento principal que o lote come hoje e a dose dele.</summary>
public sealed record SuplementoDoLote(Suplemento Comida, DoseSuplemento Dose);
