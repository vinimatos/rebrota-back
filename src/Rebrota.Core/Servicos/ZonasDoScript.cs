using System.Text;
using System.Xml;
using System.Xml.Linq;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Uma área que vai para o KML do script, com o nome de zona que o <c>serie_cenas.csv</c> vai trazer.</summary>
public sealed record ZonaDoScript(string Zona, Area Area);

/// <summary>
/// As áreas que entram no KML do script e as que ficam de fora, com o motivo.
/// </summary>
/// <param name="AguardandoAprovacao">Partes de divisão que ainda esperam a aprovação (leitura não liberada).</param>
/// <param name="NomesRepetidos">Áreas cujo nome original vira a mesma zona de outra (ou a zona reservada "fazenda").</param>
public sealed record PlanoZonas(
    IReadOnlyList<ZonaDoScript> Zonas,
    IReadOnlyList<Area> AguardandoAprovacao,
    IReadOnlyList<Area> NomesRepetidos);

/// <summary>Uma figura do KML: o nome da zona, o nome para gente ler e a geometria já em KML (do <c>ST_AsKML</c>).</summary>
public sealed record FiguraDoScript(string Zona, string Nome, string KmlGeometria);

/// <summary>
/// O KML das áreas para o <c>analisar_fazenda.py</c>. O KML original da fazenda só tem o contorno e a linha
/// caatinga × área aberta; as áreas que o produtor dividiu no mapa existem só no banco. Este KML leva o contorno
/// (zona <c>fazenda</c>) e cada área ativa com a leitura liberada (menos as represas, que são do
/// <c>agua_represas.py</c>), cada uma marcada com a zona que o script deve gravar. A zona é o nome original passado
/// por <see cref="ResultadoDoScript.NomeDeZona"/>, que é como a importação acha a área de volta.
/// </summary>
public static class ZonasDoScript
{
    public const string ZonaFazenda = "fazenda";

    /// <summary>Nome do campo do <c>ExtendedData</c> que diz ao script a zona de cada figura.</summary>
    public const string CampoZona = "zona";

    private static readonly XNamespace Kml = "http://www.opengis.net/kml/2.2";

    public static PlanoZonas Escolher(IEnumerable<Area> areas)
    {
        var candidatas = areas.Where(a => a.Ativa && a.Tipo != TipoArea.Represa).ToList();
        var aguardando = candidatas.Where(a => !a.LeituraLiberada).OrderBy(a => a.Nome, StringComparer.CurrentCulture).ToList();
        var porZona = candidatas
            .Where(a => a.LeituraLiberada)
            .GroupBy(a => ResultadoDoScript.NomeDeZona(a.NomeOriginal), StringComparer.Ordinal)
            .ToList();
        // Duas áreas com a mesma zona: a importação não saberia para qual mandar a leitura, então nenhuma vai
        var repetidas = porZona
            .Where(g => g.Count() > 1 || g.Key.Length == 0 || g.Key == ZonaFazenda)
            .SelectMany(g => g)
            .OrderBy(a => a.Nome, StringComparer.CurrentCulture)
            .ToList();
        var zonas = porZona
            .Where(g => g.Count() == 1 && g.Key.Length > 0 && g.Key != ZonaFazenda)
            .Select(g => new ZonaDoScript(g.Key, g.Single()))
            .OrderBy(z => z.Zona, StringComparer.Ordinal)
            .ToList();
        return new PlanoZonas(zonas, aguardando, repetidas);
    }

    /// <summary>
    /// Monta o KML: o contorno da fazenda primeiro (zona <see cref="ZonaFazenda"/>) e depois as áreas. As geometrias
    /// vêm do <c>ST_AsKML</c> (sem namespace); aqui elas ganham o namespace do KML.
    /// </summary>
    public static string MontarKml(string nomeFazenda, string kmlContorno, IEnumerable<FiguraDoScript> areas)
    {
        var figuras = new[] { new FiguraDoScript(ZonaFazenda, nomeFazenda, kmlContorno) }.Concat(areas);
        var documento = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(Kml + "kml",
                new XElement(Kml + "Document",
                    new XElement(Kml + "name", $"{nomeFazenda} · áreas para o script"),
                    new XElement(Kml + "description",
                        "Gerado pelo Rebrota para o analisar_fazenda.py. Cada figura leva a zona do script em ExtendedData. " +
                        "Não envie este arquivo como desenho da fazenda."),
                    figuras.Select(f => new XElement(Kml + "Placemark",
                        new XElement(Kml + "name", f.Nome),
                        new XElement(Kml + "ExtendedData",
                            new XElement(Kml + "Data", new XAttribute("name", CampoZona), new XElement(Kml + "value", f.Zona))),
                        ComNamespace(XElement.Parse(f.KmlGeometria)))))));

        var texto = new StringBuilder();
        using (var escritor = XmlWriter.Create(texto, new XmlWriterSettings { Indent = true, Encoding = Encoding.UTF8 }))
            documento.Save(escritor);
        // O StringBuilder é UTF-16 por dentro; o arquivo sai em UTF-8, como a declaração diz
        return texto.ToString().Replace("encoding=\"utf-16\"", "encoding=\"UTF-8\"", StringComparison.Ordinal);
    }

    private static XElement ComNamespace(XElement elemento)
    {
        foreach (var e in elemento.DescendantsAndSelf())
            if (e.Name.Namespace == XNamespace.None) e.Name = Kml + e.Name.LocalName;
        return elemento;
    }
}
