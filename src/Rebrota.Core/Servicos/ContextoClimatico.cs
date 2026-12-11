using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Uma nota do clima pronta para a tela: o texto e a linha da fonte.</summary>
public sealed record NotaClimaNaTela(string Texto, string Fonte);

/// <summary>
/// Quais notas do clima valem para uma fazenda num período, sem banco e sem tela. A mais nova primeiro
/// (pelo começo), no máximo <see cref="Maximo"/>, para a nota continuar discreta.
/// </summary>
public sealed class ContextoClimatico(Frases frases)
{
    public const int Maximo = 2;
    public const int TamanhoMaximoTexto = 280;
    public const int TamanhoMaximoFonte = 160;

    public IReadOnlyList<NotaClimaNaTela> Notas(IEnumerable<NotaClima> notas, string uf, DateOnly de, DateOnly ate) =>
        [.. notas.Where(n => n.ValeEntre(de, ate) && n.ValeNaUf(uf))
            .OrderByDescending(n => n.Inicio).ThenByDescending(n => n.Id).Take(Maximo)
            .Select(n => new NotaClimaNaTela(n.Texto, Preencher(frases.Clima.Fonte, ("fonte", n.Fonte.TrimEnd('.')))))];

    /// <summary>Lista de UFs digitada na área técnica ("BA, PE ce"): em maiúsculas, sem repetir. Nulo se alguma não é UF.</summary>
    public static IReadOnlyList<string>? LerUfs(string? texto)
    {
        var ufs = (texto ?? "").Split([',', ' ', ';', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(u => u.ToUpperInvariant()).Distinct().ToList();
        return ufs.All(Ufs.Contains) ? ufs : null;
    }

    public static readonly IReadOnlySet<string> Ufs = new HashSet<string>(
        ["AC", "AL", "AP", "AM", "BA", "CE", "DF", "ES", "GO", "MA", "MT", "MS", "MG", "PA", "PB", "PR", "PE", "PI", "RJ", "RN", "RS", "RO", "RR", "SC", "SP", "SE", "TO"]);
}
