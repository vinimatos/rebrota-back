using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Um alimento na dieta: o que a conta precisa dele (composição, papel, preço por kg como chega).</summary>
/// <param name="Id">O alimento da fazenda (zero fora do banco: testes, simulação).</param>
public sealed record AlimentoNaDieta(string Nome, ClasseIngrediente Classe, bool Caroco, bool NaoUsual, ComposicaoIngrediente Composicao, decimal? PrecoKg,
    long Id = 0)
{
    public static AlimentoNaDieta De(IngredienteComPreco alimento) => new(alimento.Ingrediente.Nome, alimento.Ingrediente.Classe,
        alimento.Ingrediente.Caroco, alimento.Ingrediente.NaoUsual, alimento.Ingrediente.Composicao, alimento.Preco?.PrecoKg, alimento.Ingrediente.Id);
}

/// <summary>Um alimento e a parte dele na matéria seca da dieta (%).</summary>
public sealed record ItemDieta(AlimentoNaDieta Alimento, decimal PctMs);

/// <summary>
/// Quanto vai de um alimento, por cabeça por dia: kg de matéria seca, kg como chega (matéria natural, o que vai no
/// cocho), o mesmo para o lote e o custo (nulo sem preço).
/// </summary>
public sealed record ItemCalculado(ItemDieta Item, decimal KgMs, decimal KgMn, decimal KgMnLote, decimal? CustoDia);

/// <summary>As regras que a dieta confere. Cada uma vira um problema que impede ou só avisa.</summary>
public enum RegraDieta
{
    Soma, UreiaAcima, UreiaPorTrato, PalmaSemFibra, GorduraAcima,
    ProteinaBaixa, ProteinaAlta, EnergiaBaixa, EnergiaAlta, FibraBaixa, GorduraAlta, VolumosoBaixo, VolumosoAlto,
    PalmaAcima, FibrosoPoucoComPalma, CarocoAcima, NaoUsualAcima, UreiaParcelaProteina,
}

/// <summary>Um problema da dieta: <see cref="Impede"/> = não pode usar assim; senão é aviso. Texto da área técnica.</summary>
public sealed record ProblemaDieta(RegraDieta Regra, bool Impede, string Texto);

/// <summary>
/// Completa: dieta de terminação (todas as regras). Segurança: dieta que não é de terminação (semiconfinamento,
/// manutenção), em que só valem as regras que protegem o animal: soma, ureia e palma com fibra.
/// </summary>
public enum ModoConferencia { Completa, Seguranca }

/// <summary>
/// A dieta conferida para um peso vivo: a composição (% da matéria seca), quanto vai de cada alimento, o custo e os
/// problemas. <see cref="CustoCabecaDia"/> é nulo quando falta o preço de algum alimento.
/// </summary>
public sealed record ConferenciaDieta(
    decimal SomaPct,
    decimal PbPct,
    decimal NdtPct,
    decimal FdnPct,
    decimal EePct,
    decimal UreiaPct,
    decimal UreiaParcelaPbPct,
    decimal PalmaPct,
    decimal FibrosoPct,
    decimal VolumosoPct,
    decimal ConcentradoPct,
    decimal CarocoPct,
    decimal NaoUsualPct,
    decimal PesoVivoKg,
    int Cabecas,
    decimal CmsKg,
    decimal UreiaGKgPvTrato,
    IReadOnlyList<ItemCalculado> Itens,
    decimal KgMnCabeca,
    decimal KgMnLote,
    decimal? CustoCabecaDia,
    decimal? CustoLoteDia,
    decimal? CustoKgMs,
    IReadOnlyList<ProblemaDieta> Problemas)
{
    public bool PodeUsar => !Problemas.Any(p => p.Impede);
    public IEnumerable<ProblemaDieta> Impedimentos => Problemas.Where(p => p.Impede);
    public IEnumerable<ProblemaDieta> Avisos => Problemas.Where(p => !p.Impede);
    public IEnumerable<string> SemPreco => Itens.Where(i => i.Item.Alimento.PrecoKg is null).Select(i => i.Item.Alimento.Nome);
}

