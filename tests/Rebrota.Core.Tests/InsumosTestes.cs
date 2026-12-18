using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class InsumosTestes
{
    [Fact]
    public void Sugestoes_OsDaFazendaPrimeiro_SemRepetirPorMaiusculaOuAcento()
    {
        var sugestoes = Insumos.Sugestoes(["Torta de mamona", " farelo de SOJA ", null, "", "Torta de mamona"]);

        Assert.Equal("Torta de mamona", sugestoes[0]);
        Assert.Equal("farelo de SOJA", sugestoes[1]);
        Assert.DoesNotContain("Farelo de soja", sugestoes);
        Assert.Contains("DDG", sugestoes);
        Assert.Equal(Insumos.Comuns.Count + 1, sugestoes.Count);
    }

    [Theory]
    [InlineData("Ureia pecuária", true)]
    [InlineData("URÉIA", true)]
    [InlineData("Sal com ureia", true)]
    [InlineData("Sal ureado", true)]
    [InlineData("Mistura UREADA da fazenda", true)]
    [InlineData("Sal mineral", false)]
    [InlineData("Milho", false)]
    [InlineData(null, false)]
    public void EUreia(string? nome, bool ureia) => Assert.Equal(ureia, Insumos.EUreia(nome));

    [Fact]
    public void MesmoItem_NoOutroValeONome_NosTiposValeOTipo()
    {
        Assert.True(Insumos.MesmoItem(new(TipoSuplemento.Outro, "Caroço de algodão"), new(TipoSuplemento.Outro, " caroco de ALGODAO")));
        Assert.False(Insumos.MesmoItem(new(TipoSuplemento.Outro, "Milho"), new(TipoSuplemento.Outro, "Soja")));
        Assert.True(Insumos.MesmoItem(new(TipoSuplemento.SalMineral, "Fosbovi"), new(TipoSuplemento.SalMineral, null)));
        Assert.False(Insumos.MesmoItem(new(TipoSuplemento.SalMineral, null), new(TipoSuplemento.Proteinado, null)));
    }

    private static readonly FrasesGado Textos = Frases.Padrao.Gado;

    [Fact]
    public void Ureia_ComPeso_LimiteDoLote_ArredondadoParaBaixo()
    {
        var cuidado = UreiaNoLote.Cuidado(301m, ParametrosConfinamento.Padrao, Textos);

        // 301 kg × 0,44 g/kg = 132,44 g: o limite é 132 g
        Assert.Equal(0.132m, cuidado.LimiteKgPorAnimal);
        Assert.Contains("132 g", cuidado.Limite);
        Assert.Contains("301 kg", cuidado.Limite);
        Assert.Contains("33% da dose por 5 dias, 67% por mais 5", cuidado.Adaptacao);
    }

    [Fact]
    public void Ureia_SemPeso_NaoConfere_EDaOExemplo()
    {
        var cuidado = UreiaNoLote.Cuidado(null, ParametrosConfinamento.Padrao, Textos);

        Assert.Null(cuidado.LimiteKgPorAnimal);
        Assert.Contains("0,44 g por kg de peso vivo", cuidado.Limite);
        Assert.Contains("132 g para um animal de 300 kg", cuidado.Limite);
    }

    [Fact]
    public void Ureia_SegueOsNumerosDaFazenda()
    {
        var numeros = ParametrosConfinamento.Padrao.Com(("ureia_g_kg_pv_trato_max", 0.3m), ("dias_por_fase_adaptacao", 7m));
        var cuidado = UreiaNoLote.Cuidado(400m, numeros, Textos);

        Assert.Equal(0.12m, cuidado.LimiteKgPorAnimal);
        Assert.Contains("por 7 dias", cuidado.Adaptacao);
    }
}
