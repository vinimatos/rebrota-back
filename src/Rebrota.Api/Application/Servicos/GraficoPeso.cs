using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Dados do gráfico do peso (uma linha por lote) para o Chart.js, embutidos na página. O eixo de baixo
/// usa as datas por extenso ("8 de novembro"), o de lado o peso em kg.
/// </summary>
public static class GraficoPeso
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Nulo quando nenhum lote tem duas pesagens (uma linha precisa de dois pontos).</summary>
    public static string? Montar(IEnumerable<(string Nome, IReadOnlyList<Pesagem> Pesagens)> lotes, DateOnly hoje)
    {
        var series = lotes.Where(l => l.Pesagens.Count >= 2).ToList();
        if (series.Count == 0) return null;
        var datas = series.SelectMany(s => s.Pesagens.Select(p => p.Data)).Distinct().Order().ToList();
        return JsonSerializer.Serialize(new
        {
            series = series.Select(s => new
            {
                nome = s.Nome,
                pontos = s.Pesagens.OrderBy(p => p.Data).Select(p => new { x = p.Data.DayNumber, y = p.PesoMedioKg }),
            }),
            rotulos = datas.ToDictionary(d => d.DayNumber.ToString(System.Globalization.CultureInfo.InvariantCulture), d => Datas.PorExtenso(d, hoje)),
        }, Json);
    }
}
