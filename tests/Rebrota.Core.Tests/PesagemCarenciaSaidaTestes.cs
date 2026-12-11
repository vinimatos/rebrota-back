using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// A engorda em andamento e a saída, sem banco: o ganho de verdade nas pesagens (com a frase do documento: "seu lote
/// está ganhando 1,1 kg por dia; faltam 38 dias para ficar pronto"), a saída refeita, a hora de pesar, a carência que
/// segura a venda e a conta de como foi a engorda encerrada.
/// </summary>
public class PesagemCarenciaSaidaTestes
{
    private static readonly FrasesConfinamento Textos = Frases.Padrao.Confinamento;
    private static readonly ParametrosConfinamento P = ParametrosConfinamento.Padrao;
    private static readonly DateOnly Entrada = new(2026, 8, 1);
    private static readonly Guid Lote = Guid.NewGuid();

    /// <summary>380 kg na entrada, 1,4 kg por dia planejado, sai com 500 kg (86 dias) ou na data, quando dada.</summary>
    private static DadosCiclo Ciclo(DateOnly? saida = null, decimal gmd = 1.4m) =>
        new("Garrotes da seca", Lote, null, ModalidadeCiclo.Terminacao, CategoriaCotacao.BoiGordo, 20, 380m, Entrada, gmd, saida is null ? 500m : null,
            saida, null, null, null, null);

    /// <summary>Só a dieta final, sem adaptação: o peso planejado sobe em linha reta.</summary>
    private static readonly List<FasePlanejada> Fases =
    [
        new(FaseDieta.Terminacao, null, [new ItemDieta(new AlimentoNaDieta("Milho grão moído", ClasseIngrediente.Concentrado, false, false,
            new ComposicaoIngrediente(88m, 9m, 85m, 12m, 4m), 1.2m, 1), 100m)]),
    ];

    private static Pesagem Pesou(int dia, decimal kg) => new(Entrada.AddDays(dia), kg, 20, dia);

    [Fact]
    public void GanhoAbaixoDoPlano_RefazASaida_AFraseDoDocumento()
    {
        // Pesado no dia 40 com 424 kg: 1,1 kg por dia, contra 1,4 do plano (79%, abaixo de 85%)
        var hoje = new DateOnly(2026, 10, 12);
        var ganho = ServicoGanhoDoCiclo.Medir(Ciclo(), Fases, P, [Pesou(10, 395m), Pesou(40, 424m)], hoje);

        Assert.Equal((40, 424m, 1.1m, 1.4m, true, false), (ganho.Dias, ganho.PesoKg!.Value, ganho.GmdReal!.Value, ganho.GmdPlanejado!.Value, ganho.Abaixo,
            ganho.Pronto));
        // Faltam 76 kg a 1,1 por dia: 70 dias depois da pesagem, saída no dia 110 (o plano era o dia 86)
        var ajustado = ganho.Ajustado!;
        Assert.Equal((null, new DateOnly(2026, 11, 19)), (ajustado.PesoAlvoKg, ajustado.DataSaida));
        var refeita = ServicoProjecao.Projetar(ajustado, Fases, P, null, null);
        Assert.Equal((110, new DateOnly(2026, 11, 19)), (refeita.Dias, refeita.DataSaida));
        Assert.InRange(refeita.PesoFinalKg, 499.99m, 500.01m);
        Assert.Equal(86, ServicoProjecao.Projetar(Ciclo(), Fases, P, null, null).Dias);

        var frases = ServicoGanhoDoCiclo.Frases(ganho, Ciclo(), refeita, Textos, hoje);
        Assert.Equal("O lote está ganhando 1,1 kg por dia (pesagem de 10 de setembro).", frases[0]);
        Assert.Equal("Faltam 38 dias para ficar pronto, em 19 de novembro.", frases[1]);
        Assert.StartsWith("Está ganhando menos que o plano (1,4 kg por dia)", frases[2], StringComparison.Ordinal);
        // A última pesagem foi há 32 dias: passou dos 30
        Assert.Equal("Hora de pesar o lote: a última pesagem foi em 10 de setembro.", frases[3]);
        Assert.DoesNotContain(frases, f => f.Contains("GMD", StringComparison.Ordinal));

        var avisos = ServicoGanhoDoCiclo.Avisos(ganho, ServicoProjecao.Projetar(Ciclo(), Fases, P, null, null), refeita, P, hoje);
        Assert.Contains(avisos, a => a.StartsWith("GMD real de 1,1 kg/dia em 40 dias", StringComparison.Ordinal));
        Assert.Contains(avisos, a => a.Contains("abaixo de 85%", StringComparison.Ordinal));
        Assert.Contains(avisos, a => a.Contains("19 de novembro", StringComparison.Ordinal) && a.Contains("26 de outubro", StringComparison.Ordinal));
    }

