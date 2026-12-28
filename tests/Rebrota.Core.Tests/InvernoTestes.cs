using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Começo do inverno (a chuva pegou?) e veranico na previsão (entrega 3).</summary>
public class InvernoTestes
{
    private static readonly ServicoInverno Servico = new(Frases.Padrao);

    /// <summary>Série diária seca de <paramref name="de"/> até <paramref name="ate"/>, com as chuvas dadas.</summary>
    private static List<ChuvaDia> Serie(DateOnly de, DateOnly ate, params (DateOnly Dia, double Mm)[] chuvas)
    {
        var mm = chuvas.ToDictionary(c => c.Dia, c => c.Mm);
        var lista = new List<ChuvaDia>();
        for (var d = de; d <= ate; d = d.AddDays(1)) lista.Add(new(d, mm.GetValueOrDefault(d)));
        return lista;
    }

    /// <summary>Chuva de 5 mm a cada 5 dias entre as datas: nenhuma estiagem de 10 dias.</summary>
    private static (DateOnly, double)[] ChuvaEspalhada(DateOnly de, DateOnly ate) =>
        [.. Enumerable.Range(0, (ate.DayNumber - de.DayNumber) / 5 + 1).Select(i => (de.AddDays(5 * i), 5.0))];

    [Fact]
    public void Pegou_TresDiasCom20mmESemEstiagemNoMesSeguinte()
    {
        var chuva = Serie(new(2025, 10, 1), new(2026, 4, 30),
            [(new(2025, 12, 3), 12), (new(2025, 12, 4), 6), (new(2025, 12, 5), 4), .. ChuvaEspalhada(new(2025, 12, 9), new(2026, 4, 30))]);

        var inverno = ServicoInverno.Analisar(chuva, EpocaDasChuvas.DoSertao, 2025)!;

        Assert.Equal(EstadoInverno.Pegou, inverno.Estado);
        Assert.Equal(new DateOnly(2025, 12, 3), inverno.Data);
        Assert.Equal(22, inverno.Mm);
        Assert.Null(inverno.FalsoComeco);
    }

    [Fact]
    public void FalsoComeco_ChuvaForteSeguidaDeEstiagemLonga_ABuscaContinua()
    {
        // 25 mm em 4 de novembro, 15 dias secos, e a chuva que pega em 10 de dezembro
        var chuva = Serie(new(2025, 10, 1), new(2026, 4, 30),
            [(new(2025, 11, 4), 25), (new(2025, 11, 22), 3), (new(2025, 11, 27), 3), (new(2025, 12, 2), 3),
             (new(2025, 12, 10), 15), (new(2025, 12, 11), 10), .. ChuvaEspalhada(new(2025, 12, 15), new(2026, 4, 30))]);

        var inverno = ServicoInverno.Analisar(chuva, EpocaDasChuvas.DoSertao, 2025)!;

        Assert.Equal(EstadoInverno.Pegou, inverno.Estado);
        Assert.Equal(new DateOnly(2025, 12, 10), inverno.Data);
        Assert.Equal(new DateOnly(2025, 11, 4), inverno.FalsoComeco);
        Assert.Equal(17, inverno.DiasSecosDoFalso);
    }

    [Fact]
    public void Esperando_QuandoOMesSeguinteAindaNaoPassou()
    {
        var chuva = Serie(new(2026, 10, 1), new(2026, 11, 20), (new(2026, 11, 8), 30), (new(2026, 11, 14), 6));

        var inverno = ServicoInverno.Analisar(chuva, EpocaDasChuvas.DoSertao, 2026)!;

        Assert.Equal(EstadoInverno.Esperando, inverno.Estado);
        Assert.Equal(new DateOnly(2026, 12, 8), inverno.ConfirmaEm);
        var frases = Servico.FrasesDoInverno(inverno, null, EpocaDasChuvas.DoSertao, new DateOnly(2026, 11, 20));
        Assert.Equal("Choveu 30 mm a partir de 8 de novembro. Se não ficar 10 dias seguidos sem chuva até 8 de dezembro, a chuva pegou.", frases[0]);
    }

    [Fact]
    public void DiaSemDado_NaoContaComoSeco()
    {
        // Chuva forte em 8 de novembro e o satélite só tem dado até 12: não dá para dizer que veio estiagem
        var chuva = Serie(new(2026, 10, 1), new(2026, 11, 12), (new(2026, 11, 8), 30));

        Assert.Equal(EstadoInverno.Esperando, ServicoInverno.Analisar(chuva, EpocaDasChuvas.DoSertao, 2026)!.Estado);
    }

