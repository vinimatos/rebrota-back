using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// A época das chuvas de cada fazenda, com a chuva de verdade de 12 municípios: CHIRPS v3 mensal (a fonte do app), de
/// setembro de 2017 a agosto de 2025, uma linha por ano. O esperado bate com os estudos de docs/estudo-epoca-das-chuvas.md.
/// </summary>
public sealed class EpocaDasChuvasTestes
{
    private static readonly DateOnly Hoje = new(2025, 11, 20);

    private static readonly Dictionary<string, int[]> Mensal = new()
    {
        ["Ipirá"] =
        [
            36, 7, 30, 60, 23, 55, 148, 52, 51, 55, 25, 32,
            20, 6, 23, 123, 21, 36, 183, 48, 63, 52, 59, 47,
            29, 8, 34, 14, 112, 37, 133, 85, 66, 94, 68, 49,
            38, 56, 133, 1, 32, 40, 16, 112, 26, 43, 40, 29,
            12, 39, 174, 170, 78, 28, 76, 82, 56, 47, 53, 48,
            23, 10, 168, 109, 23, 42, 80, 36, 59, 43, 40, 33,
            24, 6, 6, 46, 157, 117, 62, 64, 47, 60, 33, 48,
            20, 22, 19, 11, 152, 33, 18, 32, 71, 80, 35, 36,
        ],
        ["Irecê"] =
        [
            4, 3, 94, 46, 33, 99, 120, 5, 0, 0, 0, 0,
            3, 19, 17, 173, 26, 92, 101, 68, 0, 0, 0, 0,
            4, 33, 20, 24, 154, 63, 252, 64, 16, 0, 0, 0,
            4, 89, 229, 9, 10, 157, 15, 34, 5, 2, 1, 0,
            3, 67, 207, 333, 128, 51, 82, 33, 3, 0, 0, 0,
            5, 14, 270, 163, 84, 19, 48, 21, 27, 0, 0, 0,
            4, 9, 30, 45, 182, 101, 55, 39, 0, 1, 0, 0,
            4, 38, 80, 16, 161, 2, 2, 22, 0, 2, 0, 0,
        ],
        ["Vitória da Conquista"] =
        [
            23, 4, 127, 130, 88, 89, 87, 33, 19, 28, 17, 14,
            9, 67, 105, 196, 2, 79, 66, 79, 10, 30, 20, 24,
            16, 54, 37, 46, 148, 30, 239, 114, 27, 26, 24, 24,
            12, 126, 180, 2, 24, 77, 17, 66, 25, 15, 9, 15,
            17, 105, 211, 387, 124, 86, 24, 46, 9, 12, 22, 17,
            26, 6, 251, 345, 121, 12, 13, 67, 18, 16, 18, 24,
            12, 28, 24, 92, 321, 110, 97, 28, 20, 42, 20, 27,
            10, 34, 175, 25, 203, 29, 19, 90, 21, 25, 21, 10,
        ],
        ["Itapetinga"] =
        [
            58, 15, 126, 154, 45, 87, 87, 59, 30, 39, 28, 14,
            20, 57, 101, 167, 6, 42, 75, 121, 24, 43, 35, 41,
            32, 70, 59, 76, 207, 31, 177, 124, 42, 40, 46, 32,
            25, 138, 233, 6, 58, 89, 15, 93, 26, 21, 14, 30,
            30, 104, 223, 408, 99, 69, 48, 55, 11, 15, 45, 22,
            54, 30, 291, 323, 102, 28, 22, 115, 21, 24, 34, 35,
            35, 53, 29, 65, 340, 205, 43, 72, 28, 58, 30, 47,
            19, 32, 169, 30, 258, 18, 0, 100, 36, 33, 24, 13,
        ],
        ["Feira de Santana"] =
        [
            64, 14, 44, 51, 46, 44, 112, 144, 105, 98, 36, 49,
            38, 24, 49, 144, 18, 38, 148, 62, 67, 97, 120, 63,
            50, 22, 58, 22, 218, 34, 191, 220, 215, 103, 119, 71,
            66, 47, 82, 6, 63, 28, 9, 145, 92, 65, 141, 81,
            29, 29, 254, 198, 86, 34, 118, 130, 105, 66, 98, 79,
            49, 28, 175, 69, 61, 34, 117, 30, 96, 90, 59, 53,
            45, 10, 26, 88, 207, 150, 59, 96, 95, 81, 53, 52,
            26, 25, 54, 17, 132, 16, 55, 34, 220, 93, 84, 51,
        ],
        ["Quixadá"] =
        [
            2, 0, 2, 6, 118, 88, 123, 264, 116, 13, 9, 4,
            2, 0, 2, 40, 135, 199, 151, 190, 67, 29, 24, 4,
            2, 0, 0, 10, 72, 169, 211, 157, 89, 54, 30, 4,
            2, 0, 7, 13, 49, 71, 151, 126, 95, 13, 11, 4,
            2, 1, 0, 30, 123, 15, 183, 173, 83, 55, 38, 12,
            2, 4, 86, 16, 90, 128, 389, 213, 24, 46, 10, 4,
            2, 2, 3, 44, 44, 196, 232, 225, 75, 93, 15, 3,
            2, 0, 0, 45, 130, 66, 132, 91, 28, 28, 14, 4,
        ],
        ["Nossa Senhora da Glória"] =
        [
            84, 12, 7, 35, 15, 23, 37, 51, 61, 96, 76, 40,
            18, 5, 28, 48, 3, 29, 129, 58, 48, 155, 241, 68,
            30, 7, 2, 10, 54, 42, 176, 146, 142, 161, 120, 75,
            24, 25, 32, 7, 23, 1, 18, 104, 117, 104, 86, 54,
            35, 15, 79, 118, 35, 6, 61, 60, 245, 251, 144, 130,
            44, 10, 111, 58, 7, 18, 54, 61, 64, 167, 88, 51,
            32, 6, 3, 24, 66, 73, 34, 100, 225, 168, 96, 56,
            18, 6, 11, 7, 81, 6, 5, 83, 132, 195, 79, 88,
        ],
        ["Floriano"] =
        [
            4, 44, 103, 117, 112, 323, 195, 59, 37, 1, 4, 0,
            27, 77, 63, 169, 82, 215, 200, 142, 66, 1, 7, 1,
            13, 35, 13, 81, 300, 295, 382, 287, 25, 1, 5, 0,
            5, 58, 123, 118, 135, 209, 120, 143, 7, 2, 4, 0,
            7, 107, 199, 224, 211, 177, 279, 94, 54, 11, 6, 0,
            21, 51, 182, 218, 152, 129, 142, 89, 90, 1, 4, 3,
            4, 5, 96, 178, 164, 185, 274, 221, 12, 1, 5, 0,
            4, 28, 76, 121, 257, 89, 139, 43, 22, 2, 5, 1,
        ],
        ["Juazeiro"] =
        [
            0, 1, 14, 33, 42, 98, 81, 37, 3, 0, 0, 0,
            0, 3, 4, 65, 26, 81, 85, 28, 18, 0, 0, 0,
            0, 8, 6, 24, 126, 42, 164, 90, 16, 1, 0, 0,
            8, 4, 140, 8, 71, 83, 21, 49, 1, 0, 0, 0,
            0, 33, 93, 179, 95, 43, 74, 30, 7, 0, 0, 0,
            0, 27, 189, 84, 42, 26, 70, 18, 41, 0, 0, 0,
            0, 0, 48, 35, 116, 154, 74, 101, 8, 0, 0, 0,
            0, 44, 54, 2, 147, 2, 10, 35, 2, 0, 0, 0,
        ],
        ["Barreiras"] =
        [
            7, 9, 119, 191, 126, 254, 181, 88, 6, 0, 1, 2,
            7, 55, 191, 176, 59, 160, 288, 81, 20, 0, 1, 2,
            8, 40, 98, 75, 280, 152, 280, 155, 24, 1, 1, 2,
            8, 80, 191, 92, 101, 273, 46, 174, 14, 3, 1, 2,
            6, 106, 196, 410, 254, 135, 78, 24, 2, 0, 1, 2,
            32, 35, 448, 232, 239, 27, 142, 52, 14, 0, 1, 6,
            13, 37, 72, 66, 350, 319, 47, 100, 2, 4, 1, 2,
            5, 72, 202, 88, 290, 34, 63, 45, 9, 3, 1, 2,
        ],
        ["Garanhuns"] =
        [
            91, 21, 14, 48, 55, 58, 44, 136, 130, 75, 83, 55,
            33, 10, 6, 50, 45, 50, 108, 62, 67, 148, 154, 138,
            37, 13, 2, 22, 46, 104, 274, 180, 171, 140, 124, 86,
            44, 23, 58, 19, 39, 9, 86, 146, 145, 88, 125, 108,
            43, 30, 34, 83, 56, 7, 68, 85, 206, 316, 240, 134,
            33, 29, 175, 17, 24, 33, 73, 102, 104, 139, 92, 71,
            41, 17, 6, 38, 50, 90, 70, 138, 139, 192, 127, 72,
            33, 9, 8, 4, 140, 58, 9, 57, 133, 184, 75, 139,
        ],
        ["Serrinha"] =
        [
            59, 21, 31, 63, 13, 23, 110, 117, 81, 96, 27, 36,
            20, 37, 37, 112, 15, 28, 146, 27, 59, 79, 68, 37,
            38, 13, 27, 20, 101, 59, 149, 85, 57, 49, 86, 56,
            27, 41, 91, 10, 29, 19, 14, 106, 58, 38, 65, 42,
            20, 33, 213, 169, 69, 21, 107, 99, 76, 53, 59, 54,
            39, 19, 160, 63, 30, 13, 84, 44, 78, 69, 27, 43,
            25, 9, 8, 67, 84, 96, 51, 78, 70, 69, 40, 45,
            22, 21, 44, 11, 126, 9, 30, 40, 163, 129, 45, 46,
        ],
    };