    [Fact]
    public void SemPesagem_ECedoDemais_NaoMedem()
    {
        var nada = ServicoGanhoDoCiclo.Medir(Ciclo(), Fases, P, [Pesou(-5, 370m)], new DateOnly(2026, 8, 5));
        Assert.Null(nada.Pesagem);
        Assert.Null(nada.Ajustado);
        var plano = ServicoProjecao.Projetar(Ciclo(), Fases, P, null, null);
        Assert.Equal(["O lote ainda não foi pesado no curral. A pesagem a partir de 15 de agosto mostra quanto ele está ganhando.",
            "Próxima pesagem: 31 de agosto."], ServicoGanhoDoCiclo.Frases(nada, Ciclo(), plano, Textos, new DateOnly(2026, 8, 5)));

        // Dez dias depois da entrada a balança erra mais que o ganho: pesou, mas não mede
        var cedo = ServicoGanhoDoCiclo.Medir(Ciclo(), Fases, P, [Pesou(10, 395m)], new DateOnly(2026, 8, 12));
        Assert.True(cedo.Cedo);
        Assert.Null(cedo.Ajustado);
        Assert.Equal(["Pesado em 11 de agosto, com 395 kg em média. Ainda é cedo para medir o ganho: a pesagem a partir de 15 de agosto mostra.",
            "Próxima pesagem: 10 de setembro."], ServicoGanhoDoCiclo.Frases(cedo, Ciclo(), plano, Textos, new DateOnly(2026, 8, 12)));
        Assert.Empty(ServicoGanhoDoCiclo.Avisos(cedo, plano, plano, P, new DateOnly(2026, 8, 12)));
        // O trato segue o peso pesado mais o ganho do plano
        Assert.Equal(395m + 1.4m * 2, cedo.PesoEm(new DateOnly(2026, 8, 13), 1.4m));
        Assert.Null(cedo.PesoEm(new DateOnly(2026, 8, 10), 1.4m));
    }

    [Fact]
    public void PelaData_OPesoNaSaida_NoRitmoMedido()
    {
        var saida = Entrada.AddDays(100);
        var ganho = ServicoGanhoDoCiclo.Medir(Ciclo(saida, 1.2m), Fases, P, [Pesou(50, 440m)], new DateOnly(2026, 9, 25));

        Assert.Equal((1.2m, false), (ganho.GmdReal!.Value, ganho.Abaixo));
        Assert.Equal((saida, 1.2m), (ganho.Ajustado!.DataSaida!.Value, ganho.Ajustado.GmdKg));
        var refeita = ServicoProjecao.Projetar(ganho.Ajustado, Fases, P, null, null);
        Assert.Equal(500m, refeita.PesoFinalKg);
        Assert.Equal("No dia da saída, 9 de novembro, deve estar com 500 kg.",
            ServicoGanhoDoCiclo.Frases(ganho, Ciclo(saida, 1.2m), refeita, Textos, new DateOnly(2026, 9, 25))[1]);
    }

    [Fact]
    public void JaChegouAoPeso_ENaoGanhou_EODescontoDoJejum()
    {
        var hoje = new DateOnly(2026, 10, 5);
        var pronto = ServicoGanhoDoCiclo.Medir(Ciclo(), Fases, P, [Pesou(60, 505m)], hoje);
        Assert.True(pronto.Pronto);
        Assert.Equal(Entrada.AddDays(60), pronto.Ajustado!.DataSaida);
        Assert.Contains("O lote já chegou ao peso de saída: pode vender.",
            ServicoGanhoDoCiclo.Frases(pronto, Ciclo(), ServicoProjecao.Projetar(pronto.Ajustado, Fases, P, null, null), Textos, hoje));

        var parado = ServicoGanhoDoCiclo.Medir(Ciclo(), Fases, P, [Pesou(20, 375m)], hoje);
        Assert.True(parado.SemGanho);
        Assert.Null(parado.Ajustado);
        Assert.StartsWith("O lote não ganhou peso desde a entrada (pesagem de 21 de agosto)",
            ServicoGanhoDoCiclo.Frases(parado, Ciclo(), ServicoProjecao.Projetar(Ciclo(), Fases, P, null, null), Textos, hoje)[0], StringComparison.Ordinal);

        // 4% de enchimento: 437,5 kg na balança valem 420 kg; ganho de 1 kg por dia
        var jejum = ServicoGanhoDoCiclo.Medir(Ciclo(), Fases, P.Com(("desconto_jejum_pct", 4m)), [Pesou(40, 437.5m)], hoje);
        Assert.Equal((420m, 1m), (jejum.PesoKg!.Value, jejum.GmdReal!.Value));
    }

