using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Previsão do pasto na tela (entrega 6): tendência contra a faixa normal do mês alvo, sem número, só o que passou no portão.</summary>
public class PrevisaoPastoTestes
{
    private static readonly ServicoPrevisaoPasto Servico = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 11, 20);
    private static readonly Guid Area = Guid.NewGuid();

    private static FaixaMes Normal(int mes, int anos = 6) =>
        new(Indice.Ndvi, mes, 0.30, 0.35, 0.40, 0.20, 0.55, Enumerable.Range(2019, anos).ToDictionary(a => a, _ => 0.35));

    private static PrevisaoParaGravar Previsao(int horizonte, double p10, double p50, double p90, AlvoModelo alvo = AlvoModelo.Ndvi) =>
        new(Area, new LinhaPrevisao(2, "pasto_lgbm_v1", alvo, "area_aberta", new(2026, 11, 8), horizonte, p10, p50, p90));

    [Theory]
    [InlineData(0.20, 0.24, 0.28, TendenciaPasto.MaisSeco)]
    [InlineData(0.22, 0.28, 0.33, TendenciaPasto.TendeMaisSeco)]
    [InlineData(0.25, 0.35, 0.45, TendenciaPasto.PertoDoNormal)]
    [InlineData(0.37, 0.43, 0.50, TendenciaPasto.TendeMaisVerde)]
    [InlineData(0.42, 0.46, 0.52, TendenciaPasto.MaisVerde)]
    public void Tendencia_PelaFaixaContraONormal(double p10, double p50, double p90, TendenciaPasto esperada) =>
        Assert.Equal(esperada, ServicoPrevisaoPasto.Tendencia(p10, p50, p90, Normal(12)));

    [Fact]
    public void DaArea_UmaLinhaPorPrazo_PeloMesAlvo_SoOVerde()
    {
        var linhas = Servico.DaArea(
            [Previsao(60, 0.20, 0.24, 0.28), Previsao(30, 0.25, 0.35, 0.45), Previsao(30, 0.1, 0.2, 0.3, AlvoModelo.Ndti)],
            [Normal(12), Normal(1)], TipoArea.Pasto, Hoje);

        Assert.Equal([30, 60], linhas.Select(l => l.HorizonteDias));
        Assert.Equal("Em dezembro, o pasto deve ficar perto do normal.", linhas[0].Frase);
        Assert.Equal("Em janeiro de 2027, o pasto deve ficar mais seco que o normal.", linhas[1].Frase);
    }

    [Fact]
    public void DaArea_SemNormalDoMesOuDataJaPassada_FicaDeFora()
    {
        Assert.Empty(Servico.DaArea([Previsao(30, 0.25, 0.35, 0.45)], [Normal(12, anos: 2)], TipoArea.Pasto, Hoje));
        Assert.Empty(Servico.DaArea([Previsao(30, 0.25, 0.35, 0.45)], [Normal(12)], TipoArea.Pasto, new DateOnly(2026, 12, 9)));
        Assert.Equal("Em dezembro, a caatinga deve ficar perto do normal.",
            Assert.Single(Servico.DaArea([Previsao(30, 0.25, 0.35, 0.45)], [Normal(12)], TipoArea.Caatinga, Hoje)).Frase);
    }
}
