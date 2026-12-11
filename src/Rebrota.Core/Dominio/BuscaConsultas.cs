using System.Globalization;
using System.Text;

namespace Rebrota.Core.Dominio;

/// <summary>
/// A busca de "Minhas consultas": o texto vale para o município (sem acento nem maiúscula) e para o número do CAR (sem
/// pontos e espaços, como está no recibo). Só letras, números, espaço e hífen entram na busca (nada de curinga).
/// </summary>
public sealed record BuscaConsultas(string? Texto, FiltroConsultas Filtro)
{
    public const int TextoMaximo = 60;

    public static readonly BuscaConsultas Nenhuma = new(null, FiltroConsultas.Todas);

    /// <summary>Como cada filtro vai no endereço (?filtro=...).</summary>
    public static readonly IReadOnlyDictionary<FiltroConsultas, string> Chaves = new Dictionary<FiltroConsultas, string>
    {
        [FiltroConsultas.Todas] = "",
        [FiltroConsultas.ComOcorrencia] = "ocorrencia",
        [FiltroConsultas.SemOcorrencia] = "limpas",
        [FiltroConsultas.NoLocal] = "local",
        [FiltroConsultas.ComAnotacao] = "anotacao",
    };

    public static BuscaConsultas Ler(string? texto, string? filtro)
    {
        var limpo = new string((texto ?? "").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-').ToArray()).Trim();
        if (limpo.Length > TextoMaximo) limpo = limpo[..TextoMaximo].Trim();
        var escolhido = Chaves.FirstOrDefault(p => p.Value.Length > 0 && p.Value == filtro).Key;
        return new(limpo.Length == 0 ? null : limpo, escolhido);
    }

    public bool Ativa => Texto is not null || Filtro != FiltroConsultas.Todas;

    /// <summary>O texto para comparar com o município: minúsculo e sem acento ("itubera").</summary>
    public string? Municipio => Texto is null ? null : SemAcento(Texto.ToLowerInvariant());

    /// <summary>O texto para comparar com o código gravado: maiúsculo, sem espaço (os pontos já saíram).</summary>
    public string? Codigo => Texto?.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();

    public static string SemAcento(string texto)
    {
        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
