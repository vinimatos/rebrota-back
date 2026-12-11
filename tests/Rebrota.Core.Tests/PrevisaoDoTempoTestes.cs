using System.Globalization;
using System.Text.Json;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Previsão do tempo com duas fontes: a do Instituto de Meteorologia da Noruega (MET, a do Yr) e a da Open-Meteo. Hoje é
/// terça, 8 de dezembro de 2026, no fuso da Bahia (3 horas atrás do horário universal).
/// </summary>
public class PrevisaoDoTempoTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly TimeZoneInfo Bahia = TimeZoneInfo.FindSystemTimeZoneById("America/Bahia");
    private static readonly ServicoPrevisaoDoTempo Servico = new(Frases.Padrao);

    // ------------------------------------------------------------------ leitura do MET

    /// <summary>
    /// Uma resposta do MET como a real: de hora em hora por 60 horas a partir das 12h (horário universal) de hoje, depois
    /// de 6 em 6 horas até 9 dias. <paramref name="chuvaDaHora"/> e <paramref name="chuvaDoBloco"/> dão a chuva de cada passo.
    /// </summary>
    private static string RespostaMet(Func<DateTime, double> chuvaDaHora, Func<DateTime, double> chuvaDoBloco, Func<DateTime, double?>? chance = null)
    {
        var inicio = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
        var passos = new List<object>();
        for (var h = inicio; h < inicio.AddDays(9); h = h < inicio.AddHours(60) ? h.AddHours(1) : h.AddHours(6))
        {
            // Temperatura que sobe à tarde (18h universal = 15h na Bahia) e umidade que cai junto
            var tarde = h.Hour == 18;
            var dados = new Dictionary<string, object>
            {
                ["instant"] = new { details = new { air_temperature = tarde ? 34.4 : 24, relative_humidity = tarde ? 38 : 80 } },
            };
            Dictionary<string, object> Detalhes(double mm)
            {
                var d = new Dictionary<string, object> { ["precipitation_amount"] = mm };
                if (chance?.Invoke(h) is { } p) d["probability_of_precipitation"] = p;
                return d;
            }
            if (h < inicio.AddHours(60))
            {
                dados["next_1_hours"] = new { summary = new { symbol_code = "cloudy" }, details = Detalhes(chuvaDaHora(h)) };
                // O bloco de 6 horas também vem nas horas, com a soma delas: não pode contar de novo
                dados["next_6_hours"] = new { details = new { precipitation_amount = 99 } };
            }
            else
            {
                var detalhes = Detalhes(chuvaDoBloco(h));
                detalhes["air_temperature_max"] = tarde ? 35.2 : 25;
                dados["next_6_hours"] = new { summary = new { symbol_code = "rain" }, details = detalhes };
            }
            passos.Add(new { time = h.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), data = dados });
        }
        return JsonSerializer.Serialize(new
        {
            type = "Feature",
            geometry = new { type = "Point", coordinates = new[] { -39.7323, -11.7159, 300 } },
            properties = new { meta = new { updated_at = "2026-12-08T11:30:00Z" }, timeseries = passos },
        });
    }

    [Fact]
    public void LerMetNorway_SomaAChuvaPorDiaNoFusoDaFazenda()
    {
        // 1 mm por hora das 12h às 14h universais (9h às 11h na Bahia) de hoje; um bloco de 6 mm que começa às 0h universais
        // de 11 de dezembro (21h do dia 10 na Bahia): metade fica no dia 10, metade no dia 11
        var json = RespostaMet(
            h => h.Day == 8 && h.Hour is >= 12 and <= 14 ? 1 : 0,
            h => h == new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc) ? 6 : 0);

        var dias = ServicoPrevisaoDoTempo.LerMetNorway(json, Bahia).ToDictionary(d => d.Data);

        Assert.Equal(3, dias[Hoje].Mm);
        Assert.Equal(3, dias[new DateOnly(2026, 12, 10)].Mm);
        Assert.Equal(3, dias[new DateOnly(2026, 12, 11)].Mm);
        // O bloco de 6 horas das horas que já vieram de hora em hora não conta de novo (o 99 é só a soma do MET)
        Assert.All(dias.Values, d => Assert.True(d.Mm < 10));
        // A máxima à tarde e a umidade mínima junto; sem chance, nula
        Assert.Equal(34.4, dias[new DateOnly(2026, 12, 9)].TemperaturaMax);
        Assert.Equal(35.2, dias[new DateOnly(2026, 12, 13)].TemperaturaMax);
        Assert.Equal(38, dias[new DateOnly(2026, 12, 9)].UmidadeMin);
        Assert.Null(dias[Hoje].Chance);
        Assert.Null(dias[Hoje].Et0Mm);
    }

    [Fact]
    public void LerMetNorway_HojeComOQueFalta_EOUltimoDiaCortadoFicaDeFora()
    {
        var dias = ServicoPrevisaoDoTempo.LerMetNorway(RespostaMet(_ => 0, _ => 0), Bahia);

        // Começa hoje às 9h na Bahia (hoje entra com o que falta dele); termina no dia 17 às 9h, cortado: fica de fora
        Assert.Equal(Hoje, dias[0].Data);
        Assert.Equal(new DateOnly(2026, 12, 16), dias[^1].Data);
        Assert.Equal(9, dias.Count);
    }

    [Fact]
    public void LerMetNorway_ChanceQuandoOMetManda()
    {
        var json = RespostaMet(h => h.Day == 9 && h.Hour == 18 ? 4 : 0, _ => 0, h => h.Day == 9 && h.Hour == 18 ? 72.6 : 5);

        var dia = ServicoPrevisaoDoTempo.LerMetNorway(json, Bahia).Single(d => d.Data == new DateOnly(2026, 12, 9));

        Assert.Equal((4, 73), (dia.Mm, dia.Chance));
    }

    // ------------------------------------------------------------------ quanto cada uma acerta

    private static PrevistoEChovido Par(FontePrevisao f, int dia, double previsto, double chovido) =>
        new(f, new DateOnly(2026, 11, 1).AddDays(dia), previsto, chovido);

    [Fact]
    public void Acerto_SoNosDiasQueAsDuasPreveram()
    {
        var pares = new List<PrevistoEChovido>
        {
            // Dia 0: o MET disse chuva forte e choveu; a Open-Meteo disse seco
            Par(FontePrevisao.MetNorway, 0, 12, 20), Par(FontePrevisao.OpenMeteoEcmwf, 0, 1, 20),
            // Dia 1: as duas disseram seco e não choveu
            Par(FontePrevisao.MetNorway, 1, 0, 0), Par(FontePrevisao.OpenMeteoEcmwf, 1, 2, 0),
            // Dia 2: só a Open-Meteo tem (o MET ainda não era buscado): não entra
            Par(FontePrevisao.OpenMeteoEcmwf, 2, 30, 0),
        };

        var acertos = ServicoPrevisaoDoTempo.Acerto(pares).ToDictionary(a => a.Fonte);

        Assert.Equal((2, 2, 4.0), (acertos[FontePrevisao.MetNorway].Dias, acertos[FontePrevisao.MetNorway].Acertos, acertos[FontePrevisao.MetNorway].ErroMedioMm));
        Assert.Equal((2, 1, 10.5), (acertos[FontePrevisao.OpenMeteoEcmwf].Dias, acertos[FontePrevisao.OpenMeteoEcmwf].Acertos,
            acertos[FontePrevisao.OpenMeteoEcmwf].ErroMedioMm));
    }

    [Fact]
    public void Conferir_ComAChuvaQueOProdutorVe()
    {
        // Novembro com pluviômetro: dia sem lançamento é dia sem chuva (vale só o pluviômetro, como na tela)
        var chuva = new[]
        {
            new ChuvaGravada(new DateOnly(2026, 11, 3), 15, ServicoChuva.FontePluviometro),
            new ChuvaGravada(new DateOnly(2026, 11, 4), 40, "chirps_v3_sat"),
        };
        var previstos = new[]
        {
            (FontePrevisao.MetNorway, new DateOnly(2026, 11, 3), 10.0),
            (FontePrevisao.MetNorway, new DateOnly(2026, 11, 4), 2.0),
            (FontePrevisao.MetNorway, Hoje, 5.0),
        };

        var pares = ServicoPrevisaoDoTempo.Conferir(previstos, chuva, Hoje);

        Assert.Equal([(new DateOnly(2026, 11, 3), 15.0), (new DateOnly(2026, 11, 4), 0.0)], pares.Select(p => (p.Data, p.Chovido)));
    }

    [Fact]
    public void Escolher_AntesDeDarParaComparar_AMaisDetalhada()
    {
        var poucos = new[] { new AcertoDaFonte(FontePrevisao.MetNorway, 10, 5, 8), new AcertoDaFonte(FontePrevisao.OpenMeteoEcmwf, 10, 10, 1) };

        Assert.Equal((FontePrevisao.MetNorway, false), ServicoPrevisaoDoTempo.Escolher([FontePrevisao.OpenMeteoEcmwf, FontePrevisao.MetNorway], poucos));
        // Uma fonte só: ela
        Assert.Equal((FontePrevisao.OpenMeteoEcmwf, false), ServicoPrevisaoDoTempo.Escolher([FontePrevisao.OpenMeteoEcmwf], poucos));
    }

    [Fact]
    public void Escolher_PelaQueMaisAcertou()
    {
        var acertos = new[] { new AcertoDaFonte(FontePrevisao.MetNorway, 30, 18, 4), new AcertoDaFonte(FontePrevisao.OpenMeteoEcmwf, 30, 24, 5) };

        Assert.Equal((FontePrevisao.OpenMeteoEcmwf, true), ServicoPrevisaoDoTempo.Escolher([FontePrevisao.MetNorway, FontePrevisao.OpenMeteoEcmwf], acertos));
    }

    [Theory]
    [InlineData(3.0, 3.5, FontePrevisao.MetNorway)]
    [InlineData(5.0, 2.0, FontePrevisao.OpenMeteoEcmwf)]
    public void Escolher_EmpateNoAcerto_OMenorErro(double erroMet, double erroOpen, FontePrevisao esperada)
    {
        var acertos = new[] { new AcertoDaFonte(FontePrevisao.MetNorway, 30, 24, erroMet), new AcertoDaFonte(FontePrevisao.OpenMeteoEcmwf, 30, 25, erroOpen) };

        Assert.Equal((esperada, true), ServicoPrevisaoDoTempo.Escolher([FontePrevisao.MetNorway, FontePrevisao.OpenMeteoEcmwf], acertos));
    }

    // ------------------------------------------------------------------ a previsão que o app usa

    private static PrevisaoDaFonte Met(DateOnly emitida, Func<int, double>? mm = null, int dias = 9) =>
        new(FontePrevisao.MetNorway, emitida, DateTimeOffset.UnixEpoch,
            [.. Enumerable.Range(0, dias).Select(i => new PrevisaoDia(emitida.AddDays(i), mm?.Invoke(i) ?? 0, null, 33))]);

    private static PrevisaoDaFonte OpenMeteo(DateOnly emitida, Func<int, double>? mm = null) =>
        new(FontePrevisao.OpenMeteoEcmwf, emitida, DateTimeOffset.UnixEpoch,
            [.. Enumerable.Range(0, 16).Select(i => new PrevisaoDia(emitida.AddDays(i), mm?.Invoke(i) ?? 0, 40, 31, 45, 6.2))]);

    [Fact]
    public void Combinar_PrimeirosDiasDaEscolhida_DepoisAOutra()
    {
        var c = ServicoPrevisaoDoTempo.Combinar([OpenMeteo(Hoje, _ => 1), Met(Hoje, _ => 7)], [])!;

        Assert.Equal(FontePrevisao.MetNorway, c.Perto.Fonte);
        Assert.Equal(16, c.Previsao.Dias.Count);
        Assert.Equal(new DateOnly(2026, 12, 16), c.PertoAte);
        Assert.All(c.Previsao.Dias.Take(9), d => Assert.Equal(7, d.Mm));
        Assert.All(c.Previsao.Dias.Skip(9), d => Assert.Equal(1, d.Mm));
        // No dia do MET: a temperatura dele; a evaporação, que ele não tem, da Open-Meteo; a chance não se mistura
        Assert.Equal((33.0, 6.2, (int?)null, 45), (c.Previsao.Dias[0].TemperaturaMax!.Value, c.Previsao.Dias[0].Et0Mm!.Value, c.Previsao.Dias[0].Chance,
            c.Previsao.Dias[0].UmidadeMin!.Value));
        Assert.Equal([FontePrevisao.MetNorway, FontePrevisao.OpenMeteoEcmwf], c.Previsao.Fontes);
    }

    [Fact]
    public void Combinar_FonteQueParouDeChegar_FicaDeFora()
    {
        var c = ServicoPrevisaoDoTempo.Combinar([OpenMeteo(Hoje), Met(Hoje.AddDays(-3), _ => 50)], [])!;

        Assert.Equal(FontePrevisao.OpenMeteoEcmwf, c.Perto.Fonte);
        Assert.Null(c.Outra);
        Assert.Null(c.PertoAte);
        Assert.Equal([FontePrevisao.OpenMeteoEcmwf], c.Previsao.Fontes);
        Assert.Null(Servico.ComoEscolhe(c));
    }

    [Fact]
    public void Combinar_SemNada_Nula() => Assert.Null(ServicoPrevisaoDoTempo.Combinar([], []));

    [Fact]
    public void NaoBatem_UmaVeChuvaEAOutraQuaseNada()
    {
        // O MET vê 5 mm por dia na semana (35 mm); a Open-Meteo, 0,5 (cerca de 4 mm)
        var c = ServicoPrevisaoDoTempo.Combinar([OpenMeteo(Hoje, _ => 0.5), Met(Hoje, _ => 5)], [])!;

        Assert.Equal((35.0, 4.0), ServicoPrevisaoDoTempo.NaoBatem(c, Hoje));
        Assert.Equal("Nesta semana as duas previsões não batem: a previsão da Noruega (Yr) vê cerca de 35 mm de chuva e a previsão do centro europeu, 4 mm. "
                     + "Chuva assim ainda é incerta: confira de novo amanhã antes de contar com ela.", Servico.FraseNaoBatem(c, Hoje));
    }

    [Theory]
    [InlineData(2, 1)]   // 14 mm × 7 mm: a menor passa de um terço
    [InlineData(1, 0)]   // 7 mm × 0: pouca chuva, não vale o aviso
    public void NaoBatem_Batem(double mmMet, double mmOpen)
    {
        var c = ServicoPrevisaoDoTempo.Combinar([OpenMeteo(Hoje, _ => mmOpen), Met(Hoje, _ => mmMet)], [])!;

        Assert.Null(ServicoPrevisaoDoTempo.NaoBatem(c, Hoje));
        Assert.Null(Servico.FraseNaoBatem(c, Hoje));
    }

    // ------------------------------------------------------------------ frases

    [Fact]
    public void ProximosDias_EmTexto()
    {
        var previsao = new Previsao(Hoje, [
            new PrevisaoDia(Hoje.AddDays(-1), 9, null),
            new PrevisaoDia(Hoje, 0.2, 10, 33.6),
            new PrevisaoDia(Hoje.AddDays(1), 3, 40),
            new PrevisaoDia(Hoje.AddDays(2), 12.4, 70, 29.5),
        ]);

        var dias = Servico.ProximosDias(previsao, Hoje);

        Assert.Equal(["Hoje", "Amanhã", "Quinta, 10 de dezembro"], dias.Select(d => d.Dia));
        Assert.Equal(["Sem chuva", "Garoa, 3 mm", "12 mm de chuva"], dias.Select(d => d.Chuva));
        Assert.Equal([false, false, true], dias.Select(d => d.Molha));
        // Sem chuva, a chance não aparece
        Assert.Equal([null, "chance de 40%", "chance de 70%"], dias.Select(d => d.Chance));
        Assert.Equal(["até 34 °C", null, "até 30 °C"], dias.Select(d => d.Calor));
    }

    [Fact]
    public void Fontes_ComoEscolhe_ECreditos()
    {
        var c = ServicoPrevisaoDoTempo.Combinar([OpenMeteo(Hoje), Met(Hoje)],
            [new AcertoDaFonte(FontePrevisao.MetNorway, 8, 6, 3), new AcertoDaFonte(FontePrevisao.OpenMeteoEcmwf, 8, 5, 4)])!;

        Assert.Equal("Até 16 de dezembro, previsão da Noruega (Yr), mais detalhada; depois, previsão do centro europeu.", Servico.Fontes(c, Hoje));
        Assert.EndsWith("Até agora: 8 dias.", Servico.ComoEscolhe(c));
        Assert.StartsWith("Dados do Instituto de Meteorologia da Noruega (MET Norway)", Servico.Creditos(c));
        Assert.Contains("Open-Meteo", Servico.Creditos(c));
        Assert.Equal("da Noruega (Yr) e do centro europeu", ServicoPrevisaoDoTempo.Quem(Frases.Padrao.PrevisaoDoTempo, c.Previsao));

        var pelaOpen = ServicoPrevisaoDoTempo.Combinar([OpenMeteo(Hoje), Met(Hoje)],
            [new AcertoDaFonte(FontePrevisao.MetNorway, 40, 20, 6), new AcertoDaFonte(FontePrevisao.OpenMeteoEcmwf, 40, 33, 4)])!;
        Assert.Equal("Nos primeiros dias vale a previsão do centro europeu, a que mais acertou aqui: nos últimos 40 dias com chuva medida, "
                     + "acertou se ia molhar o chão em 8 de cada 10.", Servico.ComoEscolhe(pelaOpen));
        // A Open-Meteo vai até 16 dias: os dias dela já cobrem tudo, o MET só completa o que falta (nada)
        Assert.Equal("Dias da previsão do centro europeu.", Servico.Fontes(pelaOpen, Hoje));
    }

    [Fact]
    public void Semana_DeDomingoASabado()
    {
        var nomes = Enumerable.Range(0, 7).Select(i => Servico.Semana(new DateOnly(2026, 12, 6).AddDays(i)));

        Assert.Equal("Domingo Segunda Terça Quarta Quinta Sexta Sábado", string.Join(' ', nomes));
        Assert.Equal(7, Frases.Padrao.PrevisaoDoTempo.Semana.Length);
    }
}
