using System.Globalization;
using System.Text;

namespace Rebrota.Core.Servicos;

/// <summary>Uma represa achada pelo script (<c>represas.csv</c>): nome de zona, tamanho de cheia e desenho em WKT (lon/lat).</summary>
public sealed record RepresaDoScript(string Nome, double AreaCheiaM2, string Wkt);

/// <summary>Uma linha do <c>serie_agua.csv</c>: uma cena numa represa.</summary>
public sealed record LinhaAgua(int Linha, DateOnly Data, string Cena, double? NuvemCena, string Represa, int PixelsRepresa,
    double PctLimpa, int PixelsAgua, double AreaAguaM2);

public sealed record LeituraAguaParaGravar(Guid AreaId, string Cena, int PixelsRepresa, int PixelsAgua, double AreaAguaM2, double PctLimpa, bool Valida);

public sealed record PlanoAgua(IReadOnlyList<ImagemParaGravar> Imagens, IReadOnlyList<LeituraAguaParaGravar> Leituras,
    IReadOnlyDictionary<string, int> RepresasIgnoradas);

public enum ArquivoDeAgua { Nenhum, Represas, SerieAgua }

/// <summary>
/// Os arquivos do <c>agua_represas.py</c>, enviados pela área técnica junto com os do script do pasto.
/// Cada represa do arquivo vai para a área ativa do tipo represa com o mesmo nome original
/// ("represa_1", ou o nome do polígono no KML), como as zonas do pasto.
/// </summary>
public static class ArquivosDeAgua
{
    private static readonly string[] ColunasSerie = ["data", "item", "represa", "pixels_represa", "pixels_validos_pct", "pixels_agua", "area_agua_m2"];

    public static ArquivoDeAgua Identificar(string? cabecalho)
    {
        var colunas = (cabecalho ?? "").Split(',').Select(c => c.Trim().TrimStart('﻿').ToLowerInvariant()).ToHashSet();
        if (colunas.IsSupersetOf(["nome", "area_cheia_m2", "wkt"])) return ArquivoDeAgua.Represas;
        if (colunas.IsSupersetOf(ColunasSerie)) return ArquivoDeAgua.SerieAgua;
        return ArquivoDeAgua.Nenhum;
    }

    /// <summary>"represa_1" → "Represa 1": o nome que o produtor vê até alguém renomear.</summary>
    public static string NomeNaTela(string nome)
    {
        var texto = nome.Replace('_', ' ').Trim();
        return texto.Length == 0 ? "Represa" : char.ToUpperInvariant(texto[0]) + texto[1..];
    }