    /// <summary>A série diária com o total de cada mês dividido pelos dias dele.</summary>
    private static List<ChuvaDia> Diaria(int[] mensal, DateOnly? de = null)
    {
        var lista = new List<ChuvaDia>();
        for (var i = 0; i < mensal.Length; i++)
        {
            var mes = (de ?? new DateOnly(2017, 9, 1)).AddMonths(i);
            var dias = DateTime.DaysInMonth(mes.Year, mes.Month);
            lista.AddRange(Enumerable.Range(0, dias).Select(d => new ChuvaDia(mes.AddDays(d), mensal[i] / (double)dias)));
        }
        return lista;
    }

    private static EpocaDasChuvas Da(string municipio) => EpocaDasChuvas.Da(Diaria(Mensal[municipio]), Hoje);

    [Theory]
    [InlineData("Barreiras")]
    [InlineData("Irecê")]
    [InlineData("Juazeiro")]
    [InlineData("Vitória da Conquista")]
    [InlineData("Itapetinga")]
    [InlineData("Floriano")]
    public void OesteECentro_FicamNaComumDoSertao(string municipio) =>
        Assert.Equal(EpocaDasChuvas.DoSertao with { Origem = OrigemDaEpoca.Comum, Desde = 2017, Ate = 2025 }, Da(municipio));

