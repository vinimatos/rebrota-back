using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using static Rebrota.Core.Servicos.CapimParaPlantar;
using static Rebrota.Core.Servicos.ComoCombina;

namespace Rebrota.Core.Tests;

/// <summary>Que capim combina com a terra: água empoçada e chuva tiram da lista, e o que não se sabe nunca vira "combina" calado.</summary>
public sealed class CapimPorTerraTestes
{
    private static readonly ServicoCapimPorTerra Servico = new(Frases.Padrao);
    private static readonly FrasesCapimPorTerra Textos = Frases.Padrao.CapimPorTerra;
    private static readonly DateOnly Hoje = new(2026, 12, 28);

    /// <summary>Terra boa de drenar, funda e sem pedra: o que muda em cada teste é um ponto só.</summary>
    private static readonly RespostasDoSolo Drenada = new(TipoDeTerra.Misturada, QuantaPedra.QuaseNada, false, false, null, null, null);

    private static CapinsDaTerra Avaliar(RespostasDoSolo r, double? mm = 900, params ExameSolo[] exames) =>
        Servico.Avaliar(r, mm is { } v ? new(v, 2018, 2025) : null, exames)!;

    private static ComoCombina Como(CapinsDaTerra t, CapimParaPlantar capim) => Assert.Single(t.Capins, c => c.Capim == capim).Como;
    private static string Motivo(CapinsDaTerra t, CapimParaPlantar capim) => Assert.Single(t.Capins, c => c.Capim == capim).Motivo;

    private static ExameSolo Exame(long id, DateOnly data, decimal? ph = null, MeioDoPh em = MeioDoPh.Agua, decimal? aluminio = null) =>
        new(id, data, null, new(Ph: ph, PhMedidoEm: ph is null ? null : em, Aluminio: aluminio,
            AluminioUnidade: aluminio is null ? null : UnidadeDoLaudo.CmolcPorLitro), null, null, []);

    [Fact]
    public void ArquivoDeFrases_PreencheTodas()
    {
        var vazias = typeof(FrasesCapimPorTerra).GetProperties().Where(p => string.IsNullOrWhiteSpace((string)p.GetValue(Textos)!));
        Assert.Empty(vazias.Select(p => p.Name));
    }

    [Fact]
    public void TerraDrenada_CombinaComOsRusticos_EOsExigentesPedemCuidado()
    {
        var t = Avaliar(Drenada);
        Assert.Equal("Combina: Buffel, Corrente e Andropogon.", t.Resumo);
        Assert.Equal([ComCuidado, ComCuidado, ComCuidado], [Como(t, Massai), Como(t, PiataPaiaguas), Como(t, Marandu)]);
        // Com 800 mm ou mais as fontes concordam: só o adubo pesa
        Assert.Equal(Textos.MassaiAdubo, Motivo(t, Massai));
        // A humidícola é para baixada: em terra que não empoça nem aparece
        Assert.DoesNotContain(t.Capins, c => c.Capim == Humidicola);
        // Do que combina ao que não combina
        Assert.Equal(t.Capins.Select(c => c.Como).Order(), t.Capins.Select(c => c.Como));
    }

    [Fact]
    public void Empoca_TiraOsQueNaoAguentam_ENadaCombinaSemRessalva()
    {
        var t = Avaliar(Drenada with { Empoca = true });
        Assert.Equal([NaoCombina, NaoCombina, NaoCombina], [Como(t, Buffel), Como(t, Andropogon), Como(t, Marandu)]);
        Assert.Equal([ComCuidado, ComCuidado, ComCuidado], [Como(t, Corrente), Como(t, Humidicola), Como(t, Massai)]);
        Assert.Equal(Textos.ResumoNenhum, t.Resumo);
        // No "não combina" só vai o motivo que decide
        Assert.Equal(Textos.AguentaMalAgua, Motivo(t, Marandu));
    }

    [Fact]
    public void SemSaberSeEmpoca_NaoDizQueCombina()
    {
        var t = Avaliar(Drenada with { Empoca = null });
        Assert.DoesNotContain(t.Capins, c => c.Como == Combina);
        Assert.Equal($"{Textos.NaoAguentaAgua} {Textos.VejaSeEmpoca}", Motivo(t, Buffel));
        Assert.Contains("Para acertar melhor, conte também se empoça água.", t.Avisos);
    }