    [Fact]
    public void Trato_DepoisDaPesagem_SegueOPesoPesado()
    {
        var ganho = ServicoGanhoDoCiclo.Medir(Ciclo(), Fases, P, [Pesou(40, 424m)], new DateOnly(2026, 10, 1));
        var dia = new DateOnly(2026, 9, 15);
        // Cinco dias depois da pesagem: 424 + 5 × 1,1
        Assert.Equal(429.5m, ServicoTrato.Sugerir(Ciclo(), 20, Fases, [], dia, null, null, P, ganho).PesoKg);
        // Sem a pesagem, a curva do plano: 380 + 45 × 1,4
        Assert.Equal(443m, ServicoTrato.Sugerir(Ciclo(), 20, Fases, [], dia, null, null, P).PesoKg);
    }

    // ------------------------------------------------------------------ carência

    private static EventoSaude Remedio(long id, Guid lote, DateOnly data, int? carencia, TipoSaude tipo = TipoSaude.Tratamento, decimal? custo = null) =>
        new(id, lote, "Garrotes", tipo, data, "Antibiótico", null, null, custo, null, null) { CarenciaDias = carencia };

    [Fact]
    public void Carencia_ValeAteODiaDaLiberacao_PegaAMaisLonga()
    {
        var dia = new DateOnly(2026, 11, 1);
        var curta = Remedio(1, Lote, dia, 10);
        var longa = Remedio(2, Lote, dia.AddDays(2), 30);
        EventoSaude[] eventos = [curta, longa, Remedio(3, Guid.NewGuid(), dia, 90), Remedio(4, Lote, dia, null)];

        Assert.Equal(dia.AddDays(32), longa.LiberaEm);
        Assert.Same(curta, ServicoSaude.CarenciaAberta(eventos, Lote, dia.AddDays(1)));
        Assert.Same(longa, ServicoSaude.CarenciaAberta(eventos, Lote, dia.AddDays(5)));
        Assert.Same(longa, ServicoSaude.CarenciaAberta(eventos, Lote, dia.AddDays(31)));
        // No dia da liberação já pode; o remédio dado depois do dia da venda não segura
        Assert.Null(ServicoSaude.CarenciaAberta(eventos, Lote, dia.AddDays(32)));
        Assert.Null(ServicoSaude.CarenciaAberta(eventos, Lote, dia.AddDays(-1)));
    }

    [Fact]
    public void Carencia_Validar()
    {
        Assert.Empty(ServicoSaude.ValidarCarencia(TipoSaude.Vacina, null));
        Assert.Empty(ServicoSaude.ValidarCarencia(TipoSaude.Vermifugo, 35));
        Assert.Equal("Informe os dias da bula, de 1 a 365.", ServicoSaude.ValidarCarencia(TipoSaude.Tratamento, 0)["Carencia"]);
        Assert.Equal("Informe os dias da bula, de 1 a 365.", ServicoSaude.ValidarCarencia(TipoSaude.Tratamento, 2.5m)["Carencia"]);
        Assert.Equal("Informe os dias da bula, de 1 a 365.", ServicoSaude.ValidarCarencia(TipoSaude.Tratamento, 366)["Carencia"]);
        Assert.Equal("A carência vale para vacina, vermífugo ou remédio.", ServicoSaude.ValidarCarencia(TipoSaude.Doenca, 10)["Carencia"]);
    }

    // ------------------------------------------------------------------ saída

    private static readonly Guid CicloId = Guid.NewGuid();

    private static CicloConfinamento Encerrado(decimal? reposicao = null) =>
        new(CicloId, Guid.Empty, Ciclo() with { ReposicaoReais = reposicao }, StatusCiclo.Encerrado, "Garrotes", "Curral 1", [], DateTimeOffset.UnixEpoch)
        { EncerradoEm = Entrada.AddDays(110) };

    private static Venda Vendeu(DateOnly data, int animais, decimal? peso, decimal valor, Guid? lote = null) =>
        new(0, lote ?? Lote, "Garrotes", data, animais, peso, null, valor, null, false);

    private static Trato Tratou(DateOnly data, params ItemDoTrato[] itens) =>
        new(0, CicloId, new NovoTrato(data, FaseDieta.Terminacao, 20, new LeituraDoTrato(1, 3, null, 0, true), 1m, true, itens), null, DateTimeOffset.UnixEpoch);

