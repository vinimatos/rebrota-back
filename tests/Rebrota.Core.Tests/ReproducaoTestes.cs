using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// A reprodução: a estação de monta, a hora do diagnóstico de prenhez, as vazias e o custo delas (o exemplo: 200
/// vazias a R$ 5 por dia são R$ 30.000 por mês), os partos previstos e o que vale emprenhar no começo da estação.
/// </summary>
public class ReproducaoTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly ServicoReproducao Servico = new(Frases.Padrao, new ConfiguracaoGado());

    /// <summary>Estação de 90 dias: 1 de novembro de 2025 a 29 de janeiro de 2026 (terços de 30 dias).</summary>
    private static readonly EstacaoMonta Estacao = new(1, new DateOnly(2025, 11, 1), new DateOnly(2026, 1, 29));
    private static readonly LoteDeMatrizes Vacas = new(Guid.NewGuid(), "Vacas", 200);
    private static readonly LoteDeMatrizes Novilhas = new(Guid.NewGuid(), "Novilhas", 40);

    [Fact]
    public void Situacao_CedoHoraDoExameAtrasadoEPassou()
    {
        SituacaoNaEstacao Em(DateOnly dia) => ServicoReproducao.Montar([Estacao], [], [Vacas], dia).Lotes[0].Situacao;

        Assert.Equal(SituacaoNaEstacao.Cedo, Em(new DateOnly(2026, 1, 10)));
        // 30 dias depois do fim: o lote todo já mostra a prenhez
        Assert.Equal(SituacaoNaEstacao.Cedo, Em(Estacao.Fim.AddDays(29)));
        Assert.Equal(SituacaoNaEstacao.HoraDoExame, Em(Estacao.Fim.AddDays(30)));
        Assert.Equal(SituacaoNaEstacao.Atrasado, Em(Estacao.Fim.AddDays(90)));
        // Chegou a hora dos partos sem exame: não pede mais
        Assert.Equal(SituacaoNaEstacao.Passou, Em(Estacao.Inicio.AddDays(288)));
    }

    [Fact]
    public void AEstacaoDeAgora_EAUltimaQueComecou_EAProximaAPrimeiraQueVem()
    {
        var proxima = new EstacaoMonta(2, new DateOnly(2026, 11, 1), new DateOnly(2027, 1, 29));
        var r = ServicoReproducao.Montar([proxima, Estacao], [], [Vacas], new DateOnly(2026, 10, 1));
        Assert.Equal((1L, 2L), (r.Estacao!.Id, r.Proxima!.Id));
        Assert.Equal(2L, ServicoReproducao.Montar([proxima, Estacao], [], [Vacas], Hoje).Estacao!.Id);
        Assert.Null(ServicoReproducao.Montar([], [], [Vacas], Hoje).Estacao);
    }

    [Fact]
    public void Exame_OUltimoDoLoteVale_ETotalDaFazenda()
    {
        var dia = Estacao.Fim.AddDays(40);
        var exames = new List<DiagnosticoPrenhez>
        {
            new(1, Vacas.Id, 1, dia.AddDays(-5), 200, 150),
            new(2, Vacas.Id, 1, dia, 200, 170),
            new(3, Novilhas.Id, 1, dia, 40, 30),
        };
        var r = ServicoReproducao.Montar([Estacao], exames, [Vacas, Novilhas], dia);

        Assert.All(r.Lotes, l => Assert.Equal(SituacaoNaEstacao.Examinado, l.Situacao));
        Assert.Equal((240, 200, 40, 83), (r.Examinadas, r.Prenhes, r.Vazias, r.Taxa!.Value));
        Assert.Equal("170 de 200 prenhes (85%) e 30 vazias, no exame de 10 de março.", Servico.Lote(r.Lotes.Single(l => l.Lote.Nome == "Vacas"), Estacao, dia));
        Assert.Equal("Na fazenda: 200 de 240 prenhes (83%).", Servico.Total(r));
        Assert.Empty(r.Pendentes);
    }

    [Fact]
    public void Vazias_OExemplo_200VaziasAR5PorDia_R30MilPorMes()
    {
        // R$ 5 por dia são R$ 150 por cabeça por mês
        Assert.Equal(30_000m, ServicoReproducao.CustoDasVaziasMes(200, 150m));
        Assert.Equal("200 vacas vazias: vaca vazia come o mesmo e não dá bezerro. Na fazenda, custam cerca de R$ 30.000 por mês (R$ 150,00 por cabeça).",
            Servico.Vazias(200, 150m, comDinheiro: true));
        // O vaqueiro e a fazenda sem custos lançados ficam sem o valor
        Assert.Equal("200 vacas vazias: vaca vazia come o mesmo e não dá bezerro.", Servico.Vazias(200, 150m, comDinheiro: false));
        Assert.Equal("1 vaca vazia: vaca vazia come o mesmo e não dá bezerro.", Servico.Vazias(1, null, comDinheiro: true));
        Assert.Null(Servico.Vazias(0, 150m, true));
    }

    [Fact]
    public void Partos_PorTercoDaEstacao_OuUmPeriodoSo()
    {
        var porTerco = ServicoReproducao.Partos(Estacao, [new DiagnosticoPrenhez(1, Vacas.Id, 1, Hoje, 200, 170, 120, 40, 10)]);
        Assert.Equal(3, porTerco.Count);
        Assert.Equal((Estacao.Inicio.AddDays(288), Estacao.Inicio.AddDays(317), 120), (porTerco[0].De, porTerco[0].Ate, porTerco[0].Vacas));
        Assert.Equal((Estacao.Fim.AddDays(288), 10), (porTerco[2].Ate, porTerco[2].Vacas));

        var semTerco = ServicoReproducao.Partos(Estacao, [new DiagnosticoPrenhez(1, Vacas.Id, 1, Hoje, 200, 170)]);
        Assert.Equal([new PartosPrevistos(Estacao.Inicio.AddDays(288), Estacao.Fim.AddDays(288), 170)], semTerco);
        Assert.Equal("170 partos de 16 de agosto a 13 de novembro", Servico.Partos(semTerco, Hoje)[0]);
    }

    [Fact]
    public void Cedo_ValeEmprenharNoComecoDaEstacao()
    {
        // 40 no meio (30 dias mais novos) e 10 no fim (60 dias): (1.200 + 600) dias × 0,7 kg = 1.260 kg, 42 arrobas
        var c = Servico.Cedo(Estacao, [new DiagnosticoPrenhez(1, Vacas.Id, 1, Hoje, 200, 170, 120, 40, 10)], 300m)!;
        Assert.Equal((50, 30, 1_260m, 42m, 12_600m), (c.Vacas, c.DiasPorTerco, c.KgAMenos, c.Arrobas, c.Valor!.Value));
        Assert.Equal("As 50 vacas que emprenharam no meio e no fim da estação vão desmamar bezerros mais novos: cerca de 1.260 kg a menos (42 arrobas), " +
            "uns R$ 12.600, contra se tivessem emprenhado no começo.", Servico.Cedo(c, comDinheiro: true));
        Assert.DoesNotContain("R$", Servico.Cedo(c, comDinheiro: false), StringComparison.Ordinal);
        // Sem a idade da prenhez, ou todas no começo, não há o que dizer
        Assert.Null(Servico.Cedo(Estacao, [new DiagnosticoPrenhez(1, Vacas.Id, 1, Hoje, 200, 170)], 300m));
        Assert.Null(Servico.Cedo(Estacao, [new DiagnosticoPrenhez(1, Vacas.Id, 1, Hoje, 200, 170, 170, 0, 0)], 300m));
    }

    [Fact]
    public void Pontos_ExamePendenteNumPontoSo_EVaziasRecentes()
    {
        var hora = Estacao.Fim.AddDays(35);
        var r = ServicoReproducao.Montar([Estacao], [], [Vacas, Novilhas], hora);
        var ponto = Assert.Single(Servico.Pontos(r, 150m, true, hora));
        Assert.Equal((RecursoAtencao.Reproducao, 2, "Novilhas, Vacas", "Hora do diagnóstico de prenhez"), (ponto.Recurso, ponto.Gravidade, ponto.Onde, ponto.Rotulo));
        var atrasado = Estacao.Fim.AddDays(100);
        Assert.Equal(3, Servico.Pontos(ServicoReproducao.Montar([Estacao], [], [Vacas], atrasado), null, true, atrasado)[0].Gravidade);

        var exame = new DiagnosticoPrenhez(1, Vacas.Id, 1, hora, 200, 170);
        var depois = ServicoReproducao.Montar([Estacao], [exame], [Vacas], hora);
        var vazias = Assert.Single(Servico.Pontos(depois, 150m, true, hora));
        Assert.Equal("Vacas vazias", vazias.Rotulo);
        Assert.Contains("R$ 4.500 por mês", vazias.OQueVimos, StringComparison.Ordinal);
        Assert.DoesNotContain("R$", Assert.Single(Servico.Pontos(depois, 150m, false, hora)).OQueVimos, StringComparison.Ordinal);
        // Passados 120 dias do exame, as vazias saem dos pontos
        Assert.Empty(Servico.Pontos(depois, 150m, true, hora.AddDays(121)));
    }

    [Fact]
    public void Validar_EstacaoEExame()
    {
        Assert.Empty(Servico.ValidarEstacao(new DateOnly(2026, 11, 1), new DateOnly(2027, 1, 29), [Estacao], null, Hoje));
        Assert.Contains("Fim", Servico.ValidarEstacao(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 10), [], null, Hoje).Keys);
        Assert.Contains("Fim", Servico.ValidarEstacao(new DateOnly(2026, 11, 1), new DateOnly(2027, 8, 1), [], null, Hoje).Keys);
        Assert.Equal("Cruza com a estação de 1 de novembro de 2025 a 29 de janeiro.",
            Servico.ValidarEstacao(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 1), [Estacao], null, Hoje)["Inicio"]);
        // Corrigindo a própria estação, ela não cruza com ela mesma
        Assert.Empty(Servico.ValidarEstacao(new DateOnly(2025, 11, 1), new DateOnly(2026, 2, 15), [Estacao], 1, Hoje));

        var dia = Estacao.Fim.AddDays(40);
        Assert.Empty(Servico.ValidarExame(dia, Estacao, 200, 170, null, null, null, false, 200, dia));
        Assert.Equal("Antes do exame, marque a estação de monta.", Servico.ValidarExame(dia, null, 200, 170, null, null, null, false, 200, dia)["Data"]);
        Assert.Contains("1 de dezembro de 2025", Servico.ValidarExame(Estacao.Inicio.AddDays(10), Estacao, 200, 170, null, null, null, false, 200, dia)["Data"]);
        Assert.Contains("Examinadas", Servico.ValidarExame(dia, Estacao, 250, 170, null, null, null, false, 200, dia).Keys);
        Assert.Contains("Prenhes", Servico.ValidarExame(dia, Estacao, 200, 210, null, null, null, false, 200, dia).Keys);
        Assert.Equal("As três partes têm de somar as prenhes.", Servico.ValidarExame(dia, Estacao, 200, 170, 100, 40, 10, true, 200, dia)["Tercos"]);
        Assert.Contains("Tercos", Servico.ValidarExame(dia, Estacao, 200, 170, 120, null, 10, true, 200, dia).Keys);
    }
}
