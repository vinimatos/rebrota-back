using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Relatório de seca (entrega 7): chuva e pasto mês a mês contra os anos anteriores, sem o próprio ano no normal.</summary>
public class RelatorioSecaTestes
{
    private static readonly ServicoRelatorioSeca Servico = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 11, 20);

    /// <summary>Chuva diária de 2019 a hoje: em março, 4 mm por dia (124 mm no mês); em março de 2026, 1 mm por dia (31 mm).</summary>
    private static List<ChuvaDia> Chuva()
    {
        var lista = new List<ChuvaDia>();
        for (var d = new DateOnly(2019, 1, 1); d <= Hoje; d = d.AddDays(1))
            lista.Add(new(d, d.Month != 3 ? 0 : d.Year == 2026 ? 1 : 4));
        return lista;
    }

    [Fact]
    public void Meses_OsDozeCompletos_ChuvaContraAMedianaDosAnosAnteriores()
    {
        var r = Servico.Montar(Chuva(), [], Hoje);

        Assert.Equal((2025, 11, 2026, 10), (r.AnoInicio, r.MesInicio, r.AnoFim, r.MesFim));
        Assert.Equal(12, r.Meses.Count);
        var marco = r.Meses.Single(m => m.Mes == 3);
        Assert.Equal((31.0, 124.0, NivelChuva.MuitoAbaixo), (marco.ChuvaMm!.Value, marco.ChuvaNormalMm!.Value, marco.Chuva));
        // Mês que não chove em nenhum ano: estação seca, não "normal" nem "abaixo"
        Assert.Equal(NivelChuva.EstacaoSeca, r.Meses.Single(m => m.Mes == 8).Chuva);
        Assert.Equal("Em 1 dos 1 meses comparáveis choveu menos que o normal; em 1 deles, menos da metade.", r.Resumo[0]);
    }

    [Theory]
    [InlineData(40, 100, NivelChuva.MuitoAbaixo)]
    [InlineData(70, 100, NivelChuva.Abaixo)]
    [InlineData(115, 100, NivelChuva.Normal)]
    [InlineData(130, 100, NivelChuva.Acima)]
    [InlineData(0, 6, NivelChuva.EstacaoSeca)]
    public void Nivel_PelaRazaoComONormal(double mm, double normal, NivelChuva esperado) =>
        Assert.Equal(esperado, ServicoRelatorioSeca.Nivel(mm, normal));

    [Fact]
    public void MesSemTodosOsDias_FicaSemDado()
    {
        var totais = ServicoRelatorioSeca.TotaisMensais([.. Enumerable.Range(1, 20).Select(d => new ChuvaDia(new(2026, 3, d), 5))]);
        Assert.Empty(totais);
    }

    [Fact]
    public void Pasto_ContraAFaixaSoDosAnosAnteriores()
    {
        // Verde em março: 0,40 a 0,48 de 2019 a 2025; em março de 2026, 0,30 (abaixo de tudo o que já se viu)
        var leituras = Enumerable.Range(2019, 8).Select(ano => new LeituraPonto(new DateOnly(ano, 3, 10), ano == 2026 ? 0.30 : 0.40 + (ano - 2019) * 0.01, 0.1))
            .Concat(Enumerable.Range(2019, 7).Select(ano => new LeituraPonto(new DateOnly(ano, 12, 10), 0.5, 0.1)))
            .Append(new LeituraPonto(new DateOnly(2025, 12, 12), 0.6, 0.1))
            .ToList();

        var r = Servico.Montar(Chuva(), [new AreaDoRelatorio("Área aberta", leituras)], Hoje);

        Assert.Equal(PastoNoMes.MuitoMaisSeco, r.Meses.Single(m => m.Mes == 3).Pastos[0]);
        Assert.Equal(PastoNoMes.SemDado, r.Meses.Single(m => m.Mes == 5).Pastos[0]);
        // Dezembro de 2025 contra 2019–2024 (todos 0,5): 0,55 (mediana do mês) é mais verde
        Assert.Equal(PastoNoMes.MaisVerde, r.Meses.Single(m => m.Mes == 12).Pastos[0]);
        Assert.Contains("Área aberta: o pasto ficou mais seco que o normal em 1 dos 2 meses", r.Resumo[1]);
    }
}
