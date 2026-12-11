namespace Rebrota.Core.Servicos;

/// <summary>Resultado do portão para um modelo, numa área, num alvo e num prazo; o motivo vai para a área técnica.</summary>
public sealed record ResultadoPortao(bool Aprovado, string Motivo);

/// <summary>
/// Portão 1 do plano de ML, sem banco e sem tela: um modelo só chega ao produtor quando, no teste no passado,
/// erra menos que a referência simples (a mediana da faixa normal do mês) e a faixa dele acerta perto de 8 em
/// cada 10 vezes. Faixa que acerta quase sempre é larga demais para ajudar; a que acerta pouco engana.
/// </summary>
public static class PortaoDoModelo
{
    /// <summary>Previsões do passado conferidas, no mínimo, para o teste valer.</summary>
    public const int MinimoTestes = 20;

    /// <summary>O erro do modelo precisa ser no máximo 95% do erro da referência (ganhar com folga, não por acaso).</summary>
    public const double MelhoraMinima = 0.95;

    /// <summary>A faixa p10–p90 deve conter o que aconteceu entre 70% e 90% das vezes (o esperado é 80%).</summary>
    public const double CoberturaMinima = 0.70, CoberturaMaxima = 0.90;

    /// <summary>"33%": sem depender da cultura do servidor.</summary>
    private static string Pct(double fracao) => $"{Math.Round(fracao * 100):0}%";

    public static ResultadoPortao Avaliar(LinhaAvaliacao a)
    {
        if (a.Testes < MinimoTestes)
            return new(false, $"Poucos testes: {a.Testes} (mínimo {MinimoTestes}).");
        if (a.ErroModelo > a.ErroReferencia * MelhoraMinima)
            return new(false, a.ErroReferencia == 0
                ? "A referência não erra: não há o que melhorar."
                : $"Não ganha da referência: erro {a.ErroModelo.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)} contra {a.ErroReferencia.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)} da faixa normal.");
        if (a.Cobertura < CoberturaMinima)
            return new(false, $"A faixa acerta pouco: {Pct(a.Cobertura)} das vezes (mínimo {Pct(CoberturaMinima)}). Ela engana.");
        if (a.Cobertura > CoberturaMaxima)
            return new(false, $"A faixa é larga demais: acerta {Pct(a.Cobertura)} das vezes (máximo {Pct(CoberturaMaxima)}). Ela não ajuda.");
        var ganho = a.ErroReferencia == 0 ? 0 : 1 - a.ErroModelo / a.ErroReferencia;
        return new(true, $"Erra {Pct(ganho)} menos que a faixa normal; a faixa acerta {Pct(a.Cobertura)} das vezes.");
    }

    /// <summary>
    /// Das previsões mais recentes, as que podem ir para a tela: só as de modelo, alvo e prazo aprovados no portão
    /// para aquela área.
    /// </summary>
    public static IReadOnlyList<PrevisaoParaGravar> Liberadas(IEnumerable<PrevisaoParaGravar> previsoes, IEnumerable<AvaliacaoParaGravar> avaliacoes)
    {
        var aprovadas = avaliacoes.Where(a => Avaliar(a.Linha).Aprovado)
            .Select(a => (a.AreaId, a.Linha.Modelo, a.Linha.Alvo, a.Linha.HorizonteDias)).ToHashSet();
        return [.. previsoes.Where(p => aprovadas.Contains((p.AreaId, p.Linha.Modelo, p.Linha.Alvo, p.Linha.HorizonteDias)))];
    }
}