/// <summary>
/// A conta da dieta, sem banco e sem tela. Tudo em matéria seca (MS); a matéria natural (MN, como chega) só para dizer
/// quanto vai no cocho: kg MN = kg MS ÷ (MS% ÷ 100). Consumo de MS = peso vivo × <c>cms_pct_pv</c>. Os limites são os
/// parâmetros do confinamento (padrões do documento "Gado Confinado no Semiárido Nordestino").
/// </summary>
public static class ServicoDieta
{
    /// <summary>A soma das partes pode sobrar ou faltar até isso (arredondamento de quem digita).</summary>
    public const decimal ToleranciaSoma = 0.1m;
    public const decimal PesoMinimo = 100m;
    public const decimal PesoMaximo = 1000m;
    public const int CabecasMaximo = 100_000;

    /// <summary>Confere a dieta para um animal de <paramref name="pesoVivoKg"/> e um lote de <paramref name="cabecas"/>.</summary>
    public static ConferenciaDieta Conferir(IReadOnlyList<ItemDieta> itens, decimal pesoVivoKg, int cabecas, ParametrosConfinamento p,
        ModoConferencia modo = ModoConferencia.Completa)
    {
        decimal Soma(Func<ItemDieta, bool> filtro) => itens.Where(filtro).Sum(i => i.PctMs);
        decimal Nutriente(Func<ComposicaoIngrediente, decimal> valor) => itens.Sum(i => i.PctMs * valor(i.Alimento.Composicao)) / 100m;

        var soma = Soma(_ => true);
        var pb = Nutriente(c => c.PbPct);
        var ndt = Nutriente(c => c.NdtPct);
        var fdn = Nutriente(c => c.FdnPct);
        var ee = Nutriente(c => c.EePct);
        var ureia = Soma(i => i.Alimento.Classe == ClasseIngrediente.Ureia);
        var pbDaUreia = itens.Where(i => i.Alimento.Classe == ClasseIngrediente.Ureia).Sum(i => i.PctMs * i.Alimento.Composicao.PbPct) / 100m;
        var parcelaUreia = pb > 0 ? pbDaUreia / pb * 100m : 0m;
        var palma = Soma(i => i.Alimento.Classe == ClasseIngrediente.Palma);
        var fibroso = Soma(i => i.Alimento.Classe == ClasseIngrediente.Volumoso);
        var volumoso = palma + fibroso;
        var concentrado = soma - volumoso;
        var caroco = Soma(i => i.Alimento.Caroco);
        var naoUsual = Soma(i => i.Alimento.NaoUsual);

        var cms = pesoVivoKg * p.CmsPctPv / 100m;
        var ureiaPorTrato = pesoVivoKg > 0 && p.TratosPorDia > 0 ? cms * ureia / 100m * 1000m / p.TratosPorDia / pesoVivoKg : 0m;

        var calculados = itens.Select(i =>
        {
            var kgMs = cms * i.PctMs / 100m;
            var kgMn = kgMs / (i.Alimento.Composicao.MsPct / 100m);
            return new ItemCalculado(i, kgMs, kgMn, kgMn * cabecas, i.Alimento.PrecoKg is { } preco ? kgMn * preco : null);
        }).ToList();
        var kgMnCabeca = calculados.Sum(i => i.KgMn);
        decimal? custo = calculados.Count > 0 && calculados.All(i => i.CustoDia is not null) ? calculados.Sum(i => i.CustoDia!.Value) : null;

        var problemas = new List<ProblemaDieta>();
        void Impede(RegraDieta regra, string texto) => problemas.Add(new(regra, true, texto));
        void Avisa(RegraDieta regra, string texto) => problemas.Add(new(regra, false, texto));

        // O que protege o animal vale para qualquer dieta
        if (Math.Abs(soma - 100m) > ToleranciaSoma)
            Impede(RegraDieta.Soma, $"As partes somam {Pct(soma)} da matéria seca: precisam fechar 100%.");
        if (ureia > p.UreiaMaxPct)
            Impede(RegraDieta.UreiaAcima, $"Ureia em {Pct(ureia)} da MS: o limite é {Pct(p.UreiaMaxPct)} da MS da dieta (risco de intoxicação).");
        if (ureia > 0 && ureiaPorTrato >= p.UreiaGKgPvTratoMax)
            Impede(RegraDieta.UreiaPorTrato, $"Ureia por trato: {Numero(ureiaPorTrato, 2)} g por kg de peso vivo; a partir de " +
                $"{Numero(p.UreiaGKgPvTratoMax, 2)} g/kg o animal intoxica. Baixe a ureia ou divida em mais tratos.");
        if (palma > 0 && fibroso <= 0)
            Impede(RegraDieta.PalmaSemFibra, "Palma sem volumoso com fibra (silagem, feno ou capim): a palma sempre vai junto com fibra.");
        if (modo == ModoConferencia.Completa)
        {
            if (ee > p.EeMaxPct)
                Impede(RegraDieta.GorduraAcima, $"Gordura (EE) em {Pct(ee)} da MS: o máximo é {Pct(p.EeMaxPct)}.");
            else if (ee > p.EeAvisoPct)
                Avisa(RegraDieta.GorduraAlta, $"Gordura (EE) em {Pct(ee)} da MS, perto do máximo de {Pct(p.EeMaxPct)}.");
            if (pb < p.PbMinPct)
                Avisa(RegraDieta.ProteinaBaixa, $"Proteína bruta em {Pct(pb)} da MS: abaixo da faixa da terminação ({Faixa(p.PbMinPct, p.PbMaxPct)}).");
            else if (pb > p.PbMaxPct)
                Avisa(RegraDieta.ProteinaAlta, $"Proteína bruta em {Pct(pb)} da MS: acima da faixa da terminação ({Faixa(p.PbMinPct, p.PbMaxPct)}).");
            if (ndt < p.NdtMinPct)
                Avisa(RegraDieta.EnergiaBaixa, $"Energia (NDT) em {Pct(ndt)} da MS: abaixo da faixa da terminação ({Faixa(p.NdtMinPct, p.NdtMaxPct)}).");
            else if (ndt > p.NdtMaxPct)
                Avisa(RegraDieta.EnergiaAlta, $"Energia (NDT) em {Pct(ndt)} da MS: acima da faixa da terminação ({Faixa(p.NdtMinPct, p.NdtMaxPct)}).");
            if (fdn < p.FdnMinPct)
                Avisa(RegraDieta.FibraBaixa, $"Fibra (FDN) em {Pct(fdn)} da MS: o mínimo é {Pct(p.FdnMinPct)}, com volumoso picado.");
            if (volumoso < p.VolumosoMinPct)
                Avisa(RegraDieta.VolumosoBaixo, $"Volumoso em {Pct(volumoso)} da MS: abaixo da faixa ({Faixa(p.VolumosoMinPct, p.VolumosoMaxPct)}).");
            else if (volumoso > p.VolumosoMaxPct)
                Avisa(RegraDieta.VolumosoAlto, $"Volumoso em {Pct(volumoso)} da MS: acima da faixa ({Faixa(p.VolumosoMinPct, p.VolumosoMaxPct)}).");
            if (palma > p.PalmaMaxPct)
                Avisa(RegraDieta.PalmaAcima, $"Palma em {Pct(palma)} da MS: acima de {Pct(p.PalmaMaxPct)} o ganho de peso cai.");
            if (palma > 0 && fibroso > 0 && fibroso < p.FibrosoMinPctComPalma)
                Avisa(RegraDieta.FibrosoPoucoComPalma,
                    $"Volumoso com fibra em {Pct(fibroso)} da MS junto com a palma: o mínimo sugerido é {Pct(p.FibrosoMinPctComPalma)}.");
            if (caroco > p.CarocoMaxPct)
                Avisa(RegraDieta.CarocoAcima, $"Caroço de algodão em {Pct(caroco)} da MS: o máximo é {Pct(p.CarocoMaxPct)} (pela gordura).");
            if (naoUsual > p.NaoUsualMaxPct)
                Avisa(RegraDieta.NaoUsualAcima, $"Alimentos não usuais em {Pct(naoUsual)} da MS: o máximo é {Pct(p.NaoUsualMaxPct)}.");
            if (ureia > 0 && parcelaUreia > p.UreiaMaxParcelaPbPct)
                Avisa(RegraDieta.UreiaParcelaProteina,
                    $"{Pct(parcelaUreia)} da proteína vem da ureia: o máximo sugerido é {Pct(p.UreiaMaxParcelaPbPct)}.");
        }

        return new ConferenciaDieta(soma, pb, ndt, fdn, ee, ureia, parcelaUreia, palma, fibroso, volumoso, concentrado, caroco, naoUsual,
            pesoVivoKg, cabecas, cms, ureiaPorTrato, calculados, kgMnCabeca, kgMnCabeca * cabecas, custo, custo * cabecas,
            custo is { } c && cms > 0 ? c / cms : null, problemas);
    }

