using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Como o comprador paga: pela arroba de carcaça, pela arroba viva, por cabeça, pelo quilo vivo ou um valor fechado pelo
/// lote todo (<see cref="Total"/>: "vendi os 22 por R$ 80 mil").
/// </summary>
public enum FormaDoPreco { ArrobaCarcaca, ArrobaViva, Cabeca, Quilo, Total }

/// <summary>
/// Um animal na venda, com o peso que vale nesta venda. Pelo brinco: o animal e o peso dele (o da última pesagem ou o
/// corrigido na tela). Pela quantidade: cada um dos animais que saem, sem id e sem brinco, com o peso médio.
/// </summary>
public sealed record AnimalNaVenda(Guid Id, string Brinco, decimal? PesoKg)
{
    /// <summary>Os <paramref name="quantidade"/> animais da venda pela quantidade, todos com o peso médio.</summary>
    public static IReadOnlyList<AnimalNaVenda> PelaQuantidade(int quantidade, decimal? pesoMedioKg) =>
        [.. Enumerable.Range(0, Math.Max(0, quantidade)).Select(_ => new AnimalNaVenda(Guid.Empty, "", pesoMedioKg))];
}

/// <summary>
/// O combinado da venda: a forma e o preço, o rendimento de carcaça (só na arroba de carcaça), os descontos e as parcelas
/// (uma: à vista, no dia da venda).
/// </summary>
public sealed record CondicoesDaVenda(FormaDoPreco Forma, decimal Preco, decimal RendimentoPct, decimal FunruralPct, decimal ComissaoPct, decimal Frete,
    int Parcelas, DateOnly? PrimeiraParcela);

public sealed record ParcelaDaVenda(int Numero, DateOnly Data, decimal Valor);

/// <summary>A conta da venda animal por animal: o bruto, cada desconto, o que o produtor recebe e as parcelas.</summary>
public sealed record ContaDaVendaPorAnimal(int Animais, decimal PesoKg, decimal? Arrobas, decimal Bruto, decimal Funrural, decimal Comissao, decimal Frete,
    IReadOnlyList<decimal> PorAnimal, IReadOnlyList<ParcelaDaVenda> Parcelas)
{
    public decimal PesoMedioKg => Animais == 0 ? 0 : Math.Round(PesoKg / Animais, 1, MidpointRounding.AwayFromZero);
    public decimal Liquido => Bruto - Funrural - Comissao - Frete;
    public decimal PorCabeca => Animais == 0 ? 0 : Math.Round(Liquido / Animais, 2, MidpointRounding.AwayFromZero);
}

/// <summary>
/// A venda combinada com o comprador, pela quantidade (quantos e o peso médio) ou pelo brinco (cada animal com o seu
/// peso, o romaneio): o preço pela forma combinada, funrural e comissão sobre o bruto, o frete em reais e as parcelas.
/// Também a simulação de uma venda mais à frente, com o peso projetado pelo ganho por dia. Sem banco e sem tela.
/// </summary>
public static class ServicoVendaPorAnimal
{
    /// <summary>Uma arroba de carcaça: 15 kg.</summary>
    public const decimal KgCarcacaPorArroba = 15m;

    /// <summary>Dias entre uma parcela e a outra.</summary>
    public const int IntervaloParcelasDias = 30;

    public const int MaximoParcelas = 12;
    public const decimal RendimentoMinimoPct = 40m;
    public const decimal RendimentoMaximoPct = 65m;
    public const decimal PesoMinimoKg = 20m;
    public const decimal PesoMaximoKg = 1500m;

    /// <summary>Se a forma do preço precisa do peso (a arroba e o quilo); por cabeça e o valor do lote não precisam.</summary>
    public static bool PrecisaDoPeso(FormaDoPreco? forma) => forma is not (FormaDoPreco.Cabeca or FormaDoPreco.Total);

