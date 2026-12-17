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

    [Fact]
    public void PelaQuantidade_ValorDoLote_DivideIgual()
    {
        var animais = AnimalNaVenda.PelaQuantidade(3, null);
        var conta = ServicoVendaPorAnimal.Conta(animais, Condicoes(FormaDoPreco.Total, 10000), Hoje, 30);
        Assert.Equal(10000m, conta.Bruto);
        Assert.Equal([3333.33m, 3333.33m, 3333.34m], conta.PorAnimal);
        Assert.Equal(0m, conta.PesoMedioKg);
        // Por cabeça e valor do lote não pedem peso; a arroba pede o peso médio
        Assert.Empty(ServicoVendaPorAnimal.Validar(animais, 22, FormaDoPreco.Total, 10000, null, 0, 0, 0, 1, null, Hoje, null, Hoje, peloBrinco: false));
        var erros = ServicoVendaPorAnimal.Validar(animais, 22, FormaDoPreco.ArrobaViva, 330, null, 0, 0, 0, 1, null, Hoje, null, Hoje, peloBrinco: false);
        Assert.Equal(["Peso"], erros.Keys);
        Assert.Contains("Quantidade", ServicoVendaPorAnimal.Validar(AnimalNaVenda.PelaQuantidade(30, 480), 22, FormaDoPreco.ArrobaViva, 330, null, 0, 0, 0,
            1, null, Hoje, null, Hoje, peloBrinco: false).Keys);
    }

    [Fact]
    public void PelaQuantidade_PesoMedio_FechaComALinhaDaArroba()
    {
        // 22 garrotes de 361 kg: 7.942 kg / 30 = 264,73 arrobas x R$ 330 = R$ 87.360,90
        var conta = ServicoVendaPorAnimal.Conta(AnimalNaVenda.PelaQuantidade(22, 361), Condicoes(FormaDoPreco.ArrobaViva, 330), Hoje, 30);
        Assert.Equal(264.73m, conta.Arrobas);
        Assert.Equal(87360.90m, conta.Bruto);
        Assert.Equal(conta.Bruto, conta.PorAnimal.Sum());
    }

    [Fact]
    public void Simulacao_AceitaDiaDepoisDeHoje_EProjetaOPeso()
    {
        var animais = AnimalNaVenda.PelaQuantidade(10, 360);
        var depois = Hoje.AddDays(60);
        Assert.Contains("Data", ServicoVendaPorAnimal.Validar(animais, 22, FormaDoPreco.Cabeca, 3000, null, 0, 0, 0, 1, null, depois, null, Hoje,
            peloBrinco: false).Keys);
        Assert.Empty(ServicoVendaPorAnimal.Validar(animais, 22, FormaDoPreco.Cabeca, 3000, null, 0, 0, 0, 1, null, depois, null, Hoje, peloBrinco: false,
            simulacao: true));
        Assert.Equal(396m, ServicoVendaPorAnimal.Projetar(360, 0.6m, 60));
        Assert.Equal(360m, ServicoVendaPorAnimal.Projetar(360, null, 60));
        Assert.Null(ServicoVendaPorAnimal.Projetar(null, 0.6m, 60));
    }
}
