using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using static Rebrota.Core.Tests.Montagem;

namespace Rebrota.Core.Tests;

public class KmlImportServiceTestes
{
    [Fact]
    public void CampoFormoso_FazendaEUmaLinhaDeDivisao()
    {
        using var arquivo = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Dados", "FazCampoFormoso.kml"));

        var desenho = KmlImportService.Ler(arquivo);

        Assert.Equal("PLINHA-1", desenho.Fazenda.Nome);
        Assert.Equal(35, desenho.Fazenda.Pontos.Count);
        Assert.Empty(desenho.Piquetes);
        var linha = Assert.Single(desenho.Linhas);
        Assert.Equal(6, linha.Pontos.Count);
        Assert.StartsWith("POLYGON((-39.72698271414023 -11.7105653541979,", KmlImportService.WktPoligono(desenho.Fazenda), StringComparison.Ordinal);
    }

    [Fact]
    public void Linha_ProlongadaNasPontas()
    {
        var linha = new FiguraKml("corte", [new Coordenada(0, 0), new Coordenada(1, 0)]);

        var prolongada = KmlImportService.Prolongar(linha);

        Assert.Equal(-KmlImportService.ProlongamentoGraus, prolongada.Pontos[0].Lon, 12);
        Assert.Equal(1 + KmlImportService.ProlongamentoGraus, prolongada.Pontos[^1].Lon, 12);
    }

    [Fact]
    public void MaiorPoligono_EAFazenda_OsOutrosSaoPiquetes()
    {
        const string kml = """
            <kml xmlns="http://www.opengis.net/kml/2.2"><Document>
              <Placemark><name>Piquete 1</name><Polygon><outerBoundaryIs><LinearRing><coordinates>0,0 0.1,0 0.1,0.1 0,0.1 0,0</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>
              <Placemark><name>Fazenda</name><Polygon><outerBoundaryIs><LinearRing><coordinates>0,0 1,0 1,1 0,1 0,0</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>
            </Document></kml>
            """;

        var desenho = KmlImportService.Ler(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(kml)));

        Assert.Equal("Fazenda", desenho.Fazenda.Nome);
        Assert.Equal("Piquete 1", Assert.Single(desenho.Piquetes).Nome);
    }

    [Theory]
    [InlineData("isto não é xml")]
    [InlineData("""<kml xmlns="http://www.opengis.net/kml/2.2"><Placemark><LineString><coordinates>0,0 1,1</coordinates></LineString></Placemark></kml>""")]
    [InlineData("""<kml><Placemark><Polygon><coordinates>0,0 abc,1 1,1 0,0</coordinates></Polygon></Placemark></kml>""")]
    public void KmlSemPoligonoOuInvalido_Recusa(string kml)
    {
        Assert.Throws<KmlInvalidoException>(() => KmlImportService.Ler(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(kml))));
    }
}

public class GraficosDoPastoTestes
{
    [Fact]
    public void EsteAno_MediaMovelECorteDepoisDe45DiasSemFoto()
    {
        var leituras = new[]
        {
            L(2026, 1, 10, 0.50), L(2026, 1, 20, 0.40),
            // 60 dias sem foto: a linha é cortada
            L(2026, 3, 21, 0.60),
            L(2025, 12, 30, 0.10), // ano passado: entra na média de janeiro, mas não vira ponto
        };

        var grafico = GraficosDoPasto.EsteAnoContraNormal(leituras, AnoInteiro(0.4), Hoje);

        Assert.Equal(
            [new PontoLinha(10, 0.3), new PontoLinha(20, 0.3333), new PontoLinha(79, null), new PontoLinha(80, 0.6)],
            grafico.EsteAno);
        Assert.Equal(14, grafico.AnoNormal.Count);
    }