    [Fact]
    public void Cascalho_CombinaComBuffelEAndropogon_SeATerraNaoForRasa()
    {
        var pedra = Drenada with { Pedra = QuantaPedra.Muita };
        var t = Avaliar(pedra);
        Assert.Equal("Combina: Buffel e Andropogon.", t.Resumo);
        Assert.Equal($"{Textos.BomBuffel} {Textos.BomBuffelPedra}", Motivo(t, Buffel));
        Assert.Contains(Textos.SemPesquisaPedra, Motivo(t, Corrente));
        // Cascalho em lugar seco: o andropógon volta para "com cuidado"
        Assert.Equal("Combina: Buffel.", Avaliar(pedra, 480).Resumo);

        // Pedra costuma vir com terra rasa: sem saber, ninguém fica sem ressalva
        var semSaber = Avaliar(pedra with { Rasa = null });
        Assert.Equal(Textos.ResumoNenhum, semSaber.Resumo);
        Assert.Equal([Textos.PedraVejaSeRasa, Textos.PedraVejaSeRasa], [Motivo(semSaber, Buffel), Motivo(semSaber, Andropogon)]);
    }

    [Fact]
    public void Rasa_NenhumCombina_NemComPedra()
    {
        foreach (var quanta in new QuantaPedra?[] { QuantaPedra.QuaseNada, QuantaPedra.Muita, null })
        {
            var t = Avaliar(Drenada with { Rasa = true, Pedra = quanta });
            Assert.DoesNotContain(t.Capins, c => c.Como == Combina);
            Assert.Equal(Textos.BuffelRasa, Motivo(t, Buffel));
            Assert.Equal(Textos.SemPesquisaRasa, Motivo(t, Andropogon));
            Assert.Equal(quanta == QuantaPedra.Muita ? Textos.SemPesquisaPedraRasa : Textos.SemPesquisaRasa, Motivo(t, Corrente));
            Assert.Contains(Textos.RasaComMata, t.Avisos);
        }
    }

    [Theory]
    // Abaixo do limite com folga: não combina. Perto dele: cuidado, porque a chuva é estimativa
    [InlineData(449, NaoCombina, "Pede 500 mm de chuva por ano ou mais, e aqui chove menos.")]
    [InlineData(450, ComCuidado, "e aqui chove perto disso")]
    [InlineData(549, ComCuidado, "e aqui chove perto disso")]
    [InlineData(550, ComCuidado, "Um guia da Embrapa pede 800 mm")]
    [InlineData(799, ComCuidado, "Um guia da Embrapa pede 800 mm")]
    public void Exigentes_PelaChuva(double mm, ComoCombina como, string trecho)
    {
        var t = Avaliar(Drenada, mm);
        foreach (var capim in new[] { Massai, PiataPaiaguas, Marandu })
        {
            Assert.Equal(como, Como(t, capim));
            Assert.Contains(trecho, Motivo(t, capim));
        }
    }

    [Fact]
    public void Chuva_DosRusticos()
    {
        // Sertão seco: só o buffel fica sem ressalva
        Assert.Equal("Combina: Buffel.", Avaliar(Drenada, 480).Resumo);
        // Entre 500 e 800 o andropógon segue com ressalva
        var t = Avaliar(Drenada, 665);
        Assert.Equal("Combina: Buffel e Corrente.", t.Resumo);
        Assert.Contains("800 mm", Motivo(t, Andropogon));
        Assert.Equal(ComCuidado, Como(Avaliar(Drenada, 340), Buffel));
        Assert.Equal(Combina, Como(Avaliar(Drenada, 1100), Buffel));
        Assert.Equal(ComCuidado, Como(Avaliar(Drenada, 1101), Buffel));
    }

