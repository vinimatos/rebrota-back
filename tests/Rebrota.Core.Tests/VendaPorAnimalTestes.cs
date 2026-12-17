using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>A venda animal por animal: as formas de preço, os descontos, as parcelas e as conferências.</summary>
public sealed class VendaPorAnimalTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 20);

    private static List<AnimalNaVenda> Animais(params decimal?[] pesos) =>
        [.. pesos.Select((p, i) => new AnimalNaVenda(Guid.NewGuid(), (1000 + i).ToString(System.Globalization.CultureInfo.InvariantCulture), p))];

    private static CondicoesDaVenda Condicoes(FormaDoPreco forma = FormaDoPreco.ArrobaCarcaca, decimal preco = 318, decimal rendimento = 52,
        decimal funrural = 0, decimal comissao = 0, decimal frete = 0, int parcelas = 1, DateOnly? primeira = null) =>
        new(forma, preco, rendimento, funrural, comissao, frete, parcelas, primeira);

    [Fact]
    public void ArrobaDeCarcaca_PesoVezesRendimentoDivididoPor15()
    {
        // 540 kg x 52% / 15 = 18,72 arrobas x R$ 318 = R$ 5.952,96
        var conta = ServicoVendaPorAnimal.Conta(Animais(540), Condicoes(), Hoje, 30);
        Assert.Equal(5952.96m, conta.Bruto);
        Assert.Equal(18.72m, conta.Arrobas);
    }

    [Fact]
    public void ArrobaViva_CabecaEQuilo()
    {
        var animais = Animais(300, 360);
        // (300 + 360) / 30 = 22 arrobas x R$ 330
        Assert.Equal(7260m, ServicoVendaPorAnimal.Conta(animais, Condicoes(FormaDoPreco.ArrobaViva, 330), Hoje, 30).Bruto);
        Assert.Equal(22m, ServicoVendaPorAnimal.Conta(animais, Condicoes(FormaDoPreco.ArrobaViva, 330), Hoje, 30).Arrobas);
        var porCabeca = ServicoVendaPorAnimal.Conta(animais, Condicoes(FormaDoPreco.Cabeca, 2500), Hoje, 30);
        Assert.Equal((5000m, (decimal?)null), (porCabeca.Bruto, porCabeca.Arrobas));
        Assert.Equal(7920m, ServicoVendaPorAnimal.Conta(animais, Condicoes(FormaDoPreco.Quilo, 12), Hoje, 30).Bruto);
        Assert.Null(ServicoVendaPorAnimal.PrecoArroba(Condicoes(FormaDoPreco.Cabeca, 2500)));
        Assert.Equal(330m, ServicoVendaPorAnimal.PrecoArroba(Condicoes(FormaDoPreco.ArrobaViva, 330)));
    }

    [Fact]
    public void Descontos_SobreOBruto_EFreteEmReais()
    {
        // 12 animais de 540 kg: 224,64 arrobas x R$ 318 = R$ 71.435,52
        var animais = Animais([.. Enumerable.Repeat<decimal?>(540, 12)]);
        var conta = ServicoVendaPorAnimal.Conta(animais, Condicoes(funrural: 1.5m, comissao: 2, frete: 1200), Hoje, 30);
        Assert.Equal(71435.52m, conta.Bruto);
        Assert.Equal(1071.53m, conta.Funrural);
        Assert.Equal(1428.71m, conta.Comissao);
        Assert.Equal(67735.28m, conta.Liquido);
        Assert.Equal(5644.61m, conta.PorCabeca);
        Assert.Equal(540m, conta.PesoMedioKg);
    }

    [Fact]
    public void Parcelas_IguaisComOCentavoNaUltima_ACada30Dias()
    {
        var animais = Animais([.. Enumerable.Repeat<decimal?>(540, 12)]);
        var conta = ServicoVendaPorAnimal.Conta(animais, Condicoes(funrural: 1.5m, comissao: 2, frete: 1200, parcelas: 3, primeira: new(2027, 1, 15)),
            Hoje, 30);
        Assert.Equal([22578.43m, 22578.43m, 22578.42m], conta.Parcelas.Select(p => p.Valor));
        Assert.Equal([new DateOnly(2027, 1, 15), new(2027, 2, 14), new(2027, 3, 16)], conta.Parcelas.Select(p => p.Data));
        Assert.Equal(conta.Liquido, conta.Parcelas.Sum(p => p.Valor));
        // À vista: uma parcela, no dia da venda
        var aVista = Assert.Single(ServicoVendaPorAnimal.Conta(animais, Condicoes(), Hoje, 30).Parcelas);
        Assert.Equal(Hoje, aVista.Data);
    }

    [Fact]
    public void Validar_OQueFaltaOuPassa()
    {
        static Dictionary<string, string> V(IReadOnlyList<AnimalNaVenda> a, FormaDoPreco? forma = FormaDoPreco.ArrobaCarcaca, decimal? preco = 318,
            decimal? rendimento = 52, decimal? parcelas = 1, DateOnly? primeira = null, DateOnly? data = null, int noLote = 14) =>
            ServicoVendaPorAnimal.Validar(a, noLote, forma, preco, rendimento, 1.5m, 2, 0, parcelas, primeira, data ?? Hoje, null, Hoje);

        Assert.Empty(V(Animais(540, 520)));
        Assert.Contains("Animais", V([]).Keys);
        Assert.Contains("Animais", V(Animais(540, 520), noLote: 1).Keys);
        Assert.Contains("sem peso", V(Animais(540, null))["Animais"]);
        // Por cabeça, o peso não faz falta
        Assert.Empty(V(Animais(540, null), FormaDoPreco.Cabeca, 2500));
        Assert.Contains("Animais", V(Animais(5)).Keys);
        Assert.Contains("Preco", V(Animais(540), preco: 0).Keys);
        Assert.Contains("Rendimento", V(Animais(540), rendimento: 30).Keys);
        Assert.Empty(V(Animais(540), FormaDoPreco.ArrobaViva, rendimento: null));
        Assert.Contains("Parcelas", V(Animais(540), parcelas: 13).Keys);
        Assert.Contains("PrimeiraParcela", V(Animais(540), parcelas: 3).Keys);
        Assert.Contains("PrimeiraParcela", V(Animais(540), parcelas: 3, primeira: Hoje.AddDays(-1)).Keys);
        Assert.Contains("Data", V(Animais(540), data: Hoje.AddDays(1)).Keys);
        Assert.Contains("Forma", V(Animais(540), forma: null).Keys);
    }
}
