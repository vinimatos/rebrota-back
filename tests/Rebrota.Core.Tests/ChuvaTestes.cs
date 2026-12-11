using System.Text;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class ChuvaTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ServicoChuva Servico = new(Frases.Padrao);

    private static MemoryStream Arquivo(string texto) => new MemoryStream(Encoding.UTF8.GetBytes(texto));

    // Resposta gravada da Open-Meteo (formato da API, modelo ECMWF: sem chance em alguns dias)
    private const string OpenMeteo = """
        {"latitude":-10.425,"longitude":-39.325,"generationtime_ms":0.1,"utc_offset_seconds":-10800,"timezone":"America/Bahia",
         "daily_units":{"time":"iso8601","precipitation_sum":"mm","precipitation_probability_max":"%"},
         "daily":{"time":["2026-11-17","2026-11-18","2026-11-19","2026-11-20"],
                  "precipitation_sum":[0.0,12.4,null,30.0],
                  "precipitation_probability_max":[5,70,null,null]}}
        """;

    [Fact]
    public void SerieChuva_LeOArquivoDoScript()
    {
        var (dias, fonte) = ServicoChuva.LerSerieChuva(Arquivo("data,mm,fonte\n2024-01-01,0.0,chirps_v3_sat\n2024-01-02,12.5,chirps_v3_sat\n"));

        Assert.Equal("chirps_v3_sat", fonte);
        Assert.Equal([new ChuvaDia(new(2024, 1, 1), 0), new ChuvaDia(new(2024, 1, 2), 12.5)], dias);
    }

    [Theory]
    [InlineData("data,mm,fonte\n2024-01-01,-3,chirps_v3_sat\n")]
    [InlineData("data,mm,fonte\n01/01/2024,3,chirps_v3_sat\n")]
    [InlineData("data,mm,fonte\n2024-01-01,3,inventada\n")]
    [InlineData("data,mm,fonte\n2024-01-01,3,chirps_v3_sat\n2024-01-02,3,chirps_v3_rnl\n")]
    [InlineData("data,mm,fonte\n")]
    public void SerieChuva_ArquivoInvalidoDizOMotivo(string texto)
    {
        Assert.Throws<ArquivoInvalidoException>(() => ServicoChuva.LerSerieChuva(Arquivo(texto)));
    }

    [Fact]
    public void SerieChuva_ReconheceOCabecalho()
    {
        Assert.True(ServicoChuva.EhSerieChuva("﻿data,mm,fonte"));
        Assert.False(ServicoChuva.EhSerieChuva("data,zona,ndvi,ndti"));
    }

    [Fact]
    public void OpenMeteo_LeChuvaEChanceEPulaDiaSemValor()
    {
        var dias = ServicoChuva.LerOpenMeteo(OpenMeteo);

        Assert.Equal(
        [
            new PrevisaoDia(new(2026, 11, 17), 0, 5),
            new PrevisaoDia(new(2026, 11, 18), 12.4, 70),
            new PrevisaoDia(new(2026, 11, 20), 30, null),
        ], dias);
    }

    [Fact]
    public void OpenMeteo_PedidoRecusadoViraErro()
    {
        Assert.Throws<InvalidOperationException>(() => ServicoChuva.LerOpenMeteo("""{"error":true,"reason":"Daily API request limit exceeded."}"""));
    }

    // ------------------------------------------------------------------ pulsos e resposta

    /// <summary>Chuva diária de <paramref name="inicio"/> a <paramref name="fim"/>, com chuva nos dias marcados.</summary>
    private static List<ChuvaDia> Chuva(DateOnly inicio, DateOnly fim, params (DateOnly Dia, double Mm)[] chuvas)
    {
        var porDia = chuvas.ToDictionary(c => c.Dia, c => c.Mm);
        return [.. Enumerable.Range(0, fim.DayNumber - inicio.DayNumber + 1).Select(i => inicio.AddDays(i))
            .Select(d => new ChuvaDia(d, porDia.GetValueOrDefault(d)))];
    }

    [Fact]
    public void Pulsos_ChuvaDepoisDeEstiagemSomaOs15Dias()
    {
        var chuva = Chuva(new(2024, 1, 1), new(2024, 3, 31),
            (new(2024, 1, 20), 10), (new(2024, 1, 25), 15),   // um pulso de 25 mm
            (new(2024, 3, 1), 40));                           // depois de mais de 10 dias secos: outro pulso

        Assert.Equal([(new DateOnly(2024, 1, 20), 25.0), (new DateOnly(2024, 3, 1), 40.0)], ServicoChuva.Pulsos(chuva));
    }

    /// <summary>
    /// Quatro estações: pulsos de 60, 50 e 45 mm que verdejaram em 12 dias e um de 15 mm que não
    /// verdejou. Leitura 10 dias antes de cada pulso e a cada 6 dias depois.
    /// </summary>
    private static (List<ChuvaDia> Chuva, List<LeituraPonto> Leituras) Historico()
    {
        (int Ano, double Mm, bool Verdeja)[] anos = [(2020, 60, true), (2021, 50, true), (2022, 15, false), (2023, 45, true)];
        var chuva = new List<ChuvaDia>();
        var leituras = new List<LeituraPonto>();
        foreach (var (ano, mm, verdeja) in anos)
        {
            var pulso = new DateOnly(ano, 2, 1);
            chuva.AddRange(Chuva(new(ano, 1, 1), new(ano, 4, 30), (pulso, mm)));
            leituras.Add(new LeituraPonto(pulso.AddDays(-10), 0.20, 0.1));
            foreach (var d in new[] { 6, 12, 18, 24 })
                leituras.Add(new LeituraPonto(pulso.AddDays(d), verdeja && d >= 12 ? 0.32 : 0.21, 0.1));
        }
        return (chuva, leituras);
    }

    [Fact]
    public void Aprender_LimiarEDiasDaPropriaArea()
    {
        var (chuva, leituras) = Historico();

        var resposta = ServicoChuva.Aprender(chuva, leituras);

        Assert.Equal(new RespostaAChuva(45, 12, 4, 3), resposta);
        Assert.True(resposta.Aprendida);
    }

    [Fact]
    public void Aprender_PoucosEventosAindaNaoAprende()
    {
        var (chuva, leituras) = Historico();
        var poucos = leituras.Where(l => l.Data.Year <= 2021).ToList();

        Assert.False(ServicoChuva.Aprender(chuva, poucos).Aprendida);
    }

    [Fact]
    public void Aprender_PulsoSemLeituraPertoAntesNaoEntra()
    {
        var (chuva, leituras) = Historico();
        // Sem a leitura de antes do pulso de 2023: ele não pode ser avaliado
        var semAntes = leituras.Where(l => l.Data != new DateOnly(2023, 1, 22)).ToList();

        Assert.Equal(3, ServicoChuva.Aprender(chuva, semAntes).Pulsos);
    }

    // ------------------------------------------------------------------ o que pode vir

    private static readonly RespostaAChuva Aprendida = new(40, 12, 6, 4);
    private static readonly RespostaAChuva NaoAprendida = new(null, null, 1, 0);

    private static Previsao Prevista(params (int Dia, double Mm, int? Chance)[] dias) =>
        new(Hoje, [.. dias.Select(d => new PrevisaoDia(Hoje.AddDays(d.Dia), d.Mm, d.Chance))]);

    [Fact]
    public void OQuePodeVir_ChuvaForteComBoaChance()
    {
        var linha = Servico.OQuePodeVir(Prevista((1, 30, 80), (3, 25, 65)), Aprendida, TipoArea.Pasto, Hoje)!.Value;

        Assert.Equal("Boa chance de chuva forte nos próximos 10 dias (cerca de 55 mm). Se vier, este pasto costuma começar a verdejar cerca de 12 dias depois.", linha.Frase);
        Assert.Equal("Previsão do tempo de 17 de novembro, do centro europeu de meteorologia. É chance, não certeza.", linha.Fonte);
    }

    [Fact]
    public void OQuePodeVir_ChuvaForteSemChanceInformada()
    {
        var linha = Servico.OQuePodeVir(Prevista((1, 50, null)), Aprendida, TipoArea.Caatinga, Hoje)!.Value;

        Assert.StartsWith("A previsão mostra chuva forte", linha.Frase);
        Assert.Contains("esta caatinga costuma começar a verdejar", linha.Frase);
    }

    [Fact]
    public void OQuePodeVir_ChuvaFraca()
    {
        var linha = Servico.OQuePodeVir(Prevista((1, 8, 70), (2, 5, 50)), Aprendida, TipoArea.Pasto, Hoje)!.Value;

        Assert.Equal("A chuva prevista é fraca e não deve bastar para este pasto rebrotar.", linha.Frase);
    }

    [Fact]
    public void OQuePodeVir_ChuvaDepoisDos10DiasNaoContaComoForte()
    {
        var linha = Servico.OQuePodeVir(Prevista((12, 80, 70)), Aprendida, TipoArea.Pasto, Hoje)!.Value;

        Assert.StartsWith("A chuva prevista é fraca", linha.Frase);
    }

    [Fact]
    public void OQuePodeVir_SemChuva()
    {
        var linha = Servico.OQuePodeVir(Prevista([.. Enumerable.Range(0, 15).Select(d => (d, 0.0, (int?)0))]), Aprendida, TipoArea.Pasto, Hoje)!.Value;

        Assert.Equal("Sem chuva prevista para os próximos 15 dias: este pasto deve continuar secando.", linha.Frase);
    }

    [Fact]
    public void OQuePodeVir_AindaAprendendoMostraSoAChuvaPrevista()
    {
        var linha = Servico.OQuePodeVir(Prevista((1, 20.4, 60)), NaoAprendida, TipoArea.Pasto, Hoje)!.Value;

        Assert.Equal("Há chuva prevista nos próximos 10 dias: cerca de 20 mm. Ainda estamos aprendendo quanta chuva faz esta área verdejar.", linha.Frase);
    }

    [Fact]
    public void OQuePodeVir_PrevisaoVelhaOuAusenteNaoMostraNada()
    {
        var velha = new Previsao(Hoje.AddDays(-3), [new PrevisaoDia(Hoje, 50, 90)]);

        Assert.Null(Servico.OQuePodeVir(velha, Aprendida, TipoArea.Pasto, Hoje));
        Assert.Null(Servico.OQuePodeVir(null, Aprendida, TipoArea.Pasto, Hoje));
    }

    // ------------------------------------------------------------------ pluviômetro

    [Theory]
    [InlineData(12.5, 0, null, null)]
    [InlineData(-1.0, 0, "mm", null)]
    [InlineData(501.0, 0, "mm", null)]
    [InlineData(10.0, 1, null, "data")]
    [InlineData(10.0, -400, null, "data")]
    public void Pluviometro_ValidaMmEData(double mm, int dias, string? erroMm, string? erroData)
    {
        var (em, ed) = ServicoChuva.ValidarPluviometro(mm, Hoje.AddDays(dias), Hoje);

        Assert.Equal(erroMm is not null, em is not null);
        Assert.Equal(erroData is not null, ed is not null);
    }

    [Fact]
    public void Resumo_SoAChuvaQueMolhouComAGaroaAParte()
    {
        ChuvaDia[] chuva = [new(new(2026, 10, 25), 20), new(new(2026, 11, 3), 12.5), new(new(2026, 11, 10), 0.4), new(new(2026, 11, 11), 2.2),
            new(new(2026, 11, 12), 8), new(new(2026, 11, 14), 3)];

        var (mes, ultimos30, ultima) = ServicoChuva.Resumo(chuva, Hoje);

        Assert.Equal(20.5, mes);
        Assert.Equal(40.5, ultimos30);
        // A garoa não conta como última chuva
        Assert.Equal(new DateOnly(2026, 11, 12), ultima!.Data);
        Assert.Equal(["Em novembro, as chuvas que molharam o chão somaram 20,5 mm até agora.",
            "Mais 6 mm de garoa em 3 dias (menos de 5 mm no dia), que quase não molha o chão.",
            "Última chuva: 8 mm em 12 de novembro."], Servico.FrasesResumo(chuva, Hoje));
    }

    [Fact]
    public void Resumo_SemChuvaRecente()
    {
        // Dias secos com dado (0 mm) no mês: aí sim dá para dizer que não choveu
        Assert.Equal(["Em novembro ainda não teve chuva que molhasse o chão.", "Nenhuma chuva que molhasse o chão nos últimos 30 dias.",
            "Última chuva: 30 mm em 1 de setembro."],
            Servico.FrasesResumo([new ChuvaDia(new(2026, 9, 1), 30), new ChuvaDia(new(2026, 11, 2), 0), new ChuvaDia(new(2026, 11, 10), 0)], Hoje));
    }

    [Fact]
    public void Resumo_SemDadoNoMes_NaoDizQueNaoChoveu()
    {
        // O satélite chega com semanas de atraso: sem nenhum dia gravado no mês nem nos 30 dias, a tela não afirma seca
        Assert.Equal(["A chuva de novembro ainda não chegou: a do satélite demora umas semanas. Se tem pluviômetro, lance a chuva aqui.",
            "Última chuva: 30 mm em 1 de setembro."], Servico.FrasesResumo([new ChuvaDia(new(2026, 9, 1), 30)], Hoje));
        Assert.False(ServicoChuva.TemDadoNoMes([new ChuvaDia(new(2026, 9, 1), 30)], Hoje));
        Assert.True(ServicoChuva.TemDadoNoMes([new ChuvaDia(new(2026, 11, 3), 0)], Hoje));
    }

    [Fact]
    public void Combinar_MesComPluviometroUsaSoOPluviometro()
    {
        // Outubro: só satélite. Novembro: o produtor lançou dois dias; a garoa do satélite nos outros dias não entra
        ChuvaGravada[] gravadas = [new(new(2026, 10, 5), 15, "chirps_v3_sat"), new(new(2026, 10, 6), 3, "chirps_v3_sat"),
            new(new(2026, 11, 2), 4, "chirps_v3_sat"), new(new(2026, 11, 3), 22, "chirps_v3_sat"), new(new(2026, 11, 3), 18, "pluviometro"),
            new(new(2026, 11, 9), 5, "pluviometro")];

        var serie = ServicoChuva.Combinar(gravadas, Hoje);

        Assert.Equal(18, serie.Sum(d => d.Data.Month == 10 ? d.Mm : 0));
        Assert.Equal(23, serie.Where(d => d.Data.Month == 11).Sum(d => d.Mm));
        // O mês do pluviômetro vira completo até hoje: dia sem lançamento é dia sem chuva
        Assert.Equal(17, serie.Count(d => d.Data.Month == 11));
        Assert.Equal(0, serie.Single(d => d.Data == new DateOnly(2026, 11, 2)).Mm);
    }

    [Fact]
    public void Combinar_DuasVersoesDoSateliteNoMesmoDiaFicaUma()
    {
        ChuvaGravada[] gravadas = [new(new(2026, 10, 5), 15, "chirps_v3_sat"), new(new(2026, 10, 5), 11, "chirps_v3_rnl")];

        Assert.Equal([new ChuvaDia(new(2026, 10, 5), 11)], ServicoChuva.Combinar(gravadas, Hoje));
    }

    [Fact]
    public void Separar_GaroaAbaixoDe5mm()
    {
        var s = ServicoChuva.Separar([new(Hoje, 4.9), new(Hoje, 5), new(Hoje, 0), new(Hoje, 30), new(Hoje, 1)]);

        Assert.Equal(new ChuvaSeparada(35, 5.9, 2, 2), s);
        Assert.Equal(40.9, s.Total, 6);
    }

    [Fact]
    public void Conferir_MostraSatelitePluviometroEOQueVaiParaATela()
    {
        ChuvaGravada[] gravadas = [new(new(2026, 10, 5), 15, "chirps_v3_sat"), new(new(2026, 10, 6), 3, "chirps_v3_sat"),
            new(new(2026, 11, 2), 4, "chirps_v3_sat"), new(new(2026, 11, 3), 22, "chirps_v3_sat"), new(new(2026, 11, 3), 18, "pluviometro")];

        var meses = ServicoChuva.Conferir(gravadas, new(2026, 10, 1), Hoje);

        Assert.Equal([(2026, 11), (2026, 10)], meses.Select(m => (m.Ano, m.Mes)));
        var novembro = meses[0];
        Assert.True(novembro.UsaPluviometro);
        Assert.Equal(26, novembro.Satelite!.Total);
        Assert.Equal(18, novembro.Pluviometro);
        Assert.Equal(new ChuvaSeparada(18, 0, 1, 0), novembro.NaTela);
        Assert.False(meses[1].UsaPluviometro);
        Assert.Equal(new ChuvaSeparada(15, 3, 1, 1), meses[1].NaTela);
    }

    [Fact]
    public void Indicadores_DiasComChuvaEMaiorTrechoSemChuva()
    {
        var inicio = new DateOnly(2026, 3, 1);
        // 1º: 20 mm; 2 a 6: secos (com 3 mm de garoa no dia 4); 7: 8 mm; 8 a 10: secos; dia 11 sem dado; 12 a 13: secos
        var chuva = Enumerable.Range(0, 13).Where(i => i != 10)
            .Select(i => new ChuvaDia(inicio.AddDays(i), i switch { 0 => 20, 3 => 3, 6 => 8, _ => 0 })).ToList();

        var numeros = ServicoChuva.Indicadores(chuva, inicio, new DateOnly(2026, 3, 31));

        Assert.Equal(new ChuvaSeparada(28, 3, 2, 1), numeros.Chuva);
        Assert.Equal((12, 31, false), (numeros.DiasComDado, numeros.DiasNoPeriodo, numeros.Completo));
        Assert.Equal(new Estiagem(new DateOnly(2026, 3, 2), new DateOnly(2026, 3, 6)), numeros.MaiorEstiagem);
        Assert.Equal(5, numeros.MaiorEstiagem!.Dias);
    }

    [Fact]
    public void Indicadores_SemDadoNenhum()
    {
        var numeros = ServicoChuva.Indicadores([], new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        Assert.Equal((0, 31, false, (Estiagem?)null), (numeros.DiasComDado, numeros.DiasNoPeriodo, numeros.Completo, numeros.MaiorEstiagem));
    }

    [Fact]
    public void Acumulados_7_30_90Dias_ComOrigem()
    {
        var hoje = new DateOnly(2026, 11, 20);
        List<ChuvaGravada> gravadas = [
            new(new DateOnly(2026, 11, 18), 12, "pluviometro"),
            new(new DateOnly(2026, 11, 2), 30, "chirps_v3_sat"), // mês com pluviômetro: o satélite não conta
            new(new DateOnly(2026, 10, 25), 20, "chirps_v3_sat"),
            new(new DateOnly(2026, 9, 1), 40, "chirps_v3_sat"),
            new(new DateOnly(2026, 8, 1), 99, "chirps_v3_sat"), // fora dos 90 dias
        ];
        var a = ServicoChuva.Acumulados(gravadas, hoje);
        Assert.Equal([7, 30, 90], a.Select(x => x.Dias));
        Assert.Equal((12.0, OrigemChuva.Pluviometro), (a[0].Mm, a[0].Origem));
        Assert.Equal((32.0, OrigemChuva.Ambos), (a[1].Mm, a[1].Origem));
        Assert.Equal((72.0, OrigemChuva.Ambos), (a[2].Mm, a[2].Origem));
        Assert.Equal(OrigemChuva.SemDado, ServicoChuva.Acumulados([], hoje)[0].Origem);
        Assert.Equal(OrigemChuva.Satelite, ServicoChuva.Acumulados([new(new DateOnly(2026, 10, 25), 20, "chirps_v3_sat")], new DateOnly(2026, 10, 28))[0].Origem);
    }

    [Fact]
    public void Evaporacao_LidaDaOpenMeteo_EMediaDosProximosDias()
    {
        var dias = ServicoChuva.LerOpenMeteo("""
            {"daily":{"time":["2026-11-20","2026-11-21","2026-11-22"],"precipitation_sum":[0,0,2],
             "et0_fao_evapotranspiration":[6.04,null,7.2]}}
            """);
        Assert.Equal([6.0, null, 7.2], dias.Select(d => d.Et0Mm));
        var hoje = new DateOnly(2026, 11, 20);
        var frase = Servico.FraseEvaporacao(new Previsao(hoje, dias), hoje)!;
        // Média dos dias com valor: (6,0 + 7,2) / 2 = 6,6
        Assert.Contains("próximos 2 dias: cerca de 6,6 mm por dia", frase);
        Assert.Null(Servico.FraseEvaporacao(null, hoje));
        Assert.Null(Servico.FraseEvaporacao(new Previsao(hoje, [new PrevisaoDia(hoje, 0, null)]), hoje));
    }
}