    /// <summary>
    /// Os erros do que foi digitado antes da conta (campo → mensagem): peso, cabeças e as partes (cada uma acima de zero
    /// e no máximo 100; pelo menos um alimento).
    /// </summary>
    public static IReadOnlyDictionary<string, string> ValidarEntrada(decimal? pesoVivoKg, int? cabecas,
        IReadOnlyList<(string Campo, decimal? PctMs)> partes)
    {
        var erros = new Dictionary<string, string>();
        if (pesoVivoKg is not { } peso || peso < PesoMinimo || peso > PesoMaximo)
            erros.TryAdd("Peso", $"Informe o peso vivo, de {Numeros.Inteiro((int)PesoMinimo)} a {Numeros.Inteiro((int)PesoMaximo)} kg.");
        if (cabecas is not { } n || n < 1 || n > CabecasMaximo)
            erros.TryAdd("Cabecas", $"Informe quantas cabeças, de 1 a {Numeros.Inteiro(CabecasMaximo)}.");
        foreach (var (campo, pct) in partes)
            if (pct is { } v && (v <= 0 || v > 100)) erros.TryAdd(campo, "Use uma parte acima de 0 e até 100% da matéria seca.");
        if (!partes.Any(x => x.PctMs is > 0))
            erros.TryAdd("", "Informe a parte de pelo menos um alimento.");
        return erros;
    }