    [Fact]
    public void SemChuvaDaFazenda_DizQueNaoSabe()
    {
        var t = Avaliar(Drenada, null);
        Assert.Contains(Textos.SemChuva, t.Avisos);
        Assert.Equal(ComCuidado, Como(t, Andropogon));
        Assert.Contains("Pede 500 mm de chuva por ano ou mais.", Motivo(t, Massai));
        Assert.Contains("Conta feita com a chuva daí: em média 670 mm por ano, de 2018 a 2025.", Avaliar(Drenada, 665.4).Avisos);
    }

    [Fact]
    public void ExameComAcidez_PesaSoNoBuffel()
    {
        var hoje = new DateOnly(2026, 6, 1);
        foreach (var exame in new[] { Exame(1, hoje, ph: 5.4m), Exame(1, hoje, aluminio: 0.3m), Exame(1, hoje, ph: 6m, aluminio: 0.3m) })
        {
            var t = Avaliar(Drenada, 900, exame);
            Assert.Equal((ComCuidado, Textos.TerraAcida), (Como(t, Buffel), Motivo(t, Buffel)));
            Assert.Equal([Combina, Combina], [Como(t, Corrente), Como(t, Andropogon)]);
        }
        // pH bom, alumínio zero e pH em cloreto (outra régua) não acusam nada
        foreach (var exame in new[] { Exame(1, hoje, ph: 5.5m), Exame(1, hoje, aluminio: 0m), Exame(1, hoje, ph: 4.8m, em: MeioDoPh.Cloreto) })
            Assert.Equal(Combina, Como(Avaliar(Drenada, 900, exame), Buffel));
    }

    [Fact]
    public void Exame_ValeOMaisNovoQueTrazONumero()
    {
        var velhoAcido = Exame(1, new(2020, 1, 1), ph: 4.9m);
        Assert.Equal(Combina, Como(Avaliar(Drenada, 900, velhoAcido, Exame(2, new(2026, 1, 1), ph: 6.2m)), Buffel));
        // O mais novo sem pH nem alumínio não esconde o que o anterior mostrou
        Assert.Equal(ComCuidado, Como(Avaliar(Drenada, 900, velhoAcido, Exame(3, new(2026, 1, 1))), Buffel));
    }

    [Fact]
    public void SoNaoSei_NaoMostraNada()
    {
        Assert.Null(Servico.Avaliar(new(null, null, null, null, true, CapimDoPasto.Buffel, null), new(900, 2018, 2025), []));
        var t = Avaliar(new(null, null, null, false, null, null, null));
        Assert.Contains("Para acertar melhor, conte também se é areia ou barro, se tem pedra e se a terra é rasa.", t.Avisos);
    }

    [Theory]
    [InlineData(TipoArea.Pasto, false, true)]
    [InlineData(TipoArea.Piquete, false, true)]
    [InlineData(TipoArea.Pasto, true, false)]
    [InlineData(TipoArea.Piquete, true, false)]
    [InlineData(TipoArea.Caatinga, false, false)]
    [InlineData(TipoArea.Represa, false, false)]
    public void NuncaEmMataNemEmReservaLegal(TipoArea tipo, bool reserva, bool serve) => Assert.Equal(serve, ServicoCapimPorTerra.ServePara(tipo, reserva));

    [Fact]
    public void MediaDoAno_SoAnoFechadoECompleto()
    {
        static IEnumerable<ChuvaDia> Ano(int ano, double mm) => Enumerable.Range(0, DateTime.IsLeapYear(ano) ? 366 : 365)
            .Select(i => new ChuvaDia(new DateOnly(ano, 1, 1).AddDays(i), i == 0 ? mm - 2 : i == 1 ? 2 : 0));
        List<ChuvaDia> chuva = [.. Ano(2022, 600), .. Ano(2023, 700), .. Ano(2024, 800), .. Ano(2025, 9999).Skip(5), .. Ano(2026, 9999)];
        // 2025 está com dias faltando e 2026 ainda não fechou; a garoa entra no total
        Assert.Equal(new ChuvaMediaDoAno(700, 2022, 2024), ServicoChuva.MediaDoAno(chuva, Hoje));
        Assert.Null(ServicoChuva.MediaDoAno(chuva.Where(c => c.Data.Year != 2023), Hoje));
        Assert.Null(ServicoChuva.MediaDoAno([], Hoje));
    }
}
