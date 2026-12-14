using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>O que a fazenda gastou num mês: custos fixos, despesas, ração comprada e as idas à fazenda (com os km).</summary>
public sealed record MesFinanceiro(int Mes, decimal Fixos, decimal Despesas, decimal Racao, decimal Deslocamento = 0, decimal Km = 0)
{
    public decimal Total => Fixos + Despesas + Racao + Deslocamento;
}

/// <summary>Uma linha do "por tipo": o grupo (custos fixos, despesas, alimentação), o tipo e o valor no ano.</summary>
public sealed record GastoPorTipo(string Grupo, string Tipo, decimal Valor);

/// <summary>As despesas ligadas a um lote no ano (lote nulo: da fazenda, sem lote).</summary>
public sealed record GastoDoLote(Guid? LoteId, string Nome, decimal Valor);

/// <summary>O relatório de um ano: mês a mês, por tipo e as despesas de cada lote.</summary>
public sealed record RelatorioAnual(int Ano, IReadOnlyList<MesFinanceiro> Meses, IReadOnlyList<GastoPorTipo> PorTipo, IReadOnlyList<GastoDoLote> PorLote)
{
    public decimal Fixos => Meses.Sum(m => m.Fixos);
    public decimal Despesas => Meses.Sum(m => m.Despesas);
    public decimal Racao => Meses.Sum(m => m.Racao);
    public decimal Deslocamento => Meses.Sum(m => m.Deslocamento);
    public decimal Km => Meses.Sum(m => m.Km);
    public decimal Total => Meses.Sum(m => m.Total);
}

/// <summary>
/// Relatório financeiro da fazenda, sem banco e sem tela. Soma o que já está lançado, sem lançar nada de novo: os
/// custos fixos de cada mês (o que vale naquele mês), as despesas pelo dia e a ração pelas compras do estoque. No
/// ano em curso, só até o mês de hoje (o custo fixo do mês que vem ainda não aconteceu). Os lançamentos excluídos
/// não chegam aqui. As idas à fazenda (deslocamento) são despesas, mas somam à parte (com os km), fora das "Despesas"
/// e da conta de cada lote.
/// </summary>
public static class RelatorioFinanceiro
{
    public const string GrupoFixos = "Custos fixos";
    public const string GrupoDespesas = "Despesas";
    public const string GrupoAlimentacao = "Alimentação";
    public const string GrupoDeslocamento = "Deslocamento";

    public static RelatorioAnual Montar(int ano, IReadOnlyList<CustoFixo> custos, IReadOnlyList<Despesa> despesas, IReadOnlyList<CompraRacao> compras,
        DateOnly hoje)
    {
        var ultimoMes = ano < hoje.Year ? 12 : ano == hoje.Year ? hoje.Month : 0;
        var meses = Enumerable.Range(1, ultimoMes).Select(m =>
        {
            var mes = new DateOnly(ano, m, 1);
            var doMes = despesas.Where(d => d.Data.Year == ano && d.Data.Month == m && d.Data <= hoje).ToList();
            return new MesFinanceiro(m,
                custos.Where(c => c.ValeNo(mes)).Sum(c => c.Valor),
                doMes.Where(d => !d.EhDeslocamento).Sum(d => d.Valor),
                compras.Where(c => c.Data.Year == ano && c.Data.Month == m && c.Data <= hoje).Sum(c => c.Valor),
                doMes.Where(d => d.EhDeslocamento).Sum(d => d.Valor),
                ServicoDeslocamento.KmTotal(doMes));
        }).ToList();

        bool NoAno(DateOnly data) => data.Year == ano && data <= hoje;
        var porTipo = new List<GastoPorTipo>();
        porTipo.AddRange(Enum.GetValues<CategoriaCusto>()
            .Select(c => new GastoPorTipo(GrupoFixos, c.Nome(), Enumerable.Range(1, ultimoMes)
                .Sum(m => custos.Where(x => x.Categoria == c && x.ValeNo(new DateOnly(ano, m, 1))).Sum(x => x.Valor)))));
        porTipo.AddRange(RotulosDespesa.NoFormulario
            .Select(c => new GastoPorTipo(GrupoDespesas, c.NomeCurto(), despesas.Where(d => d.Categoria == c && NoAno(d.Data)).Sum(d => d.Valor))));
        var idas = despesas.Where(d => d.EhDeslocamento && NoAno(d.Data)).ToList();
        var km = ServicoDeslocamento.KmTotal(idas);
        porTipo.Add(new(GrupoDeslocamento, CategoriaDespesa.Deslocamento.Nome() + (km > 0 ? $" ({Numeros.UmaCasa(km)} km)" : ""), idas.Sum(d => d.Valor)));
        porTipo.AddRange(compras.Where(c => NoAno(c.Data)).GroupBy(c => c.Produto.Chave)
            .Select(g => new GastoPorTipo(GrupoAlimentacao, g.First().Produto.NomeNaTela, g.Sum(c => c.Valor))));

        var porLote = despesas.Where(d => NoAno(d.Data) && !d.EhDeslocamento).GroupBy(d => d.LoteId)
            .Select(g => new GastoDoLote(g.Key, g.Key is null ? "Da fazenda (sem lote)" : g.First().LoteNome ?? "Lote", g.Sum(d => d.Valor)))
            .OrderBy(l => l.LoteId is null).ThenByDescending(l => l.Valor).ToList();

        return new(ano, meses, [.. porTipo.Where(t => t.Valor > 0).OrderBy(t => t.Grupo switch { GrupoFixos => 0, GrupoDespesas => 1, GrupoDeslocamento => 2, _ => 3 })
            .ThenByDescending(t => t.Valor)], porLote);
    }