    [Fact]
    public void AindaNao_ENaoPegou_PeloFimDaEpoca()
    {
        var garoa = Serie(new(2025, 10, 1), new(2026, 4, 30), ChuvaEspalhada(new(2025, 10, 1), new(2026, 4, 30)));
        Assert.Equal(EstadoInverno.NaoPegou, ServicoInverno.Analisar(garoa, EpocaDasChuvas.DoSertao, 2025)!.Estado);
        Assert.Equal(EstadoInverno.AindaNao, ServicoInverno.Analisar(garoa.Where(c => c.Data < new DateOnly(2026, 1, 1)).ToList(), EpocaDasChuvas.DoSertao, 2025)!.Estado);
        Assert.Null(ServicoInverno.Analisar(garoa, EpocaDasChuvas.DoSertao, 2019));
        // Série que começa em janeiro: o inverno de outubro anterior fica sem análise
        Assert.Null(ServicoInverno.Analisar(garoa.Where(c => c.Data >= new DateOnly(2026, 1, 1)).ToList(), EpocaDasChuvas.DoSertao, 2025));
    }

    [Theory]
    [InlineData(2026, 11, 20, 2026)]
    [InlineData(2026, 3, 2, 2025)]
    [InlineData(2026, 7, 15, 2025)]
    public void AnoDoInverno_OutubroAAbril(int ano, int mes, int dia, int esperado) =>
        Assert.Equal(esperado, EpocaDasChuvas.DoSertao.AnoDe(new DateOnly(ano, mes, dia)));

    [Fact]
    public void AnoAAno_DoMaisNovoParaOMaisVelho_ComALinhaDaTela()
    {
        var chuva = Serie(new(2024, 10, 1), new(2026, 4, 30),
            [(new(2024, 11, 20), 25), .. ChuvaEspalhada(new(2024, 11, 24), new(2025, 4, 30)),
             (new(2025, 12, 3), 25), .. ChuvaEspalhada(new(2025, 12, 7), new(2026, 4, 30))]);

        var anos = ServicoInverno.AnoAAno(chuva, EpocaDasChuvas.DoSertao, new DateOnly(2026, 7, 1));

        Assert.Equal([2025, 2024], anos.Select(a => a.Ano));
        Assert.Equal("2024/2025: pegou em 20 de novembro", Servico.LinhaDoAno(anos[1], EpocaDasChuvas.DoSertao));
    }

    private static Previsao Previsao(DateOnly emitida, params double[] mm) =>
        new(emitida, [.. mm.Select((v, i) => new PrevisaoDia(emitida.AddDays(i), v, null))]);

    [Fact]
    public void Veranico_DezDiasOuMaisSemChuvaNaPrevisao()
    {
        var hoje = new DateOnly(2026, 11, 20);
        double[] dias = [8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 6, 0, 0];

        var v = ServicoInverno.Veranico(Previsao(hoje, dias), hoje)!;

        Assert.Equal((new DateOnly(2026, 11, 21), 12, false), (v.Inicio, v.Dias, v.AteOFim));
        Assert.Null(ServicoInverno.Veranico(Previsao(hoje, [0, 0, 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0]), hoje));
        Assert.Null(ServicoInverno.Veranico(Previsao(hoje.AddDays(-3), dias), hoje));
    }

    [Fact]
    public void Ponto_VeranicoSoEnquantoAChuvaNaoPegou()
    {
        var hoje = new DateOnly(2026, 11, 20);
        var veranico = new VeranicoPrevisto(hoje, 16, true, hoje);
        var esperando = new InvernoDoAno(2026, EstadoInverno.AindaNao, null, null, null, null, null, hoje);

        var ponto = Assert.Single(Servico.Pontos(esperando, veranico, EpocaDasChuvas.DoSertao, hoje));
        Assert.Equal((RecursoAtencao.Clima, OrigemDado.Previsao), (ponto.Recurso, ponto.Origem));
        Assert.Equal("A previsão mostra 16 dias ou mais sem chuva a partir de 20 de novembro.", ponto.OQueVimos);
        Assert.Empty(Servico.Pontos(esperando with { Estado = EstadoInverno.Pegou }, veranico, EpocaDasChuvas.DoSertao, hoje));
        Assert.Empty(Servico.Pontos(esperando, veranico, EpocaDasChuvas.DoSertao, new DateOnly(2026, 7, 1)));
    }

    [Fact]
    public void FaltaDado_BuracoNaSerie_NaoViraNaoPegou()
    {
        // Sem a chuva pegar e com novembro e dezembro sem dado: falta dado, não "não pegou"
        var chuva = Serie(new(2021, 10, 1), new(2022, 4, 30)).Where(c => c.Data.Month is not (11 or 12)).ToList();

        Assert.Equal(EstadoInverno.FaltaDado, ServicoInverno.Analisar(chuva, EpocaDasChuvas.DoSertao, 2021)!.Estado);
        Assert.Equal("2021/2022: falta dado do satélite", Servico.LinhaDoAno(ServicoInverno.Analisar(chuva, EpocaDasChuvas.DoSertao, 2021)!, EpocaDasChuvas.DoSertao));
    }