    [Theory]
    [InlineData("Quixadá", 1, 5, 6, 12)]
    [InlineData("Garanhuns", 3, 8, 9, 2)]
    [InlineData("Nossa Senhora da Glória", 4, 8, 9, 3)]
    public void LesteECeara_TemAPropria(string municipio, int de, int ate, int secaDe, int secaAte)
    {
        var e = Da(municipio);
        Assert.Equal((OrigemDaEpoca.DaFazenda, de, ate, secaDe, secaAte), (e.Origem, e.MesInicio, e.MesFim, e.SecaInicio, e.SecaFim));
    }

    [Theory]
    [InlineData("Ipirá", 8, 10)]
    [InlineData("Feira de Santana", 8, 10)]
    [InlineData("Serrinha", 8, 10)]
    public void EntreOSertaoEOLitoral_AChuvaSeEspalha_OAppNaoCravaData(string municipio, int secaDe, int secaAte)
    {
        var e = Da(municipio);
        Assert.Equal((OrigemDaEpoca.Espalhada, 10, 4, secaDe, secaAte), (e.Origem, e.MesInicio, e.MesFim, e.SecaInicio, e.SecaFim));
    }

    [Fact]
    public void PoucosAnos_OuMesesSemDado_FicamNaComum()
    {
        var chuva = Diaria(Mensal["Garanhuns"]);
        Assert.Equal(EpocaDasChuvas.DoSertao, EpocaDasChuvas.Da([], Hoje));
        Assert.Equal(EpocaDasChuvas.DoSertao, EpocaDasChuvas.Da(chuva.Where(c => c.Data >= new DateOnly(2020, 9, 1)), Hoje));
        // Um mês sem dado tira o ano da conta: com junho faltando em três deles, sobram cinco
        Assert.Equal(EpocaDasChuvas.DoSertao, EpocaDasChuvas.Da(chuva.Where(c => c.Data.Month != 6 || c.Data.Year > 2020), Hoje));
    }

