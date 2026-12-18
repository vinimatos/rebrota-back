namespace Rebrota.Core.Dominio;

/// <summary>
/// Os insumos que entram como "Outro" (milho, soja, caroço, ureia, núcleo...). Neles o nome é o que separa um do outro,
/// no estoque e no que o lote come: sem nome, "Outro" não diz nada.
/// </summary>
public static class Insumos
{
    /// <summary>
    /// Os mais usados no semiárido, para sugerir ao digitar. Quando o catálogo do confinamento tem o alimento, vale o nome
    /// de lá ("Milho grão moído"), para o mesmo insumo não aparecer com dois nomes.
    /// </summary>
    public static readonly IReadOnlyList<string> Comuns =
    [
        "Milho grão moído", "Milho em grão", "Farelo de soja", "Soja em grão", "Caroço de algodão", "Torta de algodão",
        "Farelo de algodão", "DDG", "Sorgo grão moído", "Farelo de trigo", "Ureia pecuária", "Núcleo mineral", "Melaço",
    ];

    /// <summary>Os nomes que a fazenda já usa, primeiro, e depois os comuns; sem repetir (maiúscula e acento não contam).</summary>
    public static IReadOnlyList<string> Sugestoes(IEnumerable<string?> daFazenda)
    {
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        var lista = new List<string>();
        foreach (var nome in daFazenda.Select(n => n?.Trim()).OfType<string>().Where(n => n.Length > 0).Concat(Comuns))
            if (vistos.Add(Comparavel(nome))) lista.Add(nome);
        return lista;
    }

    /// <summary>
    /// O nome diz que tem ureia ("Ureia pecuária", "uréia", "Sal ureado", "mistura ureada"): pede adaptação e tem limite por
    /// trato.
    /// </summary>
    public static bool EUreia(string? nome) =>
        nome is not null && Comparavel(nome) is var c
        && (c.Contains("ureia", StringComparison.Ordinal) || c.Contains("ureado", StringComparison.Ordinal) || c.Contains("ureada", StringComparison.Ordinal));

    /// <summary>
    /// Os dois são o mesmo item do que o lote come: no "Outro", o mesmo nome (milho e caroço são dois); nos outros tipos,
    /// o mesmo tipo (o lote come um sal mineral de cada vez).
    /// </summary>
    public static bool MesmoItem(ProdutoRacao a, ProdutoRacao b) =>
        a.Tipo == b.Tipo && (a.Tipo != TipoSuplemento.Outro || Comparavel(a.Nome ?? "") == Comparavel(b.Nome ?? ""));

    /// <summary>O nome para comparar: sem espaço nas pontas, minúsculo e sem acento.</summary>
    public static string Comparavel(string nome) => BuscaConsultas.SemAcento(nome.Trim()).ToLowerInvariant();
}