    /// <summary>
    /// Confere o que veio da tela. Erros por campo: pelo brinco, "Animais"; pela quantidade, "Quantidade" e "Peso"; e
    /// "Forma", "Preco", "Rendimento", "Funrural", "Comissao", "Frete", "Parcelas", "PrimeiraParcela", "Data", "Comprador".
    /// <paramref name="animaisNoLote"/>: quantos o lote tem hoje. <paramref name="simulacao"/>: a conta de uma venda que
    /// ainda vai acontecer (o dia pode ser depois de hoje; nada é gravado).
    /// </summary>
    public static Dictionary<string, string> Validar(IReadOnlyList<AnimalNaVenda> animais, int animaisNoLote, FormaDoPreco? forma, decimal? preco,
        decimal? rendimentoPct, decimal? funruralPct, decimal? comissaoPct, decimal? frete, decimal? parcelas, DateOnly? primeiraParcela, DateOnly? data,
        string? comprador, DateOnly hoje, bool peloBrinco = true, bool simulacao = false)
    {
        var erros = new Dictionary<string, string>();
        if (peloBrinco) ConferirBrincos(erros, animais, animaisNoLote, forma);
        else ConferirQuantidade(erros, animais, animaisNoLote, forma);
        if (forma is null) erros["Forma"] = "Escolha como o comprador vai pagar.";
        if (preco is null or <= 0) erros["Preco"] = forma switch
        {
            FormaDoPreco.Cabeca => "Informe o preço de cada cabeça em reais.",
            FormaDoPreco.Quilo => "Informe o preço do quilo em reais.",
            FormaDoPreco.Total => "Informe o valor do lote em reais.",
            _ => "Informe o preço da arroba em reais, ex.: 318.",
        };
        if (forma == FormaDoPreco.ArrobaCarcaca && rendimentoPct is not (>= RendimentoMinimoPct and <= RendimentoMaximoPct))
            erros["Rendimento"] = $"Informe o rendimento de carcaça entre {RendimentoMinimoPct:0}% e {RendimentoMaximoPct:0}%.";
        if (funruralPct is < 0 or > 5) erros["Funrural"] = "O funrural fica entre 0% e 5%.";
        if (comissaoPct is < 0 or > 10) erros["Comissao"] = "A comissão fica entre 0% e 10%.";
        if (frete is < 0 or > 10_000_000) erros["Frete"] = "Informe o frete em reais.";
        if (parcelas is null || parcelas != Math.Floor(parcelas.Value) || parcelas < 1 || parcelas > MaximoParcelas)
            erros["Parcelas"] = $"Informe de 1 a {MaximoParcelas} parcelas.";
        else if (parcelas > 1 && primeiraParcela is null) erros["PrimeiraParcela"] = "Informe o dia da primeira parcela.";
        if (data is null) erros["Data"] = "Informe o dia da venda.";
        else if (data > hoje && !simulacao) erros["Data"] = "A venda não pode ser depois de hoje. Para ver uma venda futura, use a simulação.";
        else if (parcelas > 1 && primeiraParcela < data) erros["PrimeiraParcela"] = "A primeira parcela não pode ser antes do dia da venda.";
        if (comprador?.Trim().Length > 80) erros["Comprador"] = "Use até 80 letras.";
        return erros;
    }

    private static void ConferirBrincos(Dictionary<string, string> erros, IReadOnlyList<AnimalNaVenda> animais, int animaisNoLote, FormaDoPreco? forma)
    {
        if (animais.Count == 0) erros["Animais"] = "Marque pelo menos um animal.";
        else if (animais.Count > animaisNoLote) erros["Animais"] = $"O lote tem {Numeros.Inteiro(animaisNoLote)} animais: marque no máximo esse número.";
        else if (PrecisaDoPeso(forma) && animais.FirstOrDefault(a => a.PesoKg is null) is { } semPeso)
            erros["Animais"] = $"O brinco {semPeso.Brinco} está sem peso. Informe o peso ou desmarque o animal.";
        else if (animais.FirstOrDefault(a => a.PesoKg is < PesoMinimoKg or > PesoMaximoKg) is { } foraDoPeso)
            erros["Animais"] = $"O peso do brinco {foraDoPeso.Brinco} precisa ficar entre {PesoMinimoKg:0} e {Numeros.Inteiro((int)PesoMaximoKg)} kg.";
    }

    private static void ConferirQuantidade(Dictionary<string, string> erros, IReadOnlyList<AnimalNaVenda> animais, int animaisNoLote, FormaDoPreco? forma)
    {
        if (animais.Count == 0) erros["Quantidade"] = "Informe quantos animais saem.";
        else if (animais.Count > animaisNoLote) erros["Quantidade"] = $"O lote tem {Numeros.Inteiro(animaisNoLote)} animais: venda no máximo esse número.";
        var peso = animais.Count > 0 ? animais[0].PesoKg : null;
        if (peso is null && PrecisaDoPeso(forma)) erros["Peso"] = "Informe o peso médio dos animais, em kg.";
        else if (peso is < PesoMinimoKg or > PesoMaximoKg)
            erros["Peso"] = $"O peso médio precisa ficar entre {PesoMinimoKg:0} e {Numeros.Inteiro((int)PesoMaximoKg)} kg.";
    }

