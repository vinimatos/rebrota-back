using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// "Mercado do boi", vários anos: a média de cada mês no estado, a média de cada ano e os meses em que a arroba costumou
/// ficar mais alta e mais baixa (só o que já aconteceu).
/// </summary>
public sealed class MediaDoEstadoTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 21);
    private static readonly FrasesEstadoMercado T = Frases.Padrao.Mercado.Estado;

    /// <summary>Um ano inteiro: <paramref name="base"/> com o desenho do ano (mais caro no fim, mais barato no meio).</summary>
    private static IEnumerable<MediaDoMes> Ano(int ano, decimal @base, decimal[]? desenho = null)
    {
        desenho ??= [1.01m, 1.00m, 0.98m, 0.98m, 0.97m, 0.95m, 0.96m, 0.97m, 0.99m, 1.02m, 1.07m, 1.10m];
        return desenho.Select((fator, i) => new MediaDoMes(ano, i + 1, Math.Round(@base * fator, 2), "Agrolink"));
    }

    [Fact]
    public void AteHoje_SemMesQueNaoChegou_NemRepetido_NaOrdem()
    {
        var meses = ServicoMediaDoEstado.AteHoje(
            [new(2027, 1, 400m, "Agrolink"), new(2026, 12, 392m, "Agrolink"), new(2026, 11, 377m, "Agrolink"), new(2026, 11, 999m, "Outra")], Hoje);
        Assert.Equal([new MediaDoMes(2026, 11, 377m, "Agrolink"), new MediaDoMes(2026, 12, 392m, "Agrolink")], meses);
    }

    [Fact]
    public void Serie_DoPrimeiroAoUltimoMes_OQueFaltaVemSemPreco()
    {
        var serie = ServicoMediaDoEstado.Serie([new(2025, 11, 300m, "Agrolink"), new(2026, 2, 310m, "Agrolink")]);
        Assert.Equal([new MesDaSerie(2025, 11, 300m), new MesDaSerie(2025, 12, null), new MesDaSerie(2026, 1, null), new MesDaSerie(2026, 2, 310m)], serie);
        Assert.Empty(ServicoMediaDoEstado.Serie([]));
    }

    [Fact]
    public void Anos_AMediaDosMesesDeCadaAno_EOAnoQueNaoFechou()
    {
        var anos = ServicoMediaDoEstado.Anos([.. Ano(2025, 300m), new(2026, 1, 310m, "Agrolink"), new(2026, 2, 320m, "Agrolink"), new(2026, 3, 331m, "Agrolink")]);
        Assert.Equal([2025, 2026], anos.Select(a => a.Ano));
        Assert.True(anos[0].Completo);
        Assert.Equal(new MediaDoAno(2026, 320.33m, 3, 3), anos[1]);
        Assert.False(anos[1].Completo);

        Assert.Equal("2025", ServicoMediaDoEstado.Ano(anos[0], T));
        Assert.Equal("2026 (até março)", ServicoMediaDoEstado.Ano(anos[1], T));
    }

    [Fact]
    public void Epoca_OsMesesMaisAltosEMaisBaixos_ComparadosComAMediaDeCadaAno()
    {
        // Um ano caro e dois baratos com o mesmo desenho: o ano caro não puxa a conta para os meses dele
        var epoca = ServicoMediaDoEstado.Epoca([.. Ano(2023, 200m), .. Ano(2024, 210m), .. Ano(2025, 300m)]);
        Assert.Equal([11, 12], epoca!.Altos);
        Assert.Equal([6, 7], epoca.Baixos);
        Assert.Equal("Nesses anos, a arroba costumou ficar mais alta em novembro e dezembro e mais baixa em junho e julho.",
            ServicoMediaDoEstado.Epoca(epoca, T));
    }

    [Fact]
    public void Epoca_DezembroEJaneiro_FicamNaVirada()
    {
        decimal[] desenho = [1.08m, 1.00m, 0.99m, 0.98m, 0.97m, 0.95m, 0.96m, 0.97m, 0.99m, 1.00m, 1.02m, 1.10m];
        var epoca = ServicoMediaDoEstado.Epoca([.. Ano(2023, 200m, desenho), .. Ano(2024, 210m, desenho), .. Ano(2025, 300m, desenho)]);
        Assert.Equal([12, 1], epoca!.Altos);
        Assert.Contains("mais alta em dezembro e janeiro", ServicoMediaDoEstado.Epoca(epoca, T), StringComparison.Ordinal);
    }

    [Fact]
    public void Epoca_SemAnosCompletosBastantes_OuComOPrecoQuaseIgual_NaoDiz()
    {
        // Dois anos completos e um pela metade
        Assert.Null(ServicoMediaDoEstado.Epoca([.. Ano(2024, 210m), .. Ano(2025, 300m), .. Ano(2026, 310m).Take(6)]));

        // Menos de 3% entre o mês mais alto e o mais baixo: o preço quase não muda no ano
        decimal[] quaseIgual = [1.01m, 1.00m, 1.00m, 1.00m, 0.99m, 0.99m, 1.00m, 1.00m, 1.00m, 1.00m, 1.01m, 1.01m];
        Assert.Null(ServicoMediaDoEstado.Epoca([.. Ano(2023, 200m, quaseIgual), .. Ano(2024, 210m, quaseIgual), .. Ano(2025, 300m, quaseIgual)]));
    }

    [Fact]
    public void Frases_TituloRotuloEFonte()
    {
        Assert.Equal("Média da Bahia desde 2017", ServicoMediaDoEstado.Titulo("ba", 2017, T));
        Assert.Equal("Gráfico da arroba do boi gordo, média da Bahia de cada mês, de 2017 a 2026", ServicoMediaDoEstado.GraficoRotulo("BA", 2017, 2026, T));
        Assert.Equal("Médias mensais do estado: Agrolink", ServicoMediaDoEstado.Fonte([.. Ano(2025, 300m)], T));
    }
}