    [Fact]
    public void MesEmCadaAno_UmaBarraPorAnoComOAtualDestacado()
    {
        var grafico = GraficosDoPasto.MesEmCadaAno([L(2026, 11, 2, 0.2), L(2026, 11, 8, 0.3)], AnoInteiro(0.4), Hoje)!;

        Assert.Equal("Novembro", grafico.NomeMes);
        Assert.Equal(8, grafico.Barras.Count);
        Assert.Equal(new BarraAno(2026, 0.25, true, LadoDoNormal.Seco), grafico.Barras[^1]);
        Assert.All(grafico.Barras.SkipLast(1), b => Assert.False(b.Atual));
        Assert.True(grafico.P25 < grafico.P75);
    }

    [Theory]
    [InlineData(0.19, LadoDoNormal.Seco)]
    [InlineData(0.20, LadoDoNormal.Normal)]
    [InlineData(0.25, LadoDoNormal.Normal)]
    [InlineData(0.30, LadoDoNormal.Normal)]
    [InlineData(0.31, LadoDoNormal.Verde)]
    public void Lado_PelaFaixaDoNormal(double valor, LadoDoNormal lado)
    {
        var faixa = new FaixaMes(Indice.Ndvi, 11, 0.20, 0.25, 0.30, 0.10, 0.40, new Dictionary<int, double>());
        Assert.Equal(lado, GraficosDoPasto.Lado(valor, faixa));
    }
}

public class RegrasUsuarioTestes
{
    [Theory]
    [InlineData("(75) 99999-1234", "75999991234")]
    [InlineData("+55 75 99999-1234", "75999991234")]
    [InlineData("7533331234", "7533331234")]
    [InlineData(" Cassio@Fazenda.com.br ", "cassio@fazenda.com.br")]
    [InlineData("9999-1234", null)]
    [InlineData("75 9999x-1234", null)]
    [InlineData("cassio@", null)]
    [InlineData("", null)]
    public void NormalizarLogin(string digitado, string? esperado) => Assert.Equal(esperado, RegrasUsuario.NormalizarLogin(digitado));

    [Fact]
    public void FormatarLogin_Celular() => Assert.Equal("(75) 99999-1234", RegrasUsuario.FormatarLogin("75999991234"));

    [Theory]
    [InlineData(RespostaRetorno.NaoBate, "nao_bate")]
    [InlineData(TipoArea.Caatinga, "caatinga")]
    public void ValoresNoBanco_EmMinusculasComSublinhado(object valor, string esperado)
    {
        var texto = valor switch { RespostaRetorno r => r.Banco(), TipoArea t => t.Banco(), _ => "" };

        Assert.Equal(esperado, texto);
        Assert.Equal(valor, valor is RespostaRetorno ? ValoresBanco.DoBanco<RespostaRetorno>(texto) : ValoresBanco.DoBanco<TipoArea>(texto));
    }

    [Fact]
    public void DataPorExtenso_ComAnoSoQuandoMuda()
    {
        Assert.Equal("8 de novembro", Datas.PorExtenso(new DateOnly(2026, 11, 8), Hoje));
        Assert.Equal("21 de dezembro de 2025", Datas.PorExtenso(new DateOnly(2025, 12, 21), Hoje));
    }
}

public class AnosSemFotoTestes
{
    [Fact]
    public void AnoSemFotoBoaNoMesApareceMarcado()
    {
        var faixa = Montagem.Faixa(Indice.Ndvi, 11, new Dictionary<int, double> { [2019] = 0.2, [2020] = 0.6, [2021] = 0.5, [2023] = 0.19, [2025] = 0.22 });

        Assert.Equal([2022, 2024], LeituraDoPastoService.AnosSemFoto(faixa, 2026));
        Assert.Empty(LeituraDoPastoService.AnosSemFoto(faixa, 2022));
        Assert.Equal("2022 e 2024", LeituraDoPastoService.ListaDeAnos([2022, 2024]));
        Assert.Equal("2019, 2022 e 2024", LeituraDoPastoService.ListaDeAnos([2019, 2022, 2024]));
    }
}
