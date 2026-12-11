using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Calor no gado pela previsão (entrega 4): índice de temperatura e umidade e o ponto de atenção.</summary>
public class CalorTestes
{
    private static readonly ServicoCalor Servico = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 11, 20);

    [Theory]
    [InlineData(25, 50, 71.8)]
    [InlineData(35, 40, 82.8)]
    [InlineData(38, 50, 88.7)]
    public void Itu_PelaFormulaDeTemperaturaEUmidade(double temperatura, double umidade, double esperado) =>
        Assert.Equal(esperado, Math.Round(ServicoCalor.Itu(temperatura, umidade), 1));

    private static Previsao Previsao(DateOnly emitida, params (double T, int U)[] dias) =>
        new(emitida, [.. dias.Select((d, i) => new PrevisaoDia(emitida.AddDays(i), 0, null, d.T, d.U))]);

    [Fact]
    public void DiasQuentes_SoOsDaSemanaAcimaDoPerigo()
    {
        // 35 °C com 40% = 82,8 (perigo); 38 °C com 50% = 88,7 (emergência); 30 °C com 30% = 75,2 fica abaixo
        var p = Previsao(Hoje, (30, 30), (35, 40), (38, 50), (30, 30), (30, 30), (30, 30), (30, 30), (38, 50));

        var quentes = ServicoCalor.DiasQuentes(p, Hoje);

        Assert.Equal([Hoje.AddDays(1), Hoje.AddDays(2)], quentes.Select(d => d.Data));
        Assert.Empty(ServicoCalor.DiasQuentes(p with { EmitidaEm = Hoje.AddDays(-3) }, Hoje));
        Assert.Empty(ServicoCalor.DiasQuentes(new Previsao(Hoje, [new PrevisaoDia(Hoje, 0, null)]), Hoje));
    }

    [Fact]
    public void Ponto_DizQuantosDiasEOMaisQuente_SemONumeroDoIndice()
    {
        var quentes = ServicoCalor.DiasQuentes(Previsao(Hoje, (30, 30), (35, 40), (38, 50)), Hoje);

        var ponto = Assert.Single(Servico.Pontos(quentes, Hoje, Hoje));

        Assert.Equal((RecursoAtencao.Calor, 3, OrigemDado.Previsao), (ponto.Recurso, ponto.Gravidade, ponto.Origem));
        Assert.Equal("Calor perigoso para o gado", ponto.Rotulo);
        Assert.Equal("A previsão mostra calor forte para o gado em 2 dos próximos 7 dias; o mais quente é 22 de novembro, com até 38 °C.", ponto.OQueVimos);
        Assert.Empty(Servico.Pontos([], Hoje, Hoje));
    }

    [Fact]
    public void LerOpenMeteo_TrazTemperaturaEUmidade_QuandoVem()
    {
        var dias = ServicoChuva.LerOpenMeteo("""
            {"daily":{"time":["2026-11-20","2026-11-21"],"precipitation_sum":[0,2.4],"temperature_2m_max":[35.46,null],"relative_humidity_2m_min":[38,41]}}
            """);

        Assert.Equal(new PrevisaoDia(new(2026, 11, 20), 0, null, 35.5, 38), dias[0]);
        Assert.Equal(new PrevisaoDia(new(2026, 11, 21), 2.4, null, null, 41), dias[1]);
    }
}
