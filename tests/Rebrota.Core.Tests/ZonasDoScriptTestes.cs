using System.Text;
using System.Xml.Linq;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O KML das áreas para o script: as partes que o produtor dividiu no mapa só existem no banco, então o
/// <c>analisar_fazenda.py</c> precisa receber o desenho delas, cada uma com a zona que a importação acha de volta.
/// </summary>
public class ZonasDoScriptTestes
{
    private static Area Area(string nomeOriginal, TipoArea tipo = TipoArea.Pasto, bool ativa = true, bool liberada = true, string? nome = null) =>
        new() { Id = Guid.NewGuid(), Nome = nome ?? nomeOriginal, NomeOriginal = nomeOriginal, Tipo = tipo, Ativa = ativa, LeituraLiberada = liberada };

    [Fact]
    public void Escolher_PartesDaDivisaoEntramComAZonaDoNomeOriginal()
    {
        var parte1 = Area("Área aberta 1", nome: "Manga de baixo");
        var parte2 = Area("Teste Cino 123");
        var caatinga = Area("Caatinga", TipoArea.Caatinga);
        var original = Area("Área aberta · desfeita 1a2b3c4d", ativa: false);
        var represa = Area("Açude do meio", TipoArea.Represa);
        var piquete = Area("Piquete 2", TipoArea.Piquete);

        var plano = ZonasDoScript.Escolher([parte1, parte2, caatinga, original, represa, piquete]);

        Assert.Equal(["area_aberta_1", "caatinga", "piquete_2", "teste_cino_123"], plano.Zonas.Select(z => z.Zona));
        Assert.Same(parte1, plano.Zonas[0].Area);
        Assert.Empty(plano.AguardandoAprovacao);
        Assert.Empty(plano.NomesRepetidos);
    }

    [Fact]
    public void Escolher_ParteSemAprovacaoFicaDeFora()
    {
        var pendente = Area("Pasto novo", liberada: false);

        var plano = ZonasDoScript.Escolher([Area("Caatinga", TipoArea.Caatinga), pendente]);

        Assert.Equal(["caatinga"], plano.Zonas.Select(z => z.Zona));
        Assert.Equal([pendente], plano.AguardandoAprovacao);
    }

    [Fact]
    public void Escolher_NomesQueViramAMesmaZonaFicamDeFora()
    {
        // "Pasto-1" e "Pasto 1" viram "pasto_1"; "Fazenda" bateria com o contorno
        var a = Area("Pasto-1");
        var b = Area("Pasto 1");
        var fazenda = Area("Fazenda");

        var plano = ZonasDoScript.Escolher([a, b, fazenda, Area("Caatinga", TipoArea.Caatinga)]);

        Assert.Equal(["caatinga"], plano.Zonas.Select(z => z.Zona));
        Assert.Equal(3, plano.NomesRepetidos.Count);
    }

    [Fact]
    public void MontarKml_ContornoPrimeiroECadaFiguraComAZona()
    {
        const string poligono = "<Polygon><outerBoundaryIs><LinearRing><coordinates>-41.7,-12.5 -41.69,-12.5 -41.69,-12.49 -41.7,-12.5</coordinates></LinearRing></outerBoundaryIs></Polygon>";
        var kml = ZonasDoScript.MontarKml("Campo Formoso", $"<MultiGeometry>{poligono}</MultiGeometry>",
            [new FiguraDoScript("area_aberta_1", "Manga de baixo & cia", poligono)]);

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", kml);
        XNamespace ns = "http://www.opengis.net/kml/2.2";
        var marcadores = XDocument.Parse(kml).Descendants(ns + "Placemark").ToList();
        Assert.Equal(2, marcadores.Count);
        Assert.Equal(["fazenda", "area_aberta_1"], marcadores.Select(m => m.Descendants(ns + "value").Single().Value));
        Assert.Equal("Manga de baixo & cia", marcadores[1].Element(ns + "name")!.Value);
        // A geometria do PostGIS vem sem namespace e ganha o do KML
        Assert.NotNull(marcadores[1].Element(ns + "Polygon"));
        Assert.NotNull(marcadores[0].Element(ns + "MultiGeometry")!.Element(ns + "Polygon"));
    }

