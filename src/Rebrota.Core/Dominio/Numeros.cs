using System.Globalization;

namespace Rebrota.Core.Dominio;

/// <summary>Números no padrão brasileiro: vírgula decimal, ponto de milhar, R$.</summary>
public static class Numeros
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"1.200".</summary>
    public static string Inteiro(int valor) => valor.ToString("#,##0", PtBr);

    /// <summary>"12,4" (uma casa só quando tem).</summary>
    public static string UmaCasa(decimal valor) => valor.ToString("#,##0.#", PtBr);

    /// <summary>"0,85 m", "10,2 m", "1.200 m".</summary>
    public static string Metros(decimal valor) => $"{valor.ToString("#,##0.##", PtBr)} m";

    /// <summary>"380 kg", "0,45 kg" (até duas casas, só quando tem).</summary>
    public static string Kg(decimal valor) => $"{valor.ToString("#,##0.##", PtBr)} kg";

    /// <summary>"R$ 1.234,56", sempre com duas casas e espaço comum depois do R$.</summary>
    public static string Reais(decimal valor) => "R$ " + Math.Round(valor, 2, MidpointRounding.AwayFromZero).ToString("#,##0.00", PtBr);

    /// <summary>"R$ 17.400": sem centavos, para as contas grandes (lucro do lote, preço de equilíbrio da arroba).</summary>
    public static string ReaisRedondo(decimal valor) => "R$ " + Math.Round(valor, 0, MidpointRounding.AwayFromZero).ToString("#,##0", PtBr);

    /// <summary>A frase com "R$" e o valor sempre na mesma linha (espaço que não quebra), para texto corrido na tela estreita.</summary>
    /// <summary>O índice de verde do satélite com duas casas ("0,42").</summary>
    public static string Verde(double valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero).ToString("0.00", PtBr);

    /// <summary>A diferença do verde com o sinal ("+0,03", "−0,02", "0,00"), com o menos tipográfico.</summary>
    public static string VerdeComSinal(double diferenca)
    {
        var arredondada = Math.Round(diferenca, 2, MidpointRounding.AwayFromZero);
        var texto = Math.Abs(arredondada).ToString("0.00", PtBr);
        return arredondada switch { > 0 => "+" + texto, < 0 => "\u2212" + texto, _ => texto };
    }

    public static string SemQuebrarReais(string texto) => texto.Replace("R$ ", "R$\u00A0", StringComparison.Ordinal);

    /// <summary>
    /// Lê o que o produtor digitou: "380", "380,5", "380.5", "1.200" ou "1.200,50". Devolve nulo se não
    /// for um número.
    /// </summary>
    public static decimal? Ler(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var limpo = texto.Trim().Replace(" ", "", StringComparison.Ordinal).Replace("R$", "", StringComparison.OrdinalIgnoreCase)
            .Replace("kg", "", StringComparison.OrdinalIgnoreCase);
        if (limpo.Contains(','))
            limpo = limpo.Replace(".", "", StringComparison.Ordinal).Replace(',', '.');
        else if (limpo.Count(c => c == '.') > 1 || (limpo.IndexOf('.') is var p and >= 0 && limpo.Length - p - 1 == 3 && p > 0 && limpo[0] != '0'))
            // "1.200" e "1.200.000" são milhar; "0.450" continua decimal
            limpo = limpo.Replace(".", "", StringComparison.Ordinal);
        return decimal.TryParse(limpo, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor) ? valor : null;
    }
}
