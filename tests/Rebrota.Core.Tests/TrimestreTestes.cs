using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class TrimestreTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly PrevisaoTrimestre Servico = new(Frases.Padrao);

    // Resposta gravada no formato da API sazonal (monthly=precipitation_mean,precipitation_anomaly)
    private const string Json = """
        {"latitude":-11.7,"longitude":-39.7,"monthly_units":{"time":"iso8601","precipitation_mean":"mm","precipitation_anomaly":"mm"},
         "monthly":{"time":["2026-11","2026-12","2027-01","2027-02","2027-03"],
                    "precipitation_mean":[40.0,60.0,50.0,null,70.0],
                    "precipitation_anomaly":[5.0,-20.0,-15.0,-10.0,-5.0]}}
        """;

    private static MesSazonal M(int ano, int mes, double media, double anomalia) => new(new DateOnly(ano, mes, 1), media, anomalia);

    [Fact]
    public void Ler_MesesComMediaEAnomaliaEPulaMesIncompleto()
    {
        Assert.Equal([M(2026, 11, 40, 5), M(2026, 12, 60, -20), M(2027, 1, 50, -15), M(2027, 3, 70, -5)], PrevisaoTrimestre.LerOpenMeteo(Json));
    }

    [Fact]
    public void Ler_PedidoRecusadoViraErro()
    {
        Assert.Throws<InvalidOperationException>(() => PrevisaoTrimestre.LerOpenMeteo("""{"error":true,"reason":"limite"}"""));
    }

    [Theory]
    [InlineData(-30.0, TendenciaChuva.Abaixo)]
    [InlineData(-10.0, TendenciaChuva.Dentro)]
    [InlineData(0.0, TendenciaChuva.Dentro)]
    [InlineData(10.0, TendenciaChuva.Dentro)]
    [InlineData(30.0, TendenciaChuva.Acima)]
    public void Tendencia_PelaAnomaliaSobreONormalDoModelo(double anomaliaPorMes, TendenciaChuva esperada)
    {
        // Normal de 100 por mês: anomalia de 30 = 30% acima
        var meses = new[] { M(2026, 12, 100 + anomaliaPorMes, anomaliaPorMes), M(2027, 1, 100 + anomaliaPorMes, anomaliaPorMes), M(2027, 2, 100 + anomaliaPorMes, anomaliaPorMes) };

        Assert.Equal(esperada, PrevisaoTrimestre.Tendencia(meses, Hoje)!.Value.Tendencia);
    }

    [Fact]
    public void Tendencia_UsaOs3MesesSeguintesAoDeHoje()
    {
        // Novembro (mês de hoje) muito chuvoso não entra; dezembro a fevereiro, bem abaixo
        var meses = new[] { M(2026, 11, 500, 400), M(2026, 12, 50, -50), M(2027, 1, 50, -50), M(2027, 2, 50, -50), M(2027, 3, 300, 200) };

        var (tendencia, usados) = PrevisaoTrimestre.Tendencia(meses, Hoje)!.Value;

        Assert.Equal(TendenciaChuva.Abaixo, tendencia);
        Assert.Equal([new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 1)], usados);
    }

    [Fact]
    public void Tendencia_SemOs3MesesOuEstacaoSemChuvaNaoDizNada()
    {
        Assert.Null(PrevisaoTrimestre.Tendencia([M(2026, 12, 50, 0), M(2027, 1, 50, 0)], Hoje));
        Assert.Null(PrevisaoTrimestre.Tendencia([M(2026, 12, 0, 0), M(2027, 1, 0, 0), M(2027, 2, 0, 0)], Hoje));
    }

    [Fact]
    public void Frase_ComMesesEFonte()
    {
        var previsao = new PrevisaoSazonal(new DateOnly(2026, 11, 10), [M(2026, 12, 70, -30), M(2027, 1, 70, -30), M(2027, 2, 70, -30)]);

        var (frase, fonte) = Servico.Frase(previsao, Hoje)!.Value;

        Assert.Equal("A previsão para os próximos 3 meses (dezembro, janeiro e fevereiro) é de chuva abaixo da média na região.", frase);
        Assert.Equal("Previsão de 10 de novembro, do centro europeu de meteorologia. É tendência para a região, não certeza.", fonte);
    }

    [Fact]
    public void Frase_PrevisaoVelhaOuAusenteNaoMostraNada()
    {
        var velha = new PrevisaoSazonal(Hoje.AddDays(-41), [M(2026, 12, 70, -30), M(2027, 1, 70, -30), M(2027, 2, 70, -30)]);

        Assert.Null(Servico.Frase(velha, Hoje));
        Assert.Null(Servico.Frase(null, Hoje));
    }
}