    /// <summary>
    /// O peso daqui a <paramref name="dias"/> dias no ganho por dia de agora (uma casa; nunca abaixo do peso mínimo).
    /// Sem ganho conhecido, o peso de hoje.
    /// </summary>
    public static decimal? Projetar(decimal? pesoKg, decimal? ganhoKgDia, int dias) => pesoKg is not { } peso ? null
        : ganhoKgDia is not { } ganho || dias <= 0 ? peso
        : Math.Max(PesoMinimoKg, Math.Round(peso + ganho * dias, 1, MidpointRounding.AwayFromZero));

    /// <summary>
    /// A conta, como o romaneio: o bruto sai do total (as arrobas com duas casas vezes o preço, o peso todo vezes o preço do
    /// quilo, as cabeças vezes o preço, ou o valor do lote), e cada animal leva a parte dele (pelo peso; por igual sem
    /// peso), com o centavo que sobra no último. Funrural e comissão sobre o bruto, o frete e as parcelas (iguais; o centavo
    /// que sobra fica na última). <paramref name="kgVivoPorArroba"/>: a arroba viva (30 kg).
    /// </summary>
    public static ContaDaVendaPorAnimal Conta(IReadOnlyList<AnimalNaVenda> animais, CondicoesDaVenda c, DateOnly dataDaVenda, decimal kgVivoPorArroba)
    {
        var peso = animais.Sum(a => a.PesoKg ?? 0);
        decimal? arrobas = c.Forma switch
        {
            FormaDoPreco.ArrobaCarcaca => Math.Round(peso * c.RendimentoPct / 100m / KgCarcacaPorArroba, 2, MidpointRounding.AwayFromZero),
            FormaDoPreco.ArrobaViva => Math.Round(peso / kgVivoPorArroba, 2, MidpointRounding.AwayFromZero),
            _ => null,
        };
        var bruto = Arredondar(c.Forma switch
        {
            FormaDoPreco.ArrobaCarcaca or FormaDoPreco.ArrobaViva => arrobas!.Value * c.Preco,
            FormaDoPreco.Quilo => peso * c.Preco,
            FormaDoPreco.Cabeca => animais.Count * c.Preco,
            _ => c.Preco,
        });
        var porAnimal = Dividir(bruto, [.. animais.Select(a => PrecisaDoPeso(c.Forma) ? a.PesoKg ?? 0 : 1m)]);
        var funrural = Arredondar(bruto * c.FunruralPct / 100m);
        var comissao = Arredondar(bruto * c.ComissaoPct / 100m);
        var conta = new ContaDaVendaPorAnimal(animais.Count, peso, arrobas, bruto, funrural, comissao, Arredondar(c.Frete), porAnimal, []);
        return conta with { Parcelas = Parcelas(conta.Liquido, Math.Max(1, c.Parcelas), c.Parcelas > 1 ? c.PrimeiraParcela ?? dataDaVenda : dataDaVenda) };
    }

    /// <summary>O preço por arroba para o histórico das vendas (só quando a venda foi pela arroba).</summary>
    public static decimal? PrecoArroba(CondicoesDaVenda c) => c.Forma is FormaDoPreco.ArrobaCarcaca or FormaDoPreco.ArrobaViva ? c.Preco : null;

    /// <summary>O bruto dividido pelos pesos (todos iguais sem peso), ao centavo, com a sobra no último.</summary>
    private static List<decimal> Dividir(decimal total, IReadOnlyList<decimal> pesos)
    {
        if (pesos.Count == 0) return [];
        var soma = pesos.Sum();
        var partes = pesos.Select(p => Arredondar(soma > 0 ? total * p / soma : total / pesos.Count)).ToList();
        partes[^1] = total - partes.Take(partes.Count - 1).Sum();
        return partes;
    }

    private static IReadOnlyList<ParcelaDaVenda> Parcelas(decimal liquido, int quantas, DateOnly primeira)
    {
        var cada = Arredondar(liquido / quantas);
        return [.. Enumerable.Range(1, quantas).Select(n =>
            new ParcelaDaVenda(n, primeira.AddDays((n - 1) * IntervaloParcelasDias), n < quantas ? cada : liquido - cada * (quantas - 1)))];
    }

    private static decimal Arredondar(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}
