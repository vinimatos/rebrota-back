using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Rebrota.Core.Servicos;

public sealed record Coordenada(double Lon, double Lat);

public sealed record FiguraKml(string Nome, IReadOnlyList<Coordenada> Pontos);

/// <summary>
/// Desenho da fazenda lido do KML: o maior polígono fechado é a fazenda, os outros polígonos são
/// piquetes e as linhas abertas dividem a fazenda (como no script Python, a parte menor vira caatinga
/// e a maior, área aberta). O corte em si é feito pelo PostGIS, no repositório.
/// </summary>
public sealed record DesenhoKml(FiguraKml Fazenda, IReadOnlyList<FiguraKml> Piquetes, IReadOnlyList<FiguraKml> Linhas);

public sealed class KmlInvalidoException(string mensagem) : Exception(mensagem);

/// <summary>Lê o KML do técnico com System.Xml.Linq. Sem biblioteca de geometria: a conta fica no banco.</summary>
public static class KmlImportService
{
    // O script prolonga as pontas da linha para garantir que ela cruza o limite da fazenda
    internal const double ProlongamentoGraus = 1e-5;
    private const double Tolerancia = 1e-9;

    public static DesenhoKml Ler(Stream arquivo)
    {
        XDocument documento;
        try
        {
            using var leitor = XmlReader.Create(arquivo, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            documento = XDocument.Load(leitor);
        }
        catch (XmlException)
        {
            throw new KmlInvalidoException("O arquivo não é um KML válido.");
        }

        // O KML das áreas para o script (ZonasDoScript) leva cada pasto como um polígono: enviado aqui, viraria piquete
        if (documento.Descendants().Any(e => e.Name.LocalName == "Data" && (string?)e.Attribute("name") == ZonasDoScript.CampoZona))
            throw new KmlInvalidoException(
                "Este é o KML das áreas para o script, gerado pelo sistema. Aqui vai o KML original da fazenda, com o contorno.");

        List<FiguraKml> poligonos = [];
        List<FiguraKml> linhas = [];
        foreach (var marcador in documento.Descendants().Where(e => e.Name.LocalName == "Placemark"))
        {
            var nome = marcador.Elements().FirstOrDefault(e => e.Name.LocalName == "name")?.Value.Trim() is { Length: > 0 } n ? n : "Sem nome";
            foreach (var coordenadas in marcador.Descendants().Where(e => e.Name.LocalName == "coordinates"))
            {
                var pontos = LerCoordenadas(coordenadas.Value);
                if (pontos.Count < 2) continue;
                var fechado = pontos.Count >= 4 && Igual(pontos[0], pontos[^1]);
                (fechado ? poligonos : linhas).Add(new FiguraKml(nome, pontos));
            }
        }

        if (poligonos.Count == 0)
            throw new KmlInvalidoException("Nenhum polígono fechado encontrado no KML. O contorno da fazenda precisa ser um polígono.");

        var fazenda = poligonos.MaxBy(p => AreaPlana(p.Pontos))!;
        return new DesenhoKml(fazenda, [.. poligonos.Where(p => p != fazenda)], [.. linhas.Select(Prolongar)]);
    }

    /// <summary>Palavras que fazem um polígono do KML virar represa (o script de água usa as mesmas).</summary>
    public static readonly string[] PalavrasDeRepresa = ["represa", "acude", "aguada", "barreiro", "barragem", "lagoa", "tanque"];

    /// <summary>"Açude do Meio" → true: o nome tem uma das <see cref="PalavrasDeRepresa"/>.</summary>
    public static bool EhRepresa(string nome)
    {
        var zona = ResultadoDoScript.NomeDeZona(nome);
        return PalavrasDeRepresa.Any(zona.Contains);
    }

    private static List<Coordenada> LerCoordenadas(string texto)
    {
        List<Coordenada> pontos = [];
        foreach (var token in texto.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            var partes = token.Split(',');
            if (partes.Length < 2 ||
                !double.TryParse(partes[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon) ||
                !double.TryParse(partes[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
                lon is < -180 or > 180 || lat is < -90 or > 90)
                throw new KmlInvalidoException($"Coordenada inválida no KML: \"{token}\".");
            pontos.Add(new Coordenada(lon, lat));
        }
        return pontos;
    }

    private static bool Igual(Coordenada a, Coordenada b) => Math.Abs(a.Lon - b.Lon) <= Tolerancia && Math.Abs(a.Lat - b.Lat) <= Tolerancia;

    // Fórmula do laço em graus: serve para comparar polígonos da mesma fazenda, não para medir área
    internal static double AreaPlana(IReadOnlyList<Coordenada> pontos)
    {
        var soma = 0.0;
        for (var i = 0; i < pontos.Count - 1; i++)
            soma += pontos[i].Lon * pontos[i + 1].Lat - pontos[i + 1].Lon * pontos[i].Lat;
        return Math.Abs(soma) / 2;
    }

    internal static FiguraKml Prolongar(FiguraKml linha)
    {
        static Coordenada Estender(Coordenada a, Coordenada b)
        {
            var (dx, dy) = (a.Lon - b.Lon, a.Lat - b.Lat);
            var n = Math.Sqrt(dx * dx + dy * dy);
            if (n == 0) n = 1;
            return new Coordenada(a.Lon + dx / n * ProlongamentoGraus, a.Lat + dy / n * ProlongamentoGraus);
        }

        var pontos = linha.Pontos.ToList();
        pontos[0] = Estender(pontos[0], pontos[1]);
        pontos[^1] = Estender(pontos[^1], pontos[^2]);
        return linha with { Pontos = pontos };
    }

    public static string WktPoligono(FiguraKml figura) => $"POLYGON(({Pontos(figura.Pontos)}))";

    public static string WktLinha(FiguraKml figura) => $"LINESTRING({Pontos(figura.Pontos)})";

    private static string Pontos(IReadOnlyList<Coordenada> pontos)
    {
        var texto = new StringBuilder();
        foreach (var p in pontos)
        {
            if (texto.Length > 0) texto.Append(',');
            texto.Append(p.Lon.ToString("R", CultureInfo.InvariantCulture)).Append(' ').Append(p.Lat.ToString("R", CultureInfo.InvariantCulture));
        }
        return texto.ToString();
    }
}