    /// <summary>
    /// Os erros do cadastro do alimento (campo → mensagem). A composição segue a tabela: matéria seca acima de 0 e até
    /// 100%; proteína até 100% (a ureia, até 300%, e acima de 0); energia, fibra e gordura de 0 a 100%.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ValidarIngrediente(string? nome, ClasseIngrediente? classe, decimal? ms, decimal? pb,
        decimal? ndt, decimal? fdn, decimal? ee, string? laudo)
    {
        var erros = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length is < 2 or > 60) erros.TryAdd("Nome", "Informe o nome, de 2 a 60 letras.");
        if (classe is null) erros.TryAdd("Classe", "Escolha o tipo de alimento.");
        if (ms is not { } m || m <= 0 || m > 100) erros.TryAdd("Ms", "Matéria seca: acima de 0 e até 100%.");
        var pbMaximo = classe == ClasseIngrediente.Ureia ? 300m : 100m;
        if (pb is not { } b || b < 0 || b > pbMaximo || (classe == ClasseIngrediente.Ureia && b == 0))
            erros.TryAdd("Pb", classe == ClasseIngrediente.Ureia ? "Proteína equivalente da ureia: acima de 0 e até 300%." : "Proteína bruta: de 0 a 100%.");
        if (ndt is not { } n || n < 0 || n > 100) erros.TryAdd("Ndt", "Energia (NDT): de 0 a 100%.");
        if (fdn is not { } f || f < 0 || f > 100) erros.TryAdd("Fdn", "Fibra (FDN): de 0 a 100%.");
        if (ee is not { } g || g < 0 || g > 100) erros.TryAdd("Ee", "Gordura (EE): de 0 a 100%.");
        if (laudo is { Length: > 200 }) erros.TryAdd("Laudo", "Use até 200 letras.");
        return erros;
    }

    /// <summary>O preço em uso: o mais recente entre o informado e o da última compra do produto ligado (no mesmo dia, o informado).</summary>
    public static PrecoEmUso? PrecoEmUso(PrecoIngrediente? informado, CompraRacao? compra)
    {
        var doInformado = informado is null ? null : new PrecoEmUso(informado.PrecoKg, informado.Data, OrigemPreco.Informado);
        var daCompra = compra is null || compra.Kg <= 0 ? null : new PrecoEmUso(compra.Valor / compra.Kg, compra.Data, OrigemPreco.Compra);
        if (doInformado is null) return daCompra;
        if (daCompra is null) return doInformado;
        return daCompra.Data > doInformado.Data ? daCompra : doInformado;
    }

    /// <summary>A última compra (a mais recente; no mesmo dia, a lançada por último) de cada produto do estoque.</summary>
    public static IReadOnlyDictionary<(TipoSuplemento, string), CompraRacao> UltimasCompras(IEnumerable<CompraRacao> compras) =>
        compras.GroupBy(c => c.Produto.Chave).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.Data).ThenByDescending(c => c.Id).First());

    /// <summary>"24 kg", "1,2 kg", "270 g": o quanto do alimento em palavras do cocho.</summary>
    public static string Quantidade(decimal kg, FrasesConfinamento t)
    {
        if (kg >= 10) return Frases.Preencher(t.Quilos, ("n", Numeros.Inteiro((int)Math.Round(kg, MidpointRounding.AwayFromZero))));
        if (kg >= 1) return Frases.Preencher(t.Quilos, ("n", Numeros.UmaCasa(Math.Round(kg, 1, MidpointRounding.AwayFromZero))));
        var gramas = (int)(Math.Round(kg * 100m, MidpointRounding.AwayFromZero) * 10m);
        return gramas >= 1000 ? Frases.Preencher(t.Quilos, ("n", "1")) : Frases.Preencher(t.Gramas, ("n", Numeros.Inteiro(Math.Max(gramas, 10))));
    }

    /// <summary>"24 kg de palma forrageira, 7 kg de silagem de sorgo e 270 g de ureia pecuária".</summary>
    public static string Lista(IEnumerable<(string Nome, decimal Kg)> itens, FrasesConfinamento t)
    {
        var partes = itens.Select(i => Frases.Preencher(t.ItemLista, ("quantidade", Quantidade(i.Kg, t)), ("alimento", Minuscula(i.Nome)))).ToList();
        return partes.Count switch
        {
            0 => "",
            1 => partes[0],
            _ => string.Join(", ", partes.Take(partes.Count - 1)) + " e " + partes[^1],
        };
    }

    /// <summary>O que vai no cocho em palavras do produtor: por cabeça, no lote e o custo (quando todos têm preço).</summary>
    public static (string PorCabeca, string? NoLote, string? Custo) NoCocho(ConferenciaDieta dieta, FrasesConfinamento t)
    {
        var porCabeca = Frases.Preencher(t.DietaPorCabeca, ("lista", Lista(dieta.Itens.Select(i => (i.Item.Alimento.Nome, i.KgMn)), t)));
        var noLote = dieta.Cabecas > 1
            ? Frases.Preencher(t.DietaLote, ("cabecas", ServicoCurral.Cabecas(dieta.Cabecas, t)),
                ("lista", Lista(dieta.Itens.Select(i => (i.Item.Alimento.Nome, i.KgMnLote)), t)))
            : null;
        string? custo = null;
        if (dieta.CustoCabecaDia is { } porDia)
            custo = dieta.Cabecas > 1
                ? Frases.Preencher(t.DietaCustoLote, ("valor", Numeros.Reais(porDia)), ("lote", Numeros.Reais(dieta.CustoLoteDia!.Value)))
                : Frases.Preencher(t.DietaCusto, ("valor", Numeros.Reais(porDia)));
        else if (dieta.Itens.Count > 0)
            custo = Frases.Preencher(t.DietaSemPreco, ("alimentos", ListaDeNomes(dieta.SemPreco.Select(Minuscula).ToList())));
        return (porCabeca, noLote, custo);
    }

    /// <summary>"Palma forrageira" → "palma forrageira" (sigla no começo fica como está).</summary>
    public static string Minuscula(string nome) =>
        nome.Length >= 2 && char.IsUpper(nome[0]) && !char.IsUpper(nome[1]) ? char.ToLowerInvariant(nome[0]) + nome[1..] : nome;

    /// <summary>"12,5%": a parte com até uma casa.</summary>
    public static string Pct(decimal valor) => $"{Numero(valor, 1)}%";

    private static string Numero(decimal valor, int casas) =>
        Math.Round(valor, casas, MidpointRounding.AwayFromZero).ToString(casas == 1 ? "#,##0.#" : "#,##0.##", Numeros.PtBr);

    private static string Faixa(decimal minimo, decimal maximo) => $"{Numero(minimo, 1)} a {Pct(maximo)}";

    private static string ListaDeNomes(List<string> nomes) =>
        nomes.Count <= 1 ? string.Concat(nomes) : string.Join(", ", nomes.Take(nomes.Count - 1)) + " e " + nomes[^1];
}