    [Fact]
    public void KmlDoScript_RecusadoComoDesenhoDaFazenda()
    {
        const string poligono = "<Polygon><outerBoundaryIs><LinearRing><coordinates>-41.7,-12.5 -41.69,-12.5 -41.69,-12.49 -41.7,-12.5</coordinates></LinearRing></outerBoundaryIs></Polygon>";
        var kml = ZonasDoScript.MontarKml("Campo Formoso", poligono, []);

        var erro = Assert.Throws<KmlInvalidoException>(() => KmlImportService.Ler(new MemoryStream(Encoding.UTF8.GetBytes(kml))));
        Assert.Contains("KML original da fazenda", erro.Message);
    }

    [Fact]
    public void ZonaDoKml_ImportacaoAchaAMesmaArea()
    {
        // O caminho de volta: o serie_cenas.csv traz a zona do KML e a importação liga pelo nome original
        var parte = Area("Teste Cino 123");
        var zona = ZonasDoScript.Escolher([parte]).Zonas.Single().Zona;
        var csv = $"""
            data,item,nuvem_cena_pct,zona,pixels_zona,pixels_validos_pct,ndvi,ndti,ndvi_p25,ndvi_p75
            2026-11-08,S2B_24LUM_20261108_0_L2A,3.2,{zona},4000,97.5,0.18,0.06,0.15,0.21
            """;

        var plano = ResultadoDoScript.Planejar(ResultadoDoScript.Ler(new MemoryStream(Encoding.UTF8.GetBytes(csv))), [(parte.Id, parte.NomeOriginal)]);

        Assert.Equal(parte.Id, plano.Leituras.Single().AreaId);
    }
}

/// <summary>O KML das áreas com a geometria saída do PostGIS, depois de uma divisão de verdade.</summary>
public sealed class ZonasDoScriptNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static string Retangulo(double oeste, double sul, double leste, double norte) =>
        FormattableString.Invariant($"MULTIPOLYGON((({oeste} {sul},{leste} {sul},{leste} {norte},{oeste} {norte},{oeste} {sul})))");

    [FatoComBanco]
    public async Task KmlLevaContornoEAsAreasLiberadas()
    {
        Guid fazenda;
        await using (var conexao = await banco.Fabrica.AbrirAsync())
        {
            var usuario = await conexao.ExecuteScalarAsync<Guid>(
                "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
                new { login = Guid.NewGuid().ToString("N") });
            fazenda = await conexao.ExecuteScalarAsync<Guid>("""
                INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText(@geom, 4674))
                RETURNING id
                """, new { usuario, geom = Retangulo(-41.71, -12.51, -41.69, -12.49) });
            async Task Inserir(string nome, string tipo, string geom, bool liberada) => await conexao.ExecuteAsync("""
                INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom, leitura_liberada)
                VALUES (@fazenda, @nome, @nome, @tipo, ST_GeomFromText(@geom, 4674), @liberada)
                """, new { fazenda, nome, tipo, geom, liberada });
            await Inserir("Área aberta 1", "pasto", Retangulo(-41.71, -12.51, -41.70, -12.49), true);
            await Inserir("Pasto novo", "pasto", Retangulo(-41.70, -12.51, -41.695, -12.49), false);
            await Inserir("Caatinga", "caatinga", Retangulo(-41.695, -12.51, -41.69, -12.49), true);
        }
        var areas = await new RepositorioAreas(banco.Fabrica).ListarDaFazendaAsync(fazenda, soAtivas: true);
        Assert.False(areas.Single(a => a.Nome == "Pasto novo").LeituraLiberada);

        var plano = ZonasDoScript.Escolher(areas);
        var kml = await new RepositorioAreas(banco.Fabrica).KmlParaOScriptAsync(fazenda, plano.Zonas);

        XNamespace ns = "http://www.opengis.net/kml/2.2";
        var marcadores = XDocument.Parse(kml!).Descendants(ns + "Placemark").ToList();
        Assert.Equal(["fazenda", "area_aberta_1", "caatinga"], marcadores.Select(m => m.Descendants(ns + "value").Single().Value));
        Assert.All(marcadores, m => Assert.NotEmpty(m.Descendants(ns + "coordinates")));
    }
}
