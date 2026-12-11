using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Lê a página de cotações da SEAGRI-BA (<c>ba.gov.br/seagri/cotacao</c>, tabela do Drupal, 50 linhas por página). Cada
/// célula traz no atributo <c>headers</c> a coluna a que pertence (data, produto, praça, tipo, unidade, preço). Só entram
/// as linhas de boi gordo por arroba com preço; "Sem cotação" fica de fora. Sem tabela na página: formato mudou ("fora do
/// ar" com o motivo, nunca erro na tela); período sem cotação: o bloco da consulta sem a tabela. A tabela só traz linhas
/// quando o período vai no endereço.
/// </summary>
public static partial class LeitorSeagri
{
    public const string FormatoMudou = "a página veio num formato diferente do esperado";

    /// <summary>O nome da fonte gravado em cada cotação automática.</summary>
    public const string Fonte = "SEAGRI-BA";

    /// <summary>O código da fonte em <c>cotacao_busca</c>.</summary>
    public const string CodigoBusca = "seagri_ba";

    /// <summary>Código do produto "Boi Gordo" no filtro da página.</summary>
    public const int ProdutoBoiGordo = 41;

    public const string Uf = "BA";

    /// <summary>A praça vem em maiúsculas e sem acento; aqui o nome como se escreve.</summary>
    private static readonly Dictionary<string, string> NomesDasPracas = new(StringComparer.Ordinal)
    {
        ["FEIRA DE SANTANA"] = "Feira de Santana",
        ["JEQUIE"] = "Jequié",
        ["ITAPETINGA"] = "Itapetinga",
        ["SALVADOR"] = "Salvador",
        ["SANTO ANTONIO DE JESUS"] = "Santo Antônio de Jesus",
        ["BARREIRAS"] = "Barreiras",
        ["LUIS EDUARDO MAGALHAES"] = "Luís Eduardo Magalhães",
        ["VITORIA DA CONQUISTA"] = "Vitória da Conquista",
        ["ALAGOINHAS"] = "Alagoinhas",
        ["JUAZEIRO"] = "Juazeiro",
    };

    /// <summary>O endereço de uma página do período (a primeira é a 0), da mais nova para a mais velha.</summary>
    public static string Endereco(string baseUrl, DateOnly desde, DateOnly ate, int pagina) =>
        $"{baseUrl}?produto={ProdutoBoiGordo}&praca=All&tipo=All"
        + $"&data%5Bmin%5D%5Bdate%5D={desde:yyyy-MM-dd}&data%5Bmax%5D%5Bdate%5D={ate:yyyy-MM-dd}"
        + $"&order=data&sort=desc&page={pagina.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>As cotações da página. Página sem a tabela: "fora do ar" com o motivo. Tabela vazia: lista vazia.</summary>
    public static ResultadoFonte<IReadOnlyList<CotacaoLida>> Ler(string html)
    {
        if (!html.Contains("view-preco-table-column", StringComparison.Ordinal))
            // Período sem cotação: a página traz o bloco da consulta (view-id-cotacoes) sem a tabela
            return html.Contains("view-id-cotacoes", StringComparison.Ordinal)
                ? Dominio.Fonte.Certo<IReadOnlyList<CotacaoLida>>([])
                : Dominio.Fonte.ForaDoAr<IReadOnlyList<CotacaoLida>>(FormatoMudou);

        var lista = new List<CotacaoLida>();
        foreach (Match linha in Linha().Matches(html))
        {
            var celulas = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match celula in Celula().Matches(linha.Groups[1].Value))
                celulas[celula.Groups[1].Value] = celula.Groups[2].Value;
            if (!celulas.TryGetValue("view-data-table-column", out var data) || !celulas.TryGetValue("view-preco-table-column", out var preco))
                continue;

            if (Data().Match(data) is not { Success: true } d
                || !DateOnly.TryParseExact(d.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
                return Dominio.Fonte.ForaDoAr<IReadOnlyList<CotacaoLida>>(FormatoMudou);

            var produto = Texto(celulas.GetValueOrDefault("view-label-1-table-column"));
            var unidade = Texto(celulas.GetValueOrDefault("view-label-3-table-column"));
            if (!produto.Equals("Boi Gordo", StringComparison.OrdinalIgnoreCase) || !unidade.Equals("arroba", StringComparison.OrdinalIgnoreCase))
                continue;
            var valor = Preco(Texto(preco));
            if (valor is null) continue;

            var praca = Texto(celulas.GetValueOrDefault("view-label-table-column"));
            if (praca.Length < 2) continue;
            lista.Add(new CotacaoLida(dia, NomeDaPraca(praca), Uf, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, valor.Value));
        }
        return Dominio.Fonte.Certo<IReadOnlyList<CotacaoLida>>(lista);
    }

    /// <summary>A última página do período, pelos links da paginação (0 quando só há uma).</summary>
    public static int UltimaPagina(string html)
    {
        var maior = 0;
        foreach (Match m in Pagina().Matches(html))
            if (int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > maior)
                maior = n;
        return maior;
    }

    /// <summary>"FEIRA DE SANTANA" → "Feira de Santana"; praça nova sai com as iniciais maiúsculas.</summary>
    public static string NomeDaPraca(string praca)
    {
        var chave = Espacos().Replace(praca.Trim(), " ").ToUpperInvariant();
        if (NomesDasPracas.TryGetValue(chave, out var nome)) return nome;
        var palavras = chave.ToLower(Numeros.PtBr).Split(' ');
        return string.Join(' ', palavras.Select((p, i) =>
            i > 0 && p is "de" or "da" or "do" or "das" or "dos" or "e" ? p : Numeros.PtBr.TextInfo.ToTitleCase(p)));
    }

    /// <summary>"385,00" → 385; "Sem cotação" ou zero → nulo.</summary>
    private static decimal? Preco(string texto)
    {
        if (!PrecoValido().IsMatch(texto)) return null;
        var valor = decimal.Parse(texto.Replace(".", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        return valor > 0 ? valor : null;
    }

    private static string Texto(string? html) =>
        html is null ? "" : Espacos().Replace(WebUtility.HtmlDecode(Marcas().Replace(html, " ")), " ").Trim();

    [GeneratedRegex(@"<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Linha();

    [GeneratedRegex(@"<td[^>]*\bheaders=""([^""]+)""[^>]*>(.*?)</td>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Celula();

    [GeneratedRegex(@"<time[^>]*\bdatetime=""(\d{4}-\d{2}-\d{2})T", RegexOptions.IgnoreCase)]
    private static partial Regex Data();

    [GeneratedRegex(@"[?&;]page=(\d{1,4})\b")]
    private static partial Regex Pagina();

    [GeneratedRegex(@"^\d{1,3}(\.\d{3})*(,\d{1,2})?$|^\d+(,\d{1,2})?$")]
    private static partial Regex PrecoValido();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Marcas();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espacos();
}
