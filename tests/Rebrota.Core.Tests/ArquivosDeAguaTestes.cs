using System.Text;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class ArquivosDeAguaTestes
{
    private static MemoryStream Arquivo(string texto) => new(Encoding.UTF8.GetBytes(texto));

    [Fact]
    public void Identificar_PeloCabecalho()
    {
        Assert.Equal(ArquivoDeAgua.Represas, ArquivosDeAgua.Identificar("nome,area_cheia_m2,wkt"));
        Assert.Equal(ArquivoDeAgua.SerieAgua,
            ArquivosDeAgua.Identificar("data,item,nuvem_cena_pct,represa,pixels_represa,pixels_validos_pct,pixels_agua,area_agua_m2"));
        Assert.Equal(ArquivoDeAgua.Nenhum, ArquivosDeAgua.Identificar("data,mm,fonte"));
    }

    [Fact]
    public void LerRepresas_ComODesenhoEntreAspas()
    {
        var represas = ArquivosDeAgua.LerRepresas(Arquivo(
            "nome,area_cheia_m2,wkt\nrepresa_1,3100,\"POLYGON ((-39.73 -11.69, -39.72 -11.69, -39.72 -11.70, -39.73 -11.69))\"\n"));

        var r = Assert.Single(represas);
        Assert.Equal("represa_1", r.Nome);
        Assert.Equal(3100, r.AreaCheiaM2);
        Assert.StartsWith("POLYGON ((-39.73 -11.69,", r.Wkt);
        Assert.Equal("Represa 1", ArquivosDeAgua.NomeNaTela(r.Nome));
    }

    [Fact]
    public void LerRepresas_RecusaDesenhoQueNaoEPoligono() =>
        Assert.Throws<ArquivoInvalidoException>(() => ArquivosDeAgua.LerRepresas(Arquivo("nome,area_cheia_m2,wkt\nr,10,\"POINT (1 2)\"\n")));

    [Fact]
    public void Planejar_LigaPelaNomeOriginalEMarcaValidaCom80PorCento()
    {
        var linhas = ArquivosDeAgua.LerSerie(Arquivo("""
            data,item,nuvem_cena_pct,represa,pixels_represa,pixels_validos_pct,pixels_agua,area_agua_m2
            2026-10-24,S2B_24LVN_20261024_0_L2A,3.2,represa_1,69,100.0,12,1200
            2026-11-03,S2A_24LVN_20261103_0_L2A,40,represa_1,69,52.2,0,0
            2026-11-03,S2A_24LVN_20261103_0_L2A,40,acude_do_meio,30,90,5,500
            """));
        var id = Guid.NewGuid();

        var plano = ArquivosDeAgua.Planejar(linhas, [(id, "represa_1")]);

        Assert.Equal(2, plano.Leituras.Count);
        Assert.True(plano.Leituras[0].Valida);
        Assert.False(plano.Leituras[1].Valida);
        Assert.Equal(1200, plano.Leituras[0].AreaAguaM2);
        Assert.Equal(1, plano.RepresasIgnoradas["acude_do_meio"]);
        Assert.Equal(2, plano.Imagens.Count);
    }

    [Fact]
    public void LerSerie_RecusaMaisAguaQueARepresa() =>
        Assert.Throws<ArquivoInvalidoException>(() => ArquivosDeAgua.LerSerie(Arquivo(
            "data,item,represa,pixels_represa,pixels_validos_pct,pixels_agua,area_agua_m2\n2026-10-24,X,r,10,100,11,1100\n")));

    [Theory]
    [InlineData("Açude do Meio", true)]
    [InlineData("REPRESA velha", true)]
    [InlineData("Barreiro", true)]
    [InlineData("Piquete 3", false)]
    [InlineData("Manga de baixo", false)]
    public void EhRepresa_PeloNomeDoPoligonoNoKml(string nome, bool esperado) => Assert.Equal(esperado, KmlImportService.EhRepresa(nome));
}
