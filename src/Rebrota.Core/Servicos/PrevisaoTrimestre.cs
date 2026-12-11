using System.Globalization;
using System.Text.Json;
using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Um mês da previsão sazonal: chuva média prevista e anomalia (diferença para o normal do modelo), na mesma unidade.</summary>
public sealed record MesSazonal(DateOnly Mes, double Media, double Anomalia)
{
    /// <summary>O normal do modelo para o mês: a média prevista menos a anomalia.</summary>
    public double Normal => Media - Anomalia;
}

public enum TendenciaChuva { Abaixo, Dentro, Acima }

/// <summary>Previsão sazonal guardada para a fazenda.</summary>
public sealed record PrevisaoSazonal(DateOnly EmitidaEm, IReadOnlyList<MesSazonal> Meses);

/// <summary>
/// Tendência de chuva dos próximos 3 meses pela previsão sazonal (Open-Meteo, ECMWF SEAS5), sem banco e
/// sem tela. Compara a previsão com o normal do próprio modelo (a anomalia), não com a chuva medida, para
/// o erro de sempre do modelo não virar "acima" ou "abaixo". É tendência para a região, não certeza.
/// </summary>
public sealed class PrevisaoTrimestre(Frases frases)
{
    /// <summary>Quanto a chuva prevista precisa passar do normal (ou ficar abaixo) para dizer acima ou abaixo.</summary>
    public const double Margem = 0.20;
    public const int Meses = 3;
    /// <summary>A previsão sazonal sai uma vez por mês: buscar de novo depois de tantos dias.</summary>
    public const int DiasEntreBuscas = 7;

    /// <summary>
    /// Resposta da API sazonal com <c>monthly=precipitation_mean,precipitation_anomaly</c>. Mês sem um dos
    /// dois valores fica de fora.
    /// </summary>
    public static IReadOnlyList<MesSazonal> LerOpenMeteo(string json)
    {
        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        if (raiz.TryGetProperty("error", out var erro) && erro.ValueKind == JsonValueKind.True)
            throw new InvalidOperationException("Open-Meteo recusou o pedido: " + (raiz.TryGetProperty("reason", out var r) ? r.GetString() : "sem motivo"));
        var mensal = raiz.GetProperty("monthly");
        var meses = mensal.GetProperty("time").EnumerateArray()
            .Select(t => DateOnly.ParseExact(t.GetString()![..7] + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();
        var media = mensal.GetProperty("precipitation_mean").EnumerateArray().Select(Numero).ToList();
        var anomalia = mensal.GetProperty("precipitation_anomaly").EnumerateArray().Select(Numero).ToList();
        return [.. meses.Select((m, i) => (m, Media: media.ElementAtOrDefault(i), Anomalia: anomalia.ElementAtOrDefault(i)))
            .Where(x => x.Media is not null && x.Anomalia is not null)
            .Select(x => new MesSazonal(x.m, x.Media!.Value, x.Anomalia!.Value))];
    }

    private static double? Numero(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : null;

    /// <summary>
    /// Os 3 meses seguintes ao mês de hoje: soma das anomalias sobre a soma do normal. Nulo sem os 3 meses
    /// ou com o normal zerado (estação em que normalmente não chove).
    /// </summary>
    public static (TendenciaChuva Tendencia, IReadOnlyList<DateOnly> Meses)? Tendencia(IReadOnlyList<MesSazonal> previsao, DateOnly hoje)
    {
        var proximo = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(1);
        var meses = previsao.Where(m => m.Mes >= proximo).OrderBy(m => m.Mes).Take(Meses).ToList();
        if (meses.Count < Meses) return null;
        var normal = meses.Sum(m => m.Normal);
        if (normal <= 0) return null;
        var razao = meses.Sum(m => m.Anomalia) / normal;
        var tendencia = razao >= Margem ? TendenciaChuva.Acima : razao <= -Margem ? TendenciaChuva.Abaixo : TendenciaChuva.Dentro;
        return (tendencia, [.. meses.Select(m => m.Mes)]);
    }

    /// <summary>A frase e a linha da fonte, ou nulo sem previsão recente (até 40 dias) ou sem tendência.</summary>
    public (string Frase, string Fonte)? Frase(PrevisaoSazonal? previsao, DateOnly hoje)
    {
        if (previsao is null || hoje.DayNumber - previsao.EmitidaEm.DayNumber > 40) return null;
        if (Tendencia(previsao.Meses, hoje) is not var (tendencia, meses)) return null;
        var t = frases.Trimestre;
        var nomes = string.Join(", ", meses.Take(meses.Count - 1).Select(m => Datas.NomeDoMes(m.Month))) + " e " + Datas.NomeDoMes(meses[^1].Month);
        var modelo = tendencia switch { TendenciaChuva.Acima => t.Acima, TendenciaChuva.Abaixo => t.Abaixo, _ => t.Dentro };
        return (Preencher(modelo, ("meses", nomes)), Preencher(t.Fonte, ("data", Datas.PorExtenso(previsao.EmitidaEm, hoje))));
    }
}