    private static Despesa Gastou(CategoriaDespesa categoria, decimal valor, Guid? ciclo) =>
        new(0, categoria, null, valor, Entrada, null, null) { CicloId = ciclo };

    [Fact]
    public void Resultado_SomaOQueFoiLancadoNoTempoDaEngorda()
    {
        var hoje = new DateOnly(2026, 12, 4);
        Venda[] vendas = [Vendeu(new(2026, 10, 30), 5, 480m, 15000m), Vendeu(new(2026, 11, 19), 15, 500m, 48000m),
            Vendeu(new(2026, 7, 1), 1, 300m, 2000m), Vendeu(new(2026, 11, 1), 3, 450m, 9000m, Guid.NewGuid())];
        Trato[] tratos = [Tratou(Entrada, new ItemDoTrato(1, 1000m), new ItemDoTrato(2, 200m)), Tratou(Entrada.AddDays(1), new ItemDoTrato(1, 1000m))];
        var precos = new Dictionary<long, decimal?> { [1] = 0.10m, [2] = null };
        Despesa[] despesas = [Gastou(CategoriaDespesa.Reposicao, 60000m, CicloId), Gastou(CategoriaDespesa.Frete, 1500m, CicloId),
            Gastou(CategoriaDespesa.Medicamentos, 300m, CicloId), Gastou(CategoriaDespesa.Outros, 999m, Guid.NewGuid()),
            Gastou(CategoriaDespesa.Reposicao, 5000m, null)];
        EventoSaude[] saude = [Remedio(1, Lote, new(2026, 9, 1), null, custo: 500m), Remedio(2, Lote, new(2026, 7, 15), null, custo: 100m),
            Remedio(3, Guid.NewGuid(), new(2026, 9, 1), null, custo: 200m)];

        var r = ServicoSaida.Resultado(Encerrado(), vendas, tratos, precos, despesas, saude, 2800m, P);

        Assert.Equal((new DateOnly(2026, 11, 19), 110, 20, 63000m), (r.Encerrada, r.Dias, r.CabecasVendidas, r.Receita));
        // Peso de saída: média das vendas pesadas (5 × 480 e 15 × 500)
        Assert.Equal((495m, 1.05m, 103.1m), (r.PesoSaidaKg!.Value, r.GmdReal!.Value, r.ArrobasProduzidas!.Value));
        Assert.Equal([new GastoDaEngorda("Gado magro", 60000m), new GastoDaEngorda("Comida do cocho", 200m), new GastoDaEngorda("Remédios e vacinas", 800m),
            new GastoDaEngorda("Frete", 1500m)],
            r.Gastos);
        Assert.Equal((62500m, 500m, false, true), (r.TotalGastos, r.Saldo, r.ReposicaoDoPlano, r.ComidaSemPreco));

        var frases = ServicoSaida.Frases(r, Textos, hoje);
        Assert.Equal("A engorda acabou em 19 de novembro, depois de 110 dias no curral.", frases[0]);
        Assert.Equal($"Vendeu 20 cabeças por {Numeros.Reais(63000m)}.", frases[1]);
        Assert.Equal("Saíram com 495 kg em média: ganharam 1,1 kg por dia.", frases[2]);
        Assert.StartsWith($"Gastos lançados: {Numeros.Reais(62500m)} (gado magro, {Numeros.Reais(60000m)}; comida do cocho", frases[3], StringComparison.Ordinal);
        Assert.Equal($"Sobraram {Numeros.Reais(500m)} na engorda.", frases[4]);
        Assert.Equal(Textos.ResultadoComidaSemPreco, frases[5]);
    }

    [Fact]
    public void Resultado_SemACompraLancada_UsaOPlano_SemVenda()
    {
        var r = ServicoSaida.Resultado(Encerrado(), [], [], new Dictionary<long, decimal?>(), [], [], 2800m, P);

        Assert.Equal([new GastoDaEngorda("Gado magro", 56000m)], r.Gastos);
        Assert.True(r.ReposicaoDoPlano);
        Assert.Equal((0, (decimal?)null), (r.CabecasVendidas, r.PesoSaidaKg));
        var frases = ServicoSaida.Frases(r, Textos, new DateOnly(2026, 12, 4));
        Assert.Contains(Textos.ResultadoSemVenda, frases);
        Assert.Contains(Textos.ResultadoReposicaoPlano, frases);
        Assert.DoesNotContain(frases, f => f.StartsWith("Faltaram", StringComparison.Ordinal));
    }
}