    /// <summary>
    /// O mesmo período do ano anterior, para comparar: o ano passado inteiro quando <paramref name="ano"/> já fechou; no
    /// ano em curso, de janeiro até o mesmo dia de hoje no ano passado. Nulo se o ano anterior não tem nada lançado.
    /// </summary>
    public static RelatorioAnual? MesmoPeriodoDoAnoAnterior(int ano, IReadOnlyList<CustoFixo> custos, IReadOnlyList<Despesa> despesas,
        IReadOnlyList<CompraRacao> compras, DateOnly hoje)
    {
        if (ano > hoje.Year || ano <= 1) return null;
        var limite = ano < hoje.Year ? new DateOnly(ano - 1, 12, 31) : hoje.AddYears(-1);
        var anterior = Montar(ano - 1, custos, despesas, compras, limite);
        return anterior.Total > 0 ? anterior : null;
    }

    /// <summary>
    /// O que se destaca no ano, em frases curtas para quem não lê tabela: a comparação com o mesmo período do ano
    /// anterior, o mês de maior gasto, a parte que mais pesou (custos fixos, despesas, ração, idas), o tipo de gasto
    /// que mais pesou e a média por mês. Cada frase só aparece quando diz algo (uma parte só não tem "maior parte").
    /// </summary>
    public static IReadOnlyList<string> Destaques(RelatorioAnual r, RelatorioAnual? anterior, FrasesRelatorioGastos t)
    {
        if (r.Total <= 0) return [t.SemGastos];
        var frases = new List<string>();
        if (anterior is { Total: > 0 })
        {
            var diferenca = (r.Total - anterior.Total) / anterior.Total;
            var modelo = Math.Abs(diferenca) < 0.03m ? t.ComparaIgual : diferenca > 0 ? t.ComparaMais : t.ComparaMenos;
            frases.Add(Frases.Preencher(modelo, ("pct", Porcento(Math.Abs(diferenca), t)), ("ano", anterior.Ano), ("valor", Numeros.Reais(anterior.Total))));
        }
        var maior = r.Meses.OrderByDescending(m => m.Total).ThenBy(m => m.Mes).First();
        frases.Add(Frases.Preencher(t.MaiorMes, ("mes", Datas.NomeDoMes(maior.Mes)), ("valor", Numeros.Reais(maior.Total))));
        var partes = new (string Nome, decimal Valor)[] { (t.ParteFixos, r.Fixos), (t.ParteDespesas, r.Despesas), (t.ParteRacao, r.Racao), (t.ParteIdas, r.Deslocamento) }
            .Where(p => p.Valor > 0).OrderByDescending(p => p.Valor).ToList();
        if (partes.Count > 1)
            frases.Add(Frases.Preencher(t.MaiorParte, ("parte", partes[0].Nome), ("pct", Porcento(partes[0].Valor / r.Total, t))));
        if (r.PorTipo.Count > 1 && r.PorTipo.MaxBy(x => x.Valor) is { } tipo)
            frases.Add(Frases.Preencher(t.MaiorTipo, ("tipo", tipo.Tipo), ("valor", Numeros.Reais(tipo.Valor))));
        if (r.Meses.Count > 1)
            frases.Add(Frases.Preencher(t.Media, ("valor", Numeros.Reais(r.Total / r.Meses.Count))));
        return frases;
    }

    /// <summary>"23%" (inteiro); acima de zero e abaixo de 1%, "menos de 1%".</summary>
    public static string Porcento(decimal fracao, FrasesRelatorioGastos t) =>
        fracao is > 0 and < 0.005m ? t.MenosDeUm : Math.Round(fracao * 100, 0, MidpointRounding.AwayFromZero).ToString("0", Numeros.PtBr) + "%";

    /// <summary>
    /// Até quantos dias de diferença dois gastos de mesmo valor parecem o mesmo gasto lançado em duas telas (o conserto na
    /// manutenção e nas despesas, a compra nas despesas e no cadastro da estrutura).
    /// </summary>
    public const int DiasParaParecer = 10;