    [Fact]
    public void AEpocaNaoMudaNoMeioDela_OAnoNovoSoEntraEmOutubro()
    {
        // O nono ano (setembro de 2025 a agosto de 2026), com a chuva toda fora de hora
        List<ChuvaDia> chuva = [.. Diaria(Mensal["Garanhuns"]), .. Diaria([400, 400, 400, 0, 0, 0, 0, 0, 0, 0, 0, 0], new DateOnly(2025, 9, 1))];
        var antes = EpocaDasChuvas.Da(chuva, new DateOnly(2025, 10, 1));
        Assert.Equal(antes, EpocaDasChuvas.Da(chuva, new DateOnly(2026, 9, 30)));
        Assert.NotEqual(antes, EpocaDasChuvas.Da(chuva, new DateOnly(2026, 10, 1)));
    }

    [Fact]
    public void Contas_ComAEpocaQueViraOAno_EComAQueNaoVira()
    {
        var sertao = EpocaDasChuvas.DoSertao;
        Assert.Equal((new DateOnly(2025, 10, 1), new DateOnly(2026, 4, 30)), (sertao.Inicio(2025), sertao.Fim(2025)));
        Assert.Equal(("2025/26", "2025/2026"), (sertao.Rotulo(2025), sertao.RotuloLongo(2025)));
        Assert.Equal((2025, 2026), (sertao.AnoDe(new(2026, 6, 1)), sertao.AnoQueVem(new(2026, 6, 1))));

        var agreste = Da("Garanhuns");
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 8, 31)), (agreste.Inicio(2026), agreste.Fim(2026)));
        Assert.Equal(("2026", "2026"), (agreste.Rotulo(2026), agreste.RotuloLongo(2026)));
        // Em janeiro, a época que passou é a de 2025 e a que vem é a de 2026; dentro dela, é a de agora
        Assert.Equal((2025, 2026), (agreste.AnoDe(new(2026, 1, 10)), agreste.AnoQueVem(new(2026, 1, 10))));
        Assert.Equal((2026, 2026), (agreste.AnoDe(new(2026, 5, 10)), agreste.AnoQueVem(new(2026, 5, 10))));
        Assert.Equal((true, true, false), (agreste.Contem(new(2026, 3, 1)), agreste.Contem(new(2026, 8, 31)), agreste.Contem(new(2026, 9, 1))));
        // Vedar nos últimos três meses antes da seca
        Assert.Equal((6, 8), (agreste.VedarInicio, agreste.VedarFim));
        Assert.True(agreste.HoraDeVedar(new(2026, 7, 1)));
        Assert.False(agreste.HoraDeVedar(new(2026, 3, 10)));
        Assert.Equal((2, 4), (sertao.VedarInicio, sertao.VedarFim));
    }

    [Fact]
    public void Textos_DizemAEpocaEDeOndeElaSaiu()
    {
        var t = Frases.Padrao.Inverno;
        Assert.Equal("Época das chuvas na sua fazenda: março a agosto.", Da("Garanhuns").Resumo(t));
        Assert.Equal("Essa época vem da chuva da sua fazenda, de 2017 a 2025. Confira com o que você conhece.", Da("Garanhuns").Explicacao(t));
        Assert.Equal("Na sua fazenda, a chuva se espalha pelo ano. Os meses mais secos costumam ir de agosto a outubro.", Da("Ipirá").Resumo(t));
        Assert.Contains("o app olha de outubro a abril", Da("Ipirá").Explicacao(t));
        Assert.Contains("de 2017 a 2025, bate com a época mais comum", Da("Irecê").Explicacao(t));
        Assert.Equal(t.EpocaPoucosAnos, EpocaDasChuvas.DoSertao.Explicacao(t));
    }

    [Fact]
    public void Calendario_SegueAEpocaDaFazenda()
    {
        EtapaNaTela Etapa(string municipio, EtapaCalendario etapa, DateOnly hoje) =>
            new ServicoCalendario(Frases.Padrao).Montar(Diaria(Mensal[municipio]), new(0, 0, 0, 0), hoje).Etapas.Single(e => e.Etapa == etapa);

        var vedar = Etapa("Garanhuns", EtapaCalendario.Vedar, new(2025, 7, 10));
        Assert.Equal(("Junho a agosto, no fim da época das chuvas", true), (vedar.Quando, vedar.Agora));
        Assert.Equal("Setembro, quando as chuvas acabam", Etapa("Garanhuns", EtapaCalendario.Conta, Hoje).Quando);
        var seca = Etapa("Garanhuns", EtapaCalendario.Seca, Hoje);
        Assert.Equal(("Setembro a fevereiro", true), (seca.Quando, seca.Agora));

        Assert.Equal("Maio a julho, antes dos meses mais secos", Etapa("Ipirá", EtapaCalendario.Vedar, Hoje).Quando);
        Assert.Equal("Maio, bem antes dos meses mais secos", Etapa("Ipirá", EtapaCalendario.Conta, Hoje).Quando);
        Assert.Equal("Agosto a outubro, os meses mais secos aí", Etapa("Ipirá", EtapaCalendario.Seca, Hoje).Quando);
    }

    [Fact]
    public void Regras_UsamAEpocaDaFazenda()
    {
        var agreste = Da("Garanhuns");
        // A chuva que pega em março é o começo da época de lá, não o fim da de outubro
        List<ChuvaDia> chuva = [];
        for (var d = new DateOnly(2022, 1, 1); d <= new DateOnly(2025, 11, 20); d = d.AddDays(1))
            chuva.Add(new(d, d.Month is >= 3 and <= 8 ? d is { Month: 3, Day: 12 } ? 25 : d.Day % 5 == 0 && (d.Month > 3 || d.Day > 12) ? 6 : 0 : 0));
        var anos = ServicoInverno.AnoAAno(chuva, agreste, Hoje);
        Assert.Equal([2025, 2024, 2023, 2022], anos.Select(a => a.Ano));
        Assert.All(anos, a => Assert.Equal((EstadoInverno.Pegou, new DateOnly(a.Ano, 3, 12)), (a.Estado, a.Data)));
        Assert.Equal(["mar", "abr", "mai", "jun", "jul", "ago"], ServicoInverno.MesesDaEpoca(agreste, 2025).Select(m => m.Mes));
        // A comida guardada vai até o fim do mês em que a chuva costuma pegar: março que vem
        Assert.Equal(new DateOnly(2026, 3, 31), ServicoComidaParaASeca.Alvo(anos, agreste, Hoje)!.Data);
        // Ureia: em maio é a época de 2025; em novembro, a seca antes da de 2026
        var lote = Guid.NewGuid();
        Assert.Equal($"ureia:2025:{lote}", ServicoUreiaNaChuva.Chave(lote, agreste, new(2025, 5, 10)));
        Assert.Equal($"ureia:2026-seca:{lote}", ServicoUreiaNaChuva.Chave(lote, agreste, Hoje));
    }
}
