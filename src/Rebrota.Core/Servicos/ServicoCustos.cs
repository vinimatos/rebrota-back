using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Custos fixos da fazenda, sem banco e sem tela: o total de cada mês, a parte de cada lote (pelo peso, em UA:
/// boi maior dá mais trabalho e come mais) e o custo da arroba com os custos fixos, ao lado do "só com a ração".
/// Lote sem peso fica fora da divisão (e a tela diz quantos).
/// </summary>
public sealed class ServicoCustos(Frases frases, ConfiguracaoGado configuracao)
{
    public const int TamanhoMaximoDescricao = 60;

    private FrasesCustos Textos => frases.Custos;

    /// <summary>
    /// O custo fixo do mês (<paramref name="mes"/> = dia 1), por categoria, e a parte de cada lote pela UA: os custos
    /// fixos mais as idas à fazenda do mês (<paramref name="deslocamento"/>, das despesas). Mês sem lote com peso: as idas
    /// ficam só nos totais.
    /// </summary>
    public CustoDoMes DoMes(IReadOnlyList<CustoFixo> custos, IReadOnlyList<LoteNoCusto> lotes, DateOnly mes, IEnumerable<Despesa>? deslocamento = null)
    {
        var doMes = custos.Where(c => c.ValeNo(mes)).ToList();
        var idas = deslocamento is null ? 0 : ServicoDeslocamento.DoMes(deslocamento, mes);
        var total = doMes.Sum(c => c.Valor) + idas;
        var porCategoria = doMes.GroupBy(c => c.Categoria).Select(g => (g.Key, g.Sum(c => c.Valor))).OrderByDescending(x => x.Item2).ToList();
        var comPeso = lotes.Where(l => l is { PesoKg: > 0, Quantidade: > 0 }).ToList();
        var uaTotal = comPeso.Sum(Ua);
        var partes = uaTotal <= 0 ? [] : comPeso.Select(l =>
        {
            var valor = Math.Round(total * Ua(l) / uaTotal, 2, MidpointRounding.AwayFromZero);
            return new ParteDoCusto(l.Id, l.Nome, valor, Math.Round(valor / l.Quantidade, 2, MidpointRounding.AwayFromZero));
        }).ToList();
        return new(mes, total - idas, porCategoria, partes, lotes.Count - comPeso.Count, idas);
    }

    /// <summary>
    /// A parte do lote nos custos fixos e nas idas à fazenda (<paramref name="despesas"/>, só as de deslocamento contam),
    /// por animal, durante o período de ganho, dividida pelas arrobas que o animal ganhou. Cada dia conta o valor do mês
    /// ÷ dias do mês, na proporção da UA do lote entre os lotes de hoje. Nulo sem ganho, sem peso ou sem custo no período.
    /// </summary>
    public decimal? FixoPorArroba(IReadOnlyList<CustoFixo> custos, LoteNoCusto lote, IReadOnlyList<LoteNoCusto> lotes, GanhoNoPeriodo periodo,
        IEnumerable<Despesa>? despesas = null)
    {
        var idas = (despesas ?? []).Where(d => d.EhDeslocamento).ToList();
        if (periodo.GanhoKg <= 0 || lote is not { PesoKg: > 0, Quantidade: > 0 }) return null;
        var uaTotal = lotes.Where(l => l is { PesoKg: > 0, Quantidade: > 0 }).Sum(Ua);
        if (uaTotal <= 0) return null;
        var parte = Ua(lote) / uaTotal;
        decimal total = 0;
        for (var dia = periodo.Inicio; dia < periodo.Fim; dia = dia.AddDays(1))
        {
            var mes = new DateOnly(dia.Year, dia.Month, 1);
            total += (custos.Where(c => c.ValeNo(mes)).Sum(c => c.Valor) + ServicoDeslocamento.DoMes(idas, mes)) / DateTime.DaysInMonth(dia.Year, dia.Month);
        }
        if (total <= 0) return null;
        var porAnimal = total * parte / lote.Quantidade;
        return Math.Round(porAnimal / (periodo.GanhoKg / configuracao.KgPorArroba), 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// "Com os custos fixos da fazenda, a arroba custou R$ 210,00." (somando a ração quando ela tem preço). Com idas à
    /// fazenda no período (<paramref name="comDeslocamento"/>), a frase diz "custos fixos e idas à fazenda".
    /// </summary>
    public string FraseArroba(decimal fixoPorArroba, decimal? racaoPorArroba, bool comDeslocamento = false)
    {
        var (comFixos, soFixos) = comDeslocamento ? (Textos.ArrobaComFixosEIdas, Textos.ArrobaSoFixosEIdas) : (Textos.ArrobaComFixos, Textos.ArrobaSoFixos);
        return racaoPorArroba is { } racao
            ? Preencher(comFixos, ("valor", Numeros.Reais(racao + fixoPorArroba)), ("fixos", Numeros.Reais(fixoPorArroba)))
            : Preencher(soFixos, ("valor", Numeros.Reais(fixoPorArroba)));
    }

    /// <summary>O lançamento: categoria, descrição (opcional), valor e mês. Erros por campo ("Descricao", "Valor", "Mes").</summary>
    /// <summary>
    /// Os gastos do mês (dia 1) numa lista só, para o produtor não precisar saber o que é "custo fixo" e o que é
    /// "despesa": primeiro as despesas do mês, da mais nova para a mais velha; depois os custos fixos que valem no mês, do
    /// maior para o menor. As excluídas já vêm fora (só as que valem).
    /// </summary>
    public static IReadOnlyList<GastoDoMes> GastosDoMes(IEnumerable<CustoFixo> custos, IEnumerable<Despesa> despesas, DateOnly mes) =>
    [
        .. despesas.Where(d => d.Data.Year == mes.Year && d.Data.Month == mes.Month)
            .OrderByDescending(d => d.Data).ThenByDescending(d => d.Id).Select(d => new GastoDoMes(null, d)),
        .. custos.Where(c => c.ValeNo(mes)).OrderByDescending(c => c.Valor).ThenBy(c => c.Id).Select(c => new GastoDoMes(c, null)),
    ];

    public static Dictionary<string, string> Validar(string? descricao, decimal? valor, DateOnly? mes, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (descricao is { Length: > 0 } d && d.Trim().Length > TamanhoMaximoDescricao) erros["Descricao"] = $"Use até {TamanhoMaximoDescricao} letras.";
        if (valor is null or <= 0) erros["Valor"] = "Informe o valor por mês, em reais, ex.: 1.800.";
        else if (valor > 10_000_000) erros["Valor"] = "Confira o valor.";
        if (mes is null) erros["Mes"] = "Escolha o mês.";
        else if (mes > new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(1)) erros["Mes"] = "Lance até o mês que vem.";
        return erros;
    }

    private decimal Ua(LoteNoCusto l) => l.Quantidade * l.PesoKg!.Value / configuracao.KgPorUa;
}
