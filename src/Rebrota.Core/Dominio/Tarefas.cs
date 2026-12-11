using System.Globalization;

namespace Rebrota.Core.Dominio;

/// <summary>
/// Área em tarefas como o produtor conhece. A planta do técnico manda: se ele informou a área, a tela
/// mostra essa (329,5); se não, mostra a calculada pelo desenho arredondada para inteiro (291).
/// </summary>
public static class Tarefas
{
    public const decimal Maximo = 10_000_000m;

    /// <summary>Uma tarefa baiana em m² (a mesma conta do banco, area_em_tarefas).</summary>
    public const decimal MetrosQuadrados = 4356m;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>O valor que vai para a tela do produtor.</summary>
    public static decimal? NaTela(decimal? calculada, decimal? informada) =>
        informada ?? (calculada is { } c ? Math.Round(c, 0, MidpointRounding.AwayFromZero) : null);

    /// <summary>"329,5 tarefas", "291 tarefas", "1 tarefa": casa decimal só quando o valor tem.</summary>
    public static string Formatar(decimal? tarefas) =>
        tarefas is { } t ? $"{t.ToString("#,##0.#", PtBr)} {(t == 1 ? "tarefa" : "tarefas")}" : "—";

    /// <summary>
    /// Lê o que o técnico digitou: "329,5", "329.5" ou "291". Vazio é válido (usa a calculada).
    /// Devolve a mensagem de erro, ou nulo.
    /// </summary>
    public static string? Interpretar(string? texto, out decimal? valor)
    {
        valor = null;
        if (string.IsNullOrWhiteSpace(texto)) return null;

        var limpo = texto.Trim().Replace(" ", "", StringComparison.Ordinal).Replace(',', '.');
        if (limpo.Count(c => c == '.') > 1 || !decimal.TryParse(limpo, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var lido))
            return "Informe a área em tarefas só com números, ex.: 329,5.";
        if (lido <= 0 || lido >= Maximo)
            return "A área em tarefas precisa ser maior que zero.";
        if (lido != Math.Round(lido, 1))
            return "Use no máximo uma casa decimal, como na planta (ex.: 38,5).";

        valor = lido;
        return null;
    }

    /// <summary>Valor para preencher o campo do formulário: "329,5".</summary>
    public static string ParaCampo(decimal? valor) => valor?.ToString("0.#", PtBr) ?? "";
}
