using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Um gasto da engorda encerrada, já somado (a comida do cocho, a compra do gado magro, o frete...).</summary>
public sealed record GastoDaEngorda(string Nome, decimal Valor);

/// <summary>
/// Como foi a engorda encerrada, com o que foi lançado: a venda do lote no tempo da engorda, o peso de saída (média das
/// vendas com peso), os gastos e o que sobrou ou faltou.
/// </summary>
/// <param name="ReposicaoDoPlano">A compra do gado magro não foi lançada na engorda: entrou o valor do plano.</param>
/// <param name="ComidaSemPreco">Algum alimento do cocho está sem preço: a comida ficou de fora em parte.</param>
public sealed record ResultadoEngorda(
    DateOnly Encerrada,
    int Dias,
    int CabecasVendidas,
    decimal Receita,
    decimal? PesoSaidaKg,
    decimal? GmdReal,
    decimal? ArrobasProduzidas,
    IReadOnlyList<GastoDaEngorda> Gastos,
    bool ReposicaoDoPlano,
    bool ComidaSemPreco)
{
    public decimal TotalGastos => Gastos.Sum(g => g.Valor);
    public decimal Saldo => Receita - TotalGastos;
}

/// <summary>
/// A saída da engorda, sem banco: a conta de como foi, com o que foi lançado (não com o plano). A venda é a do lote
/// entre a entrada e o encerramento; a comida é a dos tratos lançados no preço em uso de cada alimento; os remédios são
/// os da saúde do lote no tempo da engorda e as despesas ligadas a ela; a compra do gado magro é a despesa lançada na
/// engorda ou, sem ela, a do plano (avisando).
/// </summary>
public static class ServicoSaida
{
    public static ResultadoEngorda Resultado(CicloConfinamento ciclo, IEnumerable<Venda> vendas, IEnumerable<Trato> tratos,
        IReadOnlyDictionary<long, decimal?> precoKg, IEnumerable<Despesa> despesas, IEnumerable<EventoSaude> saude, decimal? reposicaoPlanoCabeca,
        ParametrosConfinamento p)
    {
        var d = ciclo.Dados;
        var fim = ciclo.EncerradoEm ?? d.DataEntrada;
        bool NoTempo(DateOnly dia) => dia >= d.DataEntrada && dia <= fim;

        var doLote = vendas.Where(v => v.LoteId == d.LoteId && NoTempo(v.Data)).ToList();
        var cabecas = doLote.Sum(v => v.Animais);
        var comPeso = doLote.Where(v => v.PesoMedioKg is > 0).ToList();
        decimal? pesoSaida = comPeso.Count > 0
            ? Math.Round(comPeso.Sum(v => v.PesoMedioKg!.Value * v.Animais) / comPeso.Sum(v => v.Animais), 1, MidpointRounding.AwayFromZero) : null;
        var dias = fim.DayNumber - d.DataEntrada.DayNumber;
        decimal? gmd = pesoSaida is { } ps && dias > 0 ? Math.Round((ps - d.PesoEntradaKg) / dias, 2, MidpointRounding.AwayFromZero) : null;
        decimal? arrobas = pesoSaida is { } pf && cabecas > 0
            ? Math.Round((pf * p.RcSaidaPct - d.PesoEntradaKg * p.RcEntradaPct) / 100m / ServicoProjecao.KgPorArroba * cabecas, 1, MidpointRounding.AwayFromZero)
            : null;

        var daEngorda = despesas.Where(x => x.CicloId == ciclo.Id).ToList();
        var gastos = new List<GastoDaEngorda>();
        var reposicao = daEngorda.Where(x => x.Categoria == CategoriaDespesa.Reposicao).Sum(x => x.Valor);
        var doPlano = false;
        if (reposicao == 0 && reposicaoPlanoCabeca is { } porCabeca)
            (reposicao, doPlano) = (Math.Round(porCabeca * d.Cabecas, 2, MidpointRounding.AwayFromZero), true);
        if (reposicao > 0) gastos.Add(new(CategoriaDespesa.Reposicao.NomeCurto(), reposicao));

        var itens = tratos.Where(t => NoTempo(t.Data)).SelectMany(t => t.Dados.Itens).ToList();
        var semPreco = itens.Any(i => precoKg.GetValueOrDefault(i.IngredienteId) is null);
        var comida = Math.Round(itens.Sum(i => i.KgMnLote * (precoKg.GetValueOrDefault(i.IngredienteId) ?? 0m)), 2, MidpointRounding.AwayFromZero);
        if (comida > 0) gastos.Add(new("Comida do cocho", comida));

        var remedios = saude.Where(e => e.LoteId == d.LoteId && NoTempo(e.Data) && e.Custo is > 0).Sum(e => e.Custo!.Value)
            + daEngorda.Where(x => x.Categoria == CategoriaDespesa.Medicamentos).Sum(x => x.Valor);
        if (remedios > 0) gastos.Add(new(CategoriaDespesa.Medicamentos.NomeCurto(), remedios));
        gastos.AddRange(daEngorda.Where(x => x.Categoria is not (CategoriaDespesa.Reposicao or CategoriaDespesa.Medicamentos))
            .GroupBy(x => x.Categoria).OrderBy(g => g.Key).Select(g => new GastoDaEngorda(g.Key.NomeCurto(), g.Sum(x => x.Valor))));

        return new(fim, dias, cabecas, doLote.Sum(v => v.Valor), pesoSaida, gmd, arrobas, gastos, doPlano, semPreco);
    }

    /// <summary>As frases do produtor, sem sigla: quando acabou, a venda, o peso de saída, os gastos e o que sobrou ou faltou.</summary>
    public static IReadOnlyList<string> Frases(ResultadoEngorda r, FrasesConfinamento t, DateOnly hoje)
    {
        var frases = new List<string> { Servicos.Frases.Preencher(t.ResultadoEncerrada, ("data", Datas.PorExtenso(r.Encerrada, hoje)), ("dias", r.Dias)) };
        frases.Add(r.CabecasVendidas > 0
            ? Servicos.Frases.Preencher(t.ResultadoVendas, ("cabecas", ServicoCurral.Cabecas(r.CabecasVendidas, t)), ("valor", Numeros.Reais(r.Receita)))
            : t.ResultadoSemVenda);
        if (r.PesoSaidaKg is { } peso && r.GmdReal is { } gmd)
            frases.Add(Servicos.Frases.Preencher(t.ResultadoPeso, ("peso", Numeros.Inteiro((int)Math.Round(peso, MidpointRounding.AwayFromZero))),
                ("gmd", Numeros.Kg(Math.Round(gmd, 1, MidpointRounding.AwayFromZero)))));
        if (r.Gastos.Count > 0)
            frases.Add(Servicos.Frases.Preencher(t.ResultadoGastos, ("valor", Numeros.Reais(r.TotalGastos)),
                ("lista", string.Join("; ", r.Gastos.Select(g => $"{g.Nome.ToLowerInvariant()}, {Numeros.Reais(g.Valor)}")))));
        if (r.CabecasVendidas > 0)
            frases.Add(Servicos.Frases.Preencher(r.Saldo >= 0 ? t.ResultadoSobrou : t.ResultadoFaltou, ("valor", Numeros.Reais(Math.Abs(r.Saldo)))));
        if (r.ReposicaoDoPlano) frases.Add(t.ResultadoReposicaoPlano);
        if (r.ComidaSemPreco) frases.Add(t.ResultadoComidaSemPreco);
        return frases;
    }
}
