using System.Globalization;

namespace Rebrota.Core.Dominio;

/// <summary>
/// Uma fonte de água do lote: uma represa (área) ou uma fonte da manutenção (cisterna, caixa d'água, poço, água
/// encanada). As duas nulas: nenhuma.
/// </summary>
public readonly record struct FonteDoLote(Guid? Represa, long? Estrutura)
{
    public const string ValorNenhuma = "nenhuma";

    public bool Vazia => Represa is null && Estrutura is null;

    /// <summary>O valor no formulário: "r:{id}" represa, "e:{id}" fonte da manutenção, "nenhuma".</summary>
    public string Valor => Represa is { } r ? $"r:{r}"
        : Estrutura is { } e ? $"e:{e.ToString(CultureInfo.InvariantCulture)}"
        : ValorNenhuma;

    /// <summary>Lê o valor do formulário; nulo quando não é nenhum dos três formatos.</summary>
    public static FonteDoLote? Ler(string? valor)
    {
        if (valor == ValorNenhuma) return default(FonteDoLote);
        if (valor is null || valor.Length < 3 || valor[1] != ':') return null;
        var resto = valor[2..];
        return valor[0] switch
        {
            'r' when Guid.TryParse(resto, CultureInfo.InvariantCulture, out var represa) => new FonteDoLote(represa, null),
            'e' when long.TryParse(resto, NumberStyles.None, CultureInfo.InvariantCulture, out var estrutura) => new FonteDoLote(null, estrutura),
            _ => null,
        };
    }
}

/// <summary>Uma fonte de água com o nome para a tela.</summary>
public sealed record FonteComNome(FonteDoLote Fonte, string Nome);

/// <summary>
/// Onde o lote bebe hoje e a reserva (para onde vai se essa água acabar), com os nomes para a tela. O lote pode beber em
/// mais de uma água ao mesmo tempo: a primeira é a <paramref name="Principal"/>; as outras, <paramref name="Outras"/>.
/// </summary>
public sealed record AguaDoLote(FonteDoLote Principal, string? PrincipalNome, FonteDoLote Reserva, string? ReservaNome,
    IReadOnlyList<FonteComNome>? Outras = null)
{
    /// <summary>Todas as águas onde o lote bebe hoje, a principal primeiro (vazio: falta dizer).</summary>
    public IReadOnlyList<FonteDoLote> Fontes =>
        [.. (Principal.Vazia ? [] : new[] { Principal }).Concat((Outras ?? []).Select(o => o.Fonte)).Where(f => !f.Vazia).Distinct()];

    /// <summary>Os nomes das águas onde o lote bebe hoje, a principal primeiro.</summary>
    public IReadOnlyList<string> Nomes =>
        [.. (PrincipalNome is null ? [] : new[] { PrincipalNome }).Concat((Outras ?? []).Select(o => o.Nome))];
}
