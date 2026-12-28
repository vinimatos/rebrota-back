using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Chance de faltar comida e água antes da chuva (entrega 8): os invernos conhecidos como cenários.</summary>
public class ChanceDeFaltarTestes
{
    private static readonly ServicoChanceDeFaltar Servico = new(Frases.Padrao);

    /// <summary>
    /// Chuva de setembro de 2018 até <paramref name="ate"/>: em cada inverno, 25 mm no dia em que a chuva pega e 5 mm a
    /// cada 5 dias depois, até abril. 2024/2025 não pega.
    /// </summary>
    private static List<ChuvaDia> Chuva(DateOnly ate)
    {
        DateOnly[] pegou = [new(2018, 11, 20), new(2019, 12, 15), new(2020, 11, 5), new(2022, 1, 10), new(2022, 12, 1), new(2023, 11, 25), new(2025, 12, 20)];
        var mm = new Dictionary<DateOnly, double>();
        foreach (var dia in pegou)
        {
            mm[dia] = 25;
            for (var d = dia.AddDays(5); d <= new DateOnly(dia.Month >= 10 ? dia.Year + 1 : dia.Year, 4, 30); d = d.AddDays(5)) mm[d] = 5;
        }
        var lista = new List<ChuvaDia>();
        for (var d = new DateOnly(2018, 9, 1); d <= ate; d = d.AddDays(1)) lista.Add(new(d, mm.GetValueOrDefault(d)));
        return lista;
    }

    private static AutonomiaDaFazenda Autonomia(DateOnly comidaAcaba, DateOnly? aguaAcaba = null) => new(
        new FonteDaFazenda(TipoFonte.Comida, "Silagem", OrigemDado.Estimativa, null, null, comidaAcaba, comidaAcaba, false, null, null, ""),
        aguaAcaba is { } a ? new FonteDaFazenda(TipoFonte.Agua, "Cisterna", OrigemDado.Estimativa, null, null, a.AddDays(-10), a.AddDays(10), false, null, null, "") : null,
        [], [], []);

    [Fact]
    public void NaSeca_TodosOsInvernosContam()
    {
        var hoje = new DateOnly(2026, 8, 15);

        var c = Assert.Single(ServicoChanceDeFaltar.Calcular(Autonomia(new DateOnly(2026, 12, 5)), Chuva(hoje), EpocaDasChuvas.DoSertao, hoje));

        // Pegou depois de 5 de dezembro: 2019 (15/12), 2021 (10/1), 2025 (20/12) e 2024, que não pegou
        Assert.Equal((4, 8, 2018), (c.Faltou, c.Anos, c.PrimeiroAno));
        Assert.Equal("Silagem acaba por volta de 5 de dezembro. Em 4 dos 8 anos desde 2018, a chuva só pegou depois disso.", Servico.Frase(c, hoje));
    }

    [Fact]
    public void NoMeioDaEpoca_SoOsAnosEmQueAChuvaTambemNaoTinhaPegado()
    {
        var hoje = new DateOnly(2026, 11, 30);

        var chances = ServicoChanceDeFaltar.Calcular(Autonomia(new DateOnly(2026, 12, 15), new DateOnly(2027, 3, 1)), Chuva(hoje), EpocaDasChuvas.DoSertao, hoje);

        // Até 30 de novembro ainda não tinha pegado em 2019, 2021, 2022, 2024 e 2025; depois de 15/12: 2021, 2024 e 2025
        Assert.Equal((3, 5), (chances[0].Faltou, chances[0].Anos));
        // A água (1º de março, no meio da faixa) só faltaria no ano em que não pegou
        Assert.Equal(("Cisterna", 1, 5), (chances[1].Fonte, chances[1].Faltou, chances[1].Anos));
    }

    [Fact]
    public void ComAChuvaDesteAnoJaPegando_OuPoucosInvernos_NaoHaConta()
    {
        var hoje = new DateOnly(2027, 1, 5);
        var chuva = Chuva(hoje);
        // 30 mm em 1º de dezembro e chuva a cada 5 dias depois: a chuva deste inverno já pegou
        for (var d = new DateOnly(2026, 12, 1); d <= hoje; d = d.AddDays(5))
            chuva[chuva.FindIndex(c => c.Data == d)] = new(d, d.Day == 1 && d.Month == 12 ? 30 : 5);
        Assert.Empty(ServicoChanceDeFaltar.Calcular(Autonomia(new DateOnly(2027, 2, 1)), chuva, EpocaDasChuvas.DoSertao, hoje));

        var curta = Chuva(new DateOnly(2020, 8, 1));
        // Só os invernos de 2018 e 2019: menos que o mínimo de 3
        Assert.Empty(ServicoChanceDeFaltar.Calcular(Autonomia(new DateOnly(2020, 12, 1)), curta, EpocaDasChuvas.DoSertao, new DateOnly(2020, 8, 1)));
    }
}