    [Fact]
    public void Cartao_SeloFraseBarraEVeranicoSeparados()
    {
        var hoje = new DateOnly(2026, 11, 20);
        var inverno = ServicoInverno.Analisar(Serie(new(2026, 10, 1), hoje, (new(2026, 11, 10), 30), (new(2026, 11, 14), 6)), EpocaDasChuvas.DoSertao, 2026)!;

        var c = Servico.Cartao(inverno, new VeranicoPrevisto(new(2026, 11, 21), 15, true, hoje), EpocaDasChuvas.DoSertao, hoje)!;

        Assert.Equal(("Esperando confirmar", "Choveu 30 mm a partir de 10 de novembro."), (c.Selo, c.Frase));
        Assert.Equal((10.0 / 30, "10 nov", "10 dez", "faltam 20 dias para confirmar"), (c.Barra!.Passou, c.Barra.De, c.Barra.Ate, c.Barra.Faltam));
        Assert.Equal("A previsão mostra 15 dias ou mais sem chuva a partir de 21 de novembro.", c.Veranico);
        Assert.Equal("Se for plantar milho ou capim, vale esperar a chuva firmar. A palma aguenta a estiagem: a raquete já cicatrizada pode ir para a terra antes.", c.Conselho);
    }

    [Fact]
    public void Cartao_NotaDaUreia_SoComAChuvaQuePegouOuEsperaConfirmar_NaEpoca()
    {
        var nota = Frases.Padrao.Inverno.NotaUreia;
        var pegou = new InvernoDoAno(2026, EstadoInverno.Pegou, new DateOnly(2026, 11, 10), 30, null, null, null, new(2026, 12, 15));

        Assert.Equal(nota, Servico.Cartao(pegou, null, EpocaDasChuvas.DoSertao, new DateOnly(2026, 12, 18))!.NotaUreia);
        Assert.Equal(nota, Servico.Cartao(pegou with { Estado = EstadoInverno.Esperando, ConfirmaEm = new(2026, 12, 10) }, null, EpocaDasChuvas.DoSertao, new DateOnly(2026, 11, 20))!.NotaUreia);
        Assert.Null(Servico.Cartao(pegou with { Estado = EstadoInverno.AindaNao, Data = null, Mm = null }, null, EpocaDasChuvas.DoSertao, new DateOnly(2026, 11, 20))!.NotaUreia);
        // Depois da época (maio a setembro), a nota sai: a ureia volta a ser da seca
        Assert.Null(Servico.Cartao(pegou, null, EpocaDasChuvas.DoSertao, new DateOnly(2027, 6, 1))!.NotaUreia);
        Assert.StartsWith("Se der sal com ureia ou proteinado da seca", nota);
    }

    [Fact]
    public void LinhaDoTempo_PosicaoDoDiaNaEpoca_ESeloSemData()
    {
        Assert.Equal(0, ServicoInverno.Posicao(new DateOnly(2025, 10, 1), EpocaDasChuvas.DoSertao, 2025));
        Assert.Equal(1, ServicoInverno.Posicao(new DateOnly(2026, 4, 30), EpocaDasChuvas.DoSertao, 2025));
        var anos = new[]
        {
            new InvernoDoAno(2025, EstadoInverno.Pegou, new DateOnly(2025, 12, 10), 25, null, null, null, new(2026, 5, 1)),
            new InvernoDoAno(2024, EstadoInverno.NaoPegou, null, null, null, null, null, new(2025, 5, 1)),
        };

        var linhas = Servico.LinhaDoTempo(anos, EpocaDasChuvas.DoSertao);

        Assert.Equal(("2025/26", "10 de dezembro"), (linhas[0].Rotulo, linhas[0].Texto));
        Assert.InRange(linhas[0].Posicao!.Value, 0.33, 0.34);
        Assert.Equal(("2024/25", "não pegou", (double?)null), (linhas[1].Rotulo, linhas[1].Texto, linhas[1].Posicao));
        Assert.Equal(["out", "nov", "dez", "jan", "fev", "mar", "abr"], ServicoInverno.MesesDaEpoca(EpocaDasChuvas.DoSertao, 2025).Select(m => m.Mes));
    }

    [Fact]
    public void ResumoDosAnos_QuantosPegaramEOMesMaisComum_SemOAnoDeHoje()
    {
        InvernoDoAno Ano(int ano, EstadoInverno estado, DateOnly? data = null) => new(ano, estado, data, 25, null, null, null, new(ano + 1, 5, 1));
        var anos = new[]
        {
            Ano(2026, EstadoInverno.Esperando, new(2026, 11, 18)),
            Ano(2025, EstadoInverno.NaoPegou),
            Ano(2024, EstadoInverno.Pegou, new(2025, 1, 9)),
            Ano(2023, EstadoInverno.Pegou, new(2024, 1, 24)),
            Ano(2022, EstadoInverno.FaltaDado),
            Ano(2021, EstadoInverno.Pegou, new(2021, 10, 22)),
        };

        Assert.Equal("A chuva pegou em 3 dos 4 anos. O mais comum é pegar em janeiro.", Servico.ResumoDosAnos(anos, EpocaDasChuvas.DoSertao, new DateOnly(2026, 11, 21)));
        Assert.Null(Servico.ResumoDosAnos(anos.Take(3).ToArray(), EpocaDasChuvas.DoSertao, new DateOnly(2026, 11, 21)));
    }
}
