using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class CenariosDeChuvaTestes
{
    private static readonly ServicoCenariosDeChuva Servico = new(Frases.Padrao);

    private static InvernoDoAno Ano(int ano, EstadoInverno estado, DateOnly? data = null) =>
        new(ano, estado, data, 25, null, null, null, new(ano + 1, 5, 1));

    private static List<InvernoDoAno> Invernos(params InvernoDoAno[] atual) =>
    [
        .. atual,
        Ano(2025, EstadoInverno.Pegou, new(2025, 12, 18)),
        Ano(2024, EstadoInverno.Pegou, new(2024, 11, 20)),
        Ano(2023, EstadoInverno.Pegou, new(2024, 1, 8)),
        Ano(2022, EstadoInverno.NaoPegou),
        Ano(2021, EstadoInverno.Pegou, new(2021, 12, 5)),
    ];

    [Fact]
    public void Cenarios_MaisCedo_DoMeio_EMaisTarde_NoInvernoQueVem()
    {
        var c = ServicoCenariosDeChuva.Cenarios(Invernos(Ano(2026, EstadoInverno.AindaNao)), EpocaDasChuvas.DoSertao, new(2026, 11, 1));

        Assert.Equal([AnoDeChuva.Bom, AnoDeChuva.Normal, AnoDeChuva.Seco], c.Select(x => x.Ano));
        Assert.Equal(new DateOnly(2026, 11, 20), c[0].Ate);
        Assert.Equal("2024/2025", c[0].Exemplo);
        // Do meio entre 20/11, 5/12, 18/12, 8/1 e o fim de abril: 18 de dezembro
        Assert.Equal(new DateOnly(2026, 12, 18), c[1].Ate);
        // Ano seco: o inverno em que a chuva não pegou conta até o fim de abril
        Assert.Equal(new DateOnly(2027, 4, 30), c[2].Ate);
        Assert.True(c[2].NaoPegou);
    }

    [Fact]
    public void Cenarios_DataQueJaPassouSemChover_SaiDaLista()
    {
        var c = ServicoCenariosDeChuva.Cenarios(Invernos(Ano(2026, EstadoInverno.AindaNao)), EpocaDasChuvas.DoSertao, new(2026, 12, 10));
        Assert.Equal([AnoDeChuva.Normal, AnoDeChuva.Seco], c.Select(x => x.Ano));
    }

    [Fact]
    public void Cenarios_ForaDaEpoca_ProximoInverno()
    {
        var c = ServicoCenariosDeChuva.Cenarios(Invernos(), EpocaDasChuvas.DoSertao, new(2026, 6, 15));
        Assert.Equal(new DateOnly(2026, 11, 20), c[0].Ate);
    }

    [Fact]
    public void Cenarios_ChuvaJaPegouOuPoucosInvernos_Vazio()
    {
        Assert.Empty(ServicoCenariosDeChuva.Cenarios(Invernos(Ano(2026, EstadoInverno.Pegou, new(2026, 11, 3))), EpocaDasChuvas.DoSertao, new(2026, 11, 20)));
        Assert.Empty(ServicoCenariosDeChuva.Cenarios([Ano(2025, EstadoInverno.Pegou, new(2025, 12, 1)), Ano(2024, EstadoInverno.NaoPegou)], EpocaDasChuvas.DoSertao, new(2026, 11, 1)));
    }

    [Fact]
    public void Frases_SemSiglaComOAnoDeExemplo()
    {
        var seco = new CenarioDeChuva(AnoDeChuva.Seco, new(2027, 4, 30), "2022/2023", true);
        var hoje = new DateOnly(2026, 11, 1);
        Assert.Equal("Ano seco (a chuva não pega até 30 de abril de 2027, como em 2022/2023)", Servico.Rotulo(seco, hoje));
        Assert.Contains("Ano seco: a comida deste lote até 30 de abril de 2027 custa cerca de", Servico.Comida(seco, 12345m, hoje));
    }

    private static OpcaoSegurar Segurar(decimal resultado, (string, DateOnly)? acaba) =>
        new(60, new(2027, 1, 31), 0, false, 360, 100_000, 0, 0, resultado, acaba);

    [Fact]
    public void SegurarNosCenarios_OQueAcabaAntesIgualEmTodos_DitoUmaVezSo()
    {
        var hoje = new DateOnly(2026, 12, 11);
        var agua = ("a água de Represa do Curral", new DateOnly(2027, 1, 6));
        var normal = new CenarioDeChuva(AnoDeChuva.Normal, new(2027, 4, 19), "2020/2021", false);
        var seco = new CenarioDeChuva(AnoDeChuva.Seco, new(2027, 4, 30), "2025/2026", true);
        var tc = Frases.Padrao.Confinamento;

        var (linhas, aviso) = Servico.SegurarNosCenarios([(normal, Segurar(0, agua)), (seco, Segurar(0, agua))], tc, hoje);
        Assert.Equal(2, linhas.Count);
        Assert.All(linhas, l => Assert.DoesNotContain("acaba antes", l, StringComparison.Ordinal));
        Assert.Equal("Em todos os casos, a água de Represa do Curral acaba antes, por volta de 6 de janeiro de 2027: segurar depende de comprar comida, achar água ou outro pasto.", aviso);

        // Diferente em cada um: fica na linha de cada cenário, sem o aviso comum
        var (cada, semAviso) = Servico.SegurarNosCenarios([(normal, Segurar(0, agua)), (seco, Segurar(0, null))], tc, hoje);
        Assert.Null(semAviso);
        Assert.Contains("acaba antes", cada[0], StringComparison.Ordinal);
        Assert.DoesNotContain("acaba antes", cada[1], StringComparison.Ordinal);
    }
}
