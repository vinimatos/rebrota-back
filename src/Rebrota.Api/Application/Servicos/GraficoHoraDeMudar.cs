using Rebrota.Api.Application.Dto;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// As coordenadas do gráfico "Quando mudar o lote" (viewBox 326 × 200), como o protótipo desenhava no servidor (porta de
/// <c>Componentes/GraficoHoraDeMudar</c>): a comida é só "mais" ou "menos", sem número no eixo.
/// </summary>
public static class GraficoHoraDeMudar
{
    private const double Esquerda = 30, Direita = 316, Topo = 20, Base = 170;

    public static GraficoHoraDeMudarDto? Montar(HoraDeMudar hora, DateOnly hoje)
    {
        if (hora.Pontos.Count < 2 || hora is not { FaixaBaixa: { } baixa, FaixaAlta: { } alta }) return null;
        var inicio = hora.Pontos[0].Data;
        var fim = new[] { hora.Ate ?? hoje, hoje }.Max().AddDays(10);
        var dias = Math.Max(1, fim.DayNumber - inicio.DayNumber);
        double X(DateOnly d) => Math.Round(Esquerda + (Direita - Esquerda) * (d.DayNumber - inicio.DayNumber) / dias, 1);
        static double Y(double comida) => Math.Round(Base - (Base - Topo) * Math.Clamp(comida, 0, 1), 1);

        var pontos = hora.Pontos.Select(p => new PontoXYDto(X(p.Data), Y(p.Comida))).ToList();
        var linha = string.Join(' ', pontos.Select(p => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{p.X},{p.Y}")));
        SegmentoXYDto? rapido = null, lento = null;
        if (hora is { De: { } de, Ate: { } ate, Agora: { } agora })
        {
            rapido = new(X(agora.Data), Y(agora.Comida), X(de), Y(alta));
            lento = new(X(agora.Data), Y(agora.Comida), X(ate), Y(baixa));
        }
        // Marcas do eixo: o começo de cada mês que cabe (sem encostar umas nas outras) e a faixa de datas em destaque
        var marcas = new List<MarcaDoEixoDto>();
        for (var m = new DateOnly(inicio.Year, inicio.Month, 1).AddMonths(1); m <= fim; m = m.AddMonths(1))
            marcas.Add(new(X(m), $"1 {Datas.MesesCurtos[m.Month - 1]}", false));
        if (hora is { De: { } d1, Ate: { } d2 })
        {
            var meio = (X(d1) + X(d2)) / 2;
            marcas.RemoveAll(m => Math.Abs(m.X - meio) < 40);
            marcas.Add(new(meio, d1.Month == d2.Month
                ? $"{d1.Day} a {d2.Day} {Datas.MesesCurtos[d2.Month - 1]}"
                : $"{d1.Day} {Datas.MesesCurtos[d1.Month - 1]} a {d2.Day} {Datas.MesesCurtos[d2.Month - 1]}", true));
        }
        return new(linha, pontos, Y(alta), Math.Max(4, Y(baixa) - Y(alta)), X(hoje), rapido, lento, marcas);
    }
}
