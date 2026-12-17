using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Como o comprador paga: pela arroba de carcaça, pela arroba viva, por cabeça ou pelo quilo vivo.</summary>
public enum FormaDoPreco { ArrobaCarcaca, ArrobaViva, Cabeca, Quilo }

/// <summary>Um animal na venda, pelo brinco, com o peso que vale nesta venda (o da última pesagem ou o corrigido na tela).</summary>
public sealed record AnimalNaVenda(Guid Id, string Brinco, decimal? PesoKg);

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
/// A venda animal por animal (o romaneio): cada brinco com o seu peso, o preço pela forma combinada com o comprador,
/// funrural e comissão sobre o bruto, o frete em reais e as parcelas. Sem banco e sem tela.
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

    /// <summary>
    /// Confere o que veio da tela. Erros por campo ("Animais", "Preco", "Rendimento", "Funrural", "Comissao", "Frete",
    /// "Parcelas", "PrimeiraParcela", "Data", "Comprador"). <paramref name="animaisNoLote"/>: quantos o lote tem hoje.
    /// </summary>
    public static Dictionary<string, string> Validar(IReadOnlyList<AnimalNaVenda> animais, int animaisNoLote, FormaDoPreco? forma, decimal? preco,
        decimal? rendimentoPct, decimal? funruralPct, decimal? comissaoPct, decimal? frete, decimal? parcelas, DateOnly? primeiraParcela, DateOnly? data,
        string? comprador, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (animais.Count == 0) erros["Animais"] = "Marque pelo menos um animal.";
        else if (animais.Count > animaisNoLote) erros["Animais"] = $"O lote tem {Numeros.Inteiro(animaisNoLote)} animais: marque no máximo esse número.";
        else if (forma != FormaDoPreco.Cabeca && animais.FirstOrDefault(a => a.PesoKg is null) is { } semPeso)
            erros["Animais"] = $"O brinco {semPeso.Brinco} está sem peso. Informe o peso ou desmarque o animal.";
        else if (animais.FirstOrDefault(a => a.PesoKg is < PesoMinimoKg or > PesoMaximoKg) is { } foraDoPeso)
            erros["Animais"] = $"O peso do brinco {foraDoPeso.Brinco} precisa ficar entre {PesoMinimoKg:0} e {Numeros.Inteiro((int)PesoMaximoKg)} kg.";
        if (forma is null) erros["Forma"] = "Escolha como o comprador vai pagar.";
        if (preco is null or <= 0) erros["Preco"] = forma switch
        {
            FormaDoPreco.Cabeca => "Informe o preço de cada cabeça em reais.",
            FormaDoPreco.Quilo => "Informe o preço do quilo em reais.",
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
        else if (data > hoje) erros["Data"] = "A venda não pode ser depois de hoje.";
        else if (parcelas > 1 && primeiraParcela < data) erros["PrimeiraParcela"] = "A primeira parcela não pode ser antes do dia da venda.";
        if (comprador?.Trim().Length > 80) erros["Comprador"] = "Use até 80 letras.";
        return erros;
    }

    /// <summary>
    /// A conta: o valor de cada animal (arredondado ao centavo), o bruto, funrural e comissão sobre o bruto, o frete e as
    /// parcelas (iguais; o centavo que sobra fica na última). <paramref name="kgVivoPorArroba"/>: a arroba viva (30 kg).
    /// </summary>
    public static ContaDaVendaPorAnimal Conta(IReadOnlyList<AnimalNaVenda> animais, CondicoesDaVenda c, DateOnly dataDaVenda, decimal kgVivoPorArroba)
    {
        var porAnimal = animais.Select(a => Arredondar(Valor(a.PesoKg ?? 0, c, kgVivoPorArroba))).ToList();
        var peso = animais.Sum(a => a.PesoKg ?? 0);
        decimal? arrobas = c.Forma switch
        {
            FormaDoPreco.ArrobaCarcaca => Math.Round(peso * c.RendimentoPct / 100m / KgCarcacaPorArroba, 2, MidpointRounding.AwayFromZero),
            FormaDoPreco.ArrobaViva => Math.Round(peso / kgVivoPorArroba, 2, MidpointRounding.AwayFromZero),
            _ => null,
        };
        var bruto = porAnimal.Sum();
        var funrural = Arredondar(bruto * c.FunruralPct / 100m);
        var comissao = Arredondar(bruto * c.ComissaoPct / 100m);
        var conta = new ContaDaVendaPorAnimal(animais.Count, peso, arrobas, bruto, funrural, comissao, Arredondar(c.Frete), porAnimal, []);
        return conta with { Parcelas = Parcelas(conta.Liquido, Math.Max(1, c.Parcelas), c.Parcelas > 1 ? c.PrimeiraParcela ?? dataDaVenda : dataDaVenda) };
    }

    /// <summary>O preço por arroba para o histórico das vendas (só quando a venda foi pela arroba).</summary>
    public static decimal? PrecoArroba(CondicoesDaVenda c) => c.Forma is FormaDoPreco.ArrobaCarcaca or FormaDoPreco.ArrobaViva ? c.Preco : null;

    private static decimal Valor(decimal pesoKg, CondicoesDaVenda c, decimal kgVivoPorArroba) => c.Forma switch
    {
        FormaDoPreco.ArrobaCarcaca => pesoKg * c.RendimentoPct / 100m / KgCarcacaPorArroba * c.Preco,
        FormaDoPreco.ArrobaViva => pesoKg / kgVivoPorArroba * c.Preco,
        FormaDoPreco.Quilo => pesoKg * c.Preco,
        _ => c.Preco,
    };

    private static IReadOnlyList<ParcelaDaVenda> Parcelas(decimal liquido, int quantas, DateOnly primeira)
    {
        var cada = Arredondar(liquido / quantas);
        return [.. Enumerable.Range(1, quantas).Select(n =>
            new ParcelaDaVenda(n, primeira.AddDays((n - 1) * IntervaloParcelasDias), n < quantas ? cada : liquido - cada * (quantas - 1)))];
    }

    private static decimal Arredondar(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}