    /// <summary>
    /// O gasto já lançado que parece o mesmo deste (mesmo valor, até <see cref="DiasParaParecer"/> dias de diferença), o
    /// de dia mais perto; nulo se nenhum. Só avisa: quem lança diz se é o mesmo ou outro.
    /// </summary>
    public static T? Parecido<T>(decimal valor, DateOnly data, IEnumerable<T> gastos, Func<T, Despesa> despesa) where T : class =>
        gastos.Select(g => (Gasto: g, Dias: Math.Abs(despesa(g).Data.DayNumber - data.DayNumber)))
            .Where(g => despesa(g.Gasto).Valor == valor && g.Dias <= DiasParaParecer)
            .OrderBy(g => g.Dias).Select(g => g.Gasto).FirstOrDefault();

    /// <inheritdoc cref="Parecido{T}(decimal, DateOnly, IEnumerable{T}, Func{T, Despesa})"/>
    public static Despesa? Parecida(decimal valor, DateOnly data, IEnumerable<Despesa> despesas) => Parecido(valor, data, despesas, d => d);

    /// <summary>Os anos com algum lançamento, do mais novo para o mais antigo (sempre com o ano de hoje).</summary>
    public static IReadOnlyList<int> Anos(IReadOnlyList<CustoFixo> custos, IReadOnlyList<Despesa> despesas, IReadOnlyList<CompraRacao> compras, DateOnly hoje) =>
        [.. custos.Select(c => c.Mes.Year).Concat(despesas.Select(d => d.Data.Year)).Concat(compras.Select(c => c.Data.Year))
            .Append(hoje.Year).Where(a => a <= hoje.Year).Distinct().OrderDescending()];

    /// <summary>A despesa: descrição (opcional), valor e dia. Erros por campo ("Descricao", "Valor", "Data").</summary>
    public static Dictionary<string, string> ValidarDespesa(string? descricao, decimal? valor, DateOnly? data, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (descricao is { Length: > 0 } d && d.Trim().Length > ServicoCustos.TamanhoMaximoDescricao)
            erros["Descricao"] = $"Use até {ServicoCustos.TamanhoMaximoDescricao} letras.";
        if (valor is null or <= 0) erros["Valor"] = "Informe quanto gastou, em reais, ex.: 350.";
        else if (valor > 10_000_000) erros["Valor"] = "Confira o valor.";
        if (data is null) erros["Data"] = "Informe o dia.";
        else if (data > hoje) erros["Data"] = "A data não pode ser depois de hoje.";
        return erros;
    }

    /// <summary>O maior número de diárias num pagamento (um ano de trabalho).</summary>
    public const decimal MaximoDeDiarias = 366;

    /// <summary>
    /// Pagamento por diária (quem trabalha por dia, sem contrato): os dias (meia diária vale, 2,5) vezes o valor de cada
    /// diária dão o valor da despesa, e o resumo ("3 diárias de R$ 80,00") entra na descrição, depois do que o produtor
    /// escreveu. Sem dias nem valor, não é por diária (nulo, sem erro); com só um dos dois, pede o outro.
    /// </summary>
    public static (PagamentoPorDiaria? Pagamento, Dictionary<string, string> Erros) Diarias(string? dias, string? valorDiaria, string? descricao,
        FrasesCustos t)
    {
        var erros = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(dias) && string.IsNullOrWhiteSpace(valorDiaria)) return (null, erros);
        var d = Numeros.Ler(dias);
        var v = Numeros.Ler(valorDiaria);
        // Dias inteiros ou meia diária
        if (d is not { } nd || nd <= 0 || nd > MaximoDeDiarias || nd * 2 != decimal.Truncate(nd * 2)) erros["Dias"] = t.DiariaErroDias;
        if (v is not { } nv || nv <= 0 || nv > 100_000) erros["ValorDiaria"] = t.DiariaErroValor;
        if (erros.Count > 0) return (null, erros);

        var total = Math.Round(d!.Value * v!.Value, 2, MidpointRounding.AwayFromZero);
        var resumo = d == 1
            ? Frases.Preencher(t.DiariaUma, ("valor", Numeros.Reais(v.Value)))
            : Frases.Preencher(t.DiariaVarias, ("dias", Numeros.UmaCasa(d.Value)), ("valor", Numeros.Reais(v.Value)));
        var texto = descricao?.Trim() is { Length: > 0 } escrita ? $"{escrita} · {resumo}" : resumo;
        if (texto.Length > ServicoCustos.TamanhoMaximoDescricao)
        {
            erros["Descricao"] = Frases.Preencher(t.DiariaErroDescricao, ("n", ServicoCustos.TamanhoMaximoDescricao - resumo.Length - 3));
            return (null, erros);
        }
        return (new PagamentoPorDiaria(total, texto), erros);
    }
}