    /// <summary>Lê o <c>represas.csv</c>. O WKT vem entre aspas (tem vírgulas).</summary>
    public static IReadOnlyList<RepresaDoScript> LerRepresas(Stream arquivo)
    {
        using var leitor = new StreamReader(arquivo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        leitor.ReadLine();
        List<RepresaDoScript> represas = [];
        var numero = 1;
        while (leitor.ReadLine() is { } texto)
        {
            numero++;
            if (string.IsNullOrWhiteSpace(texto)) continue;
            var partes = texto.Split(',', 3);
            if (partes.Length < 3 || !double.TryParse(partes[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var area) || area <= 0)
                throw new ArquivoInvalidoException($"represas.csv, linha {numero}: esperava nome, área de cheia e desenho.");
            var wkt = partes[2].Trim().Trim('"').Trim();
            if (!wkt.StartsWith("POLYGON", StringComparison.OrdinalIgnoreCase) && !wkt.StartsWith("MULTIPOLYGON", StringComparison.OrdinalIgnoreCase))
                throw new ArquivoInvalidoException($"represas.csv, linha {numero}: o desenho precisa ser um polígono (WKT).");
            var nome = partes[0].Trim();
            if (nome.Length == 0) throw new ArquivoInvalidoException($"represas.csv, linha {numero}: sem o nome da represa.");
            represas.Add(new RepresaDoScript(nome, area, wkt));
        }
        return represas;
    }

    public static IReadOnlyList<LinhaAgua> LerSerie(Stream arquivo)
    {
        using var leitor = new StreamReader(arquivo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var cabecalho = leitor.ReadLine()?.Split(',').Select(c => c.Trim().TrimStart('﻿').ToLowerInvariant()).ToList()
            ?? throw new ArquivoInvalidoException("O serie_agua.csv está vazio.");
        int Coluna(string nome) => cabecalho.IndexOf(nome);
        List<LinhaAgua> linhas = [];
        var numero = 1;
        while (leitor.ReadLine() is { } texto)
        {
            numero++;
            if (string.IsNullOrWhiteSpace(texto)) continue;
            var c = texto.Split(',');
            if (c.Length < cabecalho.Count)
                throw new ArquivoInvalidoException($"serie_agua.csv, linha {numero}: esperava {cabecalho.Count} colunas e veio {c.Length}.");
            string Campo(string nome) => Coluna(nome) is var i and >= 0 ? c[i].Trim() : "";
            double Numero(string nome) => double.TryParse(Campo(nome), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) && v >= 0
                ? v : throw new ArquivoInvalidoException($"serie_agua.csv, linha {numero}: valor inválido na coluna {nome}.");
            if (!DateOnly.TryParseExact(Campo("data"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
                throw new ArquivoInvalidoException($"serie_agua.csv, linha {numero}: data inválida.");
            double? nuvem = double.TryParse(Campo("nuvem_cena_pct"), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? Math.Clamp(n, 0, 100) : null;
            var (pixels, agua) = ((int)Numero("pixels_represa"), (int)Numero("pixels_agua"));
            if (pixels == 0)
                throw new ArquivoInvalidoException(
                    $"serie_agua.csv, linha {numero}: a represa {Campo("represa")} ficou sem nenhum pixel. Ela fica fora da área que o script " +
                    "cobriu (achada com --margem numa rodada anterior?). Atualize o agua_represas.py e rode de novo com a mesma pasta de saída.");
            if (agua > pixels)
                throw new ArquivoInvalidoException($"serie_agua.csv, linha {numero}: pixels de água maiores que a represa.");
            linhas.Add(new LinhaAgua(numero, data, Campo("item"), nuvem, Campo("represa"), pixels, Math.Clamp(Numero("pixels_validos_pct"), 0, 100),
                agua, Numero("area_agua_m2")));
        }
        return linhas;
    }

    /// <summary>Liga cada linha à represa ativa de mesmo nome original; válida com 80% ou mais da represa sem nuvem.</summary>
    public static PlanoAgua Planejar(IReadOnlyList<LinhaAgua> linhas, IEnumerable<(Guid Id, string NomeOriginal)> represasAtivas)
    {
        var porNome = represasAtivas.GroupBy(r => ResultadoDoScript.NomeDeZona(r.NomeOriginal)).ToDictionary(g => g.Key, g => g.First().Id);
        var ignoradas = new Dictionary<string, int>(StringComparer.Ordinal);
        var leituras = new Dictionary<(Guid, string), LeituraAguaParaGravar>();
        foreach (var l in linhas)
        {
            if (!porNome.TryGetValue(ResultadoDoScript.NomeDeZona(l.Represa), out var id))
            {
                ignoradas[l.Represa] = ignoradas.GetValueOrDefault(l.Represa) + 1;
                continue;
            }
            leituras[(id, l.Cena)] = new LeituraAguaParaGravar(id, l.Cena, l.PixelsRepresa, l.PixelsAgua, l.AreaAguaM2, l.PctLimpa,
                l.PctLimpa >= ResultadoDoScript.MinimoAreaLimpa);
        }
        var cenas = leituras.Values.Select(l => l.Cena).ToHashSet(StringComparer.Ordinal);
        var imagens = linhas.Where(l => cenas.Contains(l.Cena)).GroupBy(l => l.Cena, StringComparer.Ordinal)
            .Select(g => new ImagemParaGravar(g.Key, g.First().Data, ResultadoDoScript.Satelite(g.Key), g.First().NuvemCena)).ToList();
        return new PlanoAgua(imagens, [.. leituras.Values], ignoradas);
    }
}
