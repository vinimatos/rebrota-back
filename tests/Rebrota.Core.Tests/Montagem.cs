using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>Atalhos para montar leituras e faixas nos testes.</summary>
internal static class Montagem
{
    public static readonly DateOnly Hoje = new(2026, 11, 15);

    public static AreaParaLeitura AreaAberta { get; } = new(Guid.NewGuid(), "Área aberta", TipoArea.Pasto, 291m);
    public static AreaParaLeitura Caatinga { get; } = new(Guid.NewGuid(), "Caatinga", TipoArea.Caatinga, 38.5m);

    public static LeituraPonto L(int ano, int mes, int dia, double ndvi, double ndti = 0.12, bool valida = true) =>
        new(new DateOnly(ano, mes, dia), ndvi, ndti, valida);

    /// <summary>Faixa com o mesmo cálculo do job: quantis (interpolação linear) das medianas mensais de cada ano.</summary>
    public static FaixaMes Faixa(Indice indice, int mes, IReadOnlyDictionary<int, double> valores)
    {
        var v = valores.Values.Order().ToList();
        return new FaixaMes(indice, mes, Quantil(v, 0.25), Quantil(v, 0.5), Quantil(v, 0.75), v[0], v[^1], valores);
    }

    /// <summary>Sete anos (2019–2025) em volta de um valor base.</summary>
    public static FaixaMes FaixaEmVolta(Indice indice, int mes, double baseValor)
    {
        double[] desvios = [-0.03, -0.01, 0, 0.01, 0.02, 0.03, -0.02];
        return Faixa(indice, mes, desvios.Select((d, i) => (Ano: 2019 + i, Valor: Math.Round(baseValor + d, 4))).ToDictionary(x => x.Ano, x => x.Valor));
    }

    /// <summary>Doze meses de faixa, verde e capim seco, com o mesmo valor base.</summary>
    public static List<FaixaMes> AnoInteiro(double verde, double capim = 0.12) =>
        [.. Enumerable.Range(1, 12).SelectMany(m => new[] { FaixaEmVolta(Indice.Ndvi, m, verde), FaixaEmVolta(Indice.Ndti, m, capim) })];

    private static double Quantil(List<double> ordenados, double q)
    {
        var posicao = (ordenados.Count - 1) * q;
        var baixo = (int)Math.Floor(posicao);
        var alto = (int)Math.Ceiling(posicao);
        return ordenados[baixo] + (ordenados[alto] - ordenados[baixo]) * (posicao - baixo);
    }
}
