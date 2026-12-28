using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class CapimPeloSateliteTestes
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    /// <summary>Um corte com o metro quadrado seco em gramas (gramas × 10 = kg por hectare).</summary>
    private static CorteCapim Corte(DateOnly data, decimal secoG) => new(1, data, 2m, null, false, secoG);

    // Capim seco = 4.000 × verde − 400 (kg por hectare), com um pequeno desvio alternado
    private static readonly (Guid Area, DateOnly Data, double Ndvi)[] Pontos =
    [
        (A, new(2026, 1, 10), 0.30), (A, new(2026, 3, 10), 0.55), (A, new(2026, 6, 10), 0.40),
        (B, new(2026, 1, 12), 0.35), (B, new(2026, 3, 12), 0.60), (B, new(2026, 6, 12), 0.25),
    ];

    private static (List<(Guid, CorteCapim)> Cortes, Dictionary<Guid, List<LeituraPonto>> Leituras) Dados(double desvio = 30)
    {
        var cortes = new List<(Guid, CorteCapim)>();
        var leituras = new Dictionary<Guid, List<LeituraPonto>> { [A] = [], [B] = [] };
        var i = 0;
        foreach (var (area, data, ndvi) in Pontos)
        {
            var kgHa = 4000 * ndvi - 400 + (i++ % 2 == 0 ? desvio : -desvio);
            // Os 10 cortes do dia espalhados pelo pasto (a média é o kgHa)
            for (var k = 0; k < ServicoCapimPeloSatelite.MinimoCortesNoDia; k++)
                cortes.Add((area, Corte(data, (decimal)Math.Round(kgHa / 10 + (k % 2 == 0 ? 5 : -5), 1))));
            leituras[area].Add(new LeituraPonto(data.AddDays(3), ndvi, 0.1));
            // Uma leitura longe do corte não entra no par
            leituras[area].Add(new LeituraPonto(data.AddDays(25), 0.9, 0.1));
        }
        return (cortes, leituras);
    }

    [Fact]
    public void Calibrar_ComCortesBastantes_ARetaDosCortes()
    {
        var (cortes, leituras) = Dados();
        var pares = ServicoCapimPeloSatelite.Pares(cortes, leituras);
        Assert.Equal(6, pares.Count);
        Assert.All(pares, p => Assert.NotEqual(0.9, p.Ndvi));

        var c = ServicoCapimPeloSatelite.Calibrar(pares)!;
        Assert.InRange(c.B, 3800, 4200);
        Assert.InRange(c.A, -500, -300);
        Assert.Equal(6, c.Pares);
        Assert.Equal(2, c.Pastos);
        Assert.True(c.R2 > 0.95);
    }

    [Fact]
    public void Calibrar_PoucosCortesOuRetaFraca_Nada()
    {
        var (cortes, leituras) = Dados();
        Assert.Null(ServicoCapimPeloSatelite.Calibrar(ServicoCapimPeloSatelite.Pares(cortes.Take(50), leituras)));
        // Pasto e dia com menos de 10 cortes não entra (a média não representa o pasto)
        Assert.Equal(5, ServicoCapimPeloSatelite.Pares(cortes.Skip(1), leituras).Count);
        // Cortes sem peso seco não entram
        Assert.Empty(ServicoCapimPeloSatelite.Pares([(A, new CorteCapim(1, new(2026, 1, 10), 2m, null, false))], leituras));
        // Desvio grande: a reta não explica os cortes
        var (ruins, leiturasRuins) = Dados(desvio: 900);
        Assert.Null(ServicoCapimPeloSatelite.Calibrar(ServicoCapimPeloSatelite.Pares(ruins, leiturasRuins)));
    }

    [Fact]
    public void Estimar_LeituraRecenteNaReta_ComAFaixaDoErro()
    {
        var c = new CalibracaoCapim(-400, 4000, 100, 6, 2, 0.9);
        var hoje = new DateOnly(2026, 11, 20);
        var e = ServicoCapimPeloSatelite.Estimar(c, A, [new(hoje.AddDays(-5), 0.5, 0.1), new(hoje.AddDays(-40), 0.7, 0.1)], hoje)!;
        // 1.600 kg/ha; a tarefa tem 3.025 m²
        Assert.Equal(ServicoCapim.KgPorTarefa(1600), e.KgSecoPorTarefa);
        Assert.Equal(ServicoCapim.KgPorTarefa(1500), e.De);
        Assert.Equal(ServicoCapim.KgPorTarefa(1700), e.Ate);
        Assert.Null(ServicoCapimPeloSatelite.Estimar(c, A, [new(hoje.AddDays(-40), 0.7, 0.1)], hoje));
    }

    private static readonly int[] MesesDoInverno = [10, 11, 12, 1, 2, 3, 4, 5, 6];

    /// <summary>Leituras de cada mês de outubro a junho, com o auge do inverno em março.</summary>
    private static List<LeituraPonto> Invernos(params (int Ano, double Auge)[] anos) =>
    [
        .. anos.SelectMany(a => MesesDoInverno.Select(m =>
            new LeituraPonto(new DateOnly(m >= 10 ? a.Ano : a.Ano + 1, m, 15), m == 3 ? a.Auge : a.Auge - 0.2, 0.1))),
    ];

    /// <summary>Chuva igual em todos os invernos (5 mm por dia), de outubro de 2018 a hoje.</summary>
    private static List<ChuvaDia> Chuva(DateOnly ate) =>
        [.. Enumerable.Range(0, ate.DayNumber - new DateOnly(2018, 10, 1).DayNumber).Select(d => new ChuvaDia(new DateOnly(2018, 10, 1).AddDays(d), 5))];

    [Fact]
    public void PerdeForca_AugeCaindoAnoAAno_ComChuvaParecida()
    {
        var hoje = new DateOnly(2026, 11, 1);
        var leituras = Invernos((2019, 0.72), (2020, 0.71), (2021, 0.70), (2022, 0.66), (2023, 0.63), (2024, 0.60), (2025, 0.57));
        var p = ServicoCapimPeloSatelite.PerdeForca(A, "Pasto Grande", leituras, Chuva(hoje), EpocaDasChuvas.DoSertao, hoje)!;

        Assert.Equal(2019, p.DesdeAno);
        Assert.Equal(7, p.Invernos);
        Assert.True(p.ComChuva);
        Assert.Contains("mesmo descontada a chuva", new ServicoCapimPeloSatelite(Frases.Padrao).Ponto(p, hoje).OQueVimos);
        var ponto = new ServicoCapimPeloSatelite(Frases.Padrao).Ponto(p, hoje);
        Assert.Equal(RecursoAtencao.Pasto, ponto.Recurso);
        Assert.Contains("2019", ponto.OQueVimos);
        Assert.DoesNotContain("índice", ponto.OQueVimos, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PerdeForca_QuedaExplicadaPelaChuva_NaoAvisa()
    {
        var hoje = new DateOnly(2026, 11, 1);
        var leituras = Invernos((2019, 0.78), (2020, 0.75), (2021, 0.72), (2022, 0.69), (2023, 0.66), (2024, 0.63));
        // Cada inverno com menos chuva que o anterior, na mesma medida da queda do verde
        var chuva = new List<ChuvaDia>();
        for (var d = new DateOnly(2019, 10, 1); d < hoje; d = d.AddDays(1))
        {
            var inverno = d.Month >= 10 ? d.Year : d.Year - 1;
            chuva.Add(new(d, 8 - (inverno - 2019) * 1.0));
        }
        Assert.Null(ServicoCapimPeloSatelite.PerdeForca(A, "Pasto", leituras, chuva, EpocaDasChuvas.DoSertao, hoje));
    }

    [Fact]
    public void PerdeForca_PoucosInvernosOuEstavel_NaoAvisa()
    {
        var hoje = new DateOnly(2026, 11, 1);
        // Menos de 6 invernos: a série do boletim da Embrapa não fecha
        Assert.Null(ServicoCapimPeloSatelite.PerdeForca(A, "P", Invernos((2021, 0.75), (2022, 0.7), (2023, 0.65), (2024, 0.6), (2025, 0.55)), [], EpocaDasChuvas.DoSertao, hoje));
        Assert.Null(ServicoCapimPeloSatelite.PerdeForca(A, "P", Invernos((2020, 0.70), (2021, 0.71), (2022, 0.69), (2023, 0.70), (2024, 0.71), (2025, 0.70)), [], EpocaDasChuvas.DoSertao, hoje));
    }

    [Fact]
    public void PerdeForca_LimiteDaEmbrapa_QuedaModeradaAvisaEQuedaLeveNao()
    {
        var hoje = new DateOnly(2026, 11, 1);
        (int, double)[] Serie(double porAno) => [.. Enumerable.Range(0, 7).Select(i => (2019 + i, 0.70 + porAno * i))];
        // Queda de 0,003 por ano: degradação leve no boletim (de −0,005 a −0,001), não avisa
        Assert.Null(ServicoCapimPeloSatelite.PerdeForca(A, "P", Invernos(Serie(-0.003)), [], EpocaDasChuvas.DoSertao, hoje));
        // Queda de 0,006 por ano: moderada (abaixo de −0,005), avisa
        var p = ServicoCapimPeloSatelite.PerdeForca(A, "P", Invernos(Serie(-0.006)), [], EpocaDasChuvas.DoSertao, hoje)!;
        Assert.False(p.ComChuva);
        Assert.Equal(7, p.Invernos);
    }
}
