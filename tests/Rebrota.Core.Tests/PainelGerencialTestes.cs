using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class PainelGerencialTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 7);
    private static readonly ServicoPainelGerencial Servico = new(Frases.Padrao);
    private static readonly FrasesPainel Textos = Frases.Padrao.Painel;

    private static PontoDeAtencao Ponto(RecursoAtencao recurso, int gravidade = 3) =>
        new(recurso, gravidade, Guid.NewGuid(), "Onde", "Rótulo", "Vimos", "Por quê", "Conferir", Hoje, OrigemDado.Satelite);

    private static RelatorioAnual Gastos(params GastoDoLote[] porLote) =>
        new(Hoje.Year, [.. Enumerable.Range(1, 12).Select(m => new MesFinanceiro(m, 100, m == 12 ? 250 : 0, 0))], [], porLote);

    private static EntradasPainel Entradas(IReadOnlyList<PontoDeAtencao>? pontos = null, bool comGado = true, bool comDinheiro = true) => new(
        Hoje,
        new EntradasPastagens(5, 0, true, comGado ? 3 : null, comGado ? 2 : null, 1),
        new EntradasAgua(2, new RepresaNoPainel("Açude", "Boa", false), new DateOnly(2026, 11, 30), "A água dá até março."),
        comGado ? new EntradasRebanho(new LotacaoDaArea(120, 90, 4, 0), 3, 42.5m, new DateOnly(2026, 11, 8), null) : null,
        comDinheiro ? new EntradasFinanceiro(Gastos(new GastoDoLote(null, "Da fazenda (sem lote)", 900), new GastoDoLote(Guid.NewGuid(), "Garrotes", 300)), 15_000) : null,
        comGado ? new EntradasPlanejamento("A comida guardada dá até fevereiro.", "Vedar pastos", 12.5, true) : null,
        pontos ?? []);

    [Fact]
    public void SemAtencao_OsCincoGruposNaOrdemDeSempre()
    {
        var grupos = Servico.Montar(Entradas());
        Assert.Equal([GrupoPainel.Pastagens, GrupoPainel.Agua, GrupoPainel.Rebanho, GrupoPainel.Financeiro, GrupoPainel.Planejamento],
            grupos.Select(g => g.Grupo));
        Assert.All(grupos, g => Assert.Null(g.SeloAtencao));
    }

    [Fact]
    public void AtencaoPrimeiro_OGrupoComMaisPontosVemAntes()
    {
        var grupos = Servico.Montar(Entradas([
            Ponto(RecursoAtencao.Saude), Ponto(RecursoAtencao.Rebanho), Ponto(RecursoAtencao.Agua),
            // Pedido de ajuda (gravidade 0) não é problema e não conta
            Ponto(RecursoAtencao.Contribuicao, 0), Ponto(RecursoAtencao.Pasto, 0),
        ]));
        Assert.Equal([GrupoPainel.Rebanho, GrupoPainel.Agua, GrupoPainel.Pastagens, GrupoPainel.Financeiro, GrupoPainel.Planejamento],
            grupos.Select(g => g.Grupo));
        Assert.Equal("2 pedem atenção", grupos[0].SeloAtencao);
        Assert.Equal(Textos.PedeAtencao, grupos[1].SeloAtencao);
        // O alerta do planejamento conta todos os problemas, sem os pedidos de ajuda
        Assert.Contains(grupos.Single(g => g.Grupo == GrupoPainel.Planejamento).Indicadores, i => i.Valor == "3 pontos pedem atenção");
    }

    [Fact]
    public void Vaqueiro_SemFinanceiro_EQuemNaoVeOGado_SoPastagensEAgua()
    {
        Assert.DoesNotContain(Servico.Montar(Entradas(comDinheiro: false)), g => g.Grupo == GrupoPainel.Financeiro);
        var semGado = Servico.Montar(Entradas(comGado: false, comDinheiro: false));
        Assert.Equal([GrupoPainel.Pastagens, GrupoPainel.Agua], semGado.Select(g => g.Grupo));
        // Sem o gado, a linha do descanso não aparece
        Assert.DoesNotContain(semGado[0].Indicadores, i => i.Rotulo == Textos.Descanso);
    }

    [Fact]
    public void Financeiro_SoOQueEstaLancado_SemSaldo()
    {
        var financeiro = Servico.Montar(Entradas()).Single(g => g.Grupo == GrupoPainel.Financeiro);
        Assert.Equal([("Gastos deste mês", "R$ 350,00"), ("Gastos em 2026", "R$ 1.450,00"), ("Vendas lançadas em 2026", "R$ 15.000,00"),
                      ("Lote com mais despesas", "Garrotes: R$ 300,00")],
            financeiro.Indicadores.Select(i => (i.Rotulo, i.Valor)));
        Assert.DoesNotContain(financeiro.Indicadores, i => i.Rotulo?.Contains("Saldo", StringComparison.OrdinalIgnoreCase) == true);
        // Três à vista, o resto no "Ver mais"
        Assert.Equal(3, financeiro.AVista.Count);
        Assert.Single(financeiro.Recolhidos);
    }

    [Fact]
    public void Pastagens_CondicaoDescansoEVedados()
    {
        var e = Entradas() with { Pastagens = new EntradasPastagens(5, 2, true, 1, 4, 2) };
        var pastagens = Servico.Montar(e).Single(g => g.Grupo == GrupoPainel.Pastagens);
        Assert.Equal(["2 de 5 pastos mais secos que nos outros anos, nesta época.", "4 pastos sem gado, 1 pasto com gado", "2 pastos"], pastagens.Indicadores.Select(i => i.Valor));
        Assert.All(pastagens.Indicadores, i => Assert.Equal(DestinoPainel.Pastos, i.Destino));

        var semLeitura = Servico.Montar(Entradas() with { Pastagens = new EntradasPastagens(0, 0, false, null, null, 0) })[0];
        Assert.Equal(Textos.SemLeitura, Assert.Single(semLeitura.Indicadores).Valor);
    }

    [Fact]
    public void Rebanho_AnimaisLotacaoEPeso_DatasPorExtenso()
    {
        var rebanho = Servico.Montar(Entradas()).Single(g => g.Grupo == GrupoPainel.Rebanho);
        Assert.Equal(["120 animais em 4 lotes", "3 pastos, 42,5 tarefas", "Última pesagem em 8 de novembro"], rebanho.Indicadores.Select(i => i.Valor));
        // Lote sem peso: o aviso no lugar da data
        var semPeso = Entradas() with { Rebanho = new EntradasRebanho(new LotacaoDaArea(1, null, 1, 1), 0, 0, null, 30m) };
        Assert.Equal(["1 animal em 1 lote", "1 lote sem peso", "Perto de 30 litros por dia"],
            Servico.Montar(semPeso).Single(g => g.Grupo == GrupoPainel.Rebanho).Indicadores.Select(i => i.Valor));
        // Sem lote: o convite para cadastrar
        var vazio = Entradas() with { Rebanho = new EntradasRebanho(new LotacaoDaArea(0, null, 0, 0), 0, 0, null, null) };
        Assert.Equal(DestinoPainel.NovoLote, Assert.Single(Servico.Montar(vazio).Single(g => g.Grupo == GrupoPainel.Rebanho).Indicadores).Destino);
    }

    [Fact]
    public void Planejamento_SemRebanho_ConvidaACadastrar_ESemSimulador()
    {
        var e = Entradas() with { Planejamento = new EntradasPlanejamento(null, null, null, true) };
        var planejamento = Servico.Montar(e).Single(g => g.Grupo == GrupoPainel.Planejamento);
        Assert.Equal((Frases.Padrao.Autonomia.SemRebanho, DestinoPainel.NovoLote), (planejamento.Indicadores[0].Valor, planejamento.Indicadores[0].Destino));
        Assert.DoesNotContain(planejamento.Indicadores, i => i.Destino == DestinoPainel.Simulador);
        Assert.Contains(planejamento.Indicadores, i => i.Valor == Textos.SemChuva);
    }

    [Fact]
    public void CadaRecursoDeAtencaoTemUmGrupo_MenosOPedidoDeAjuda()
    {
        foreach (var recurso in Enum.GetValues<RecursoAtencao>().Where(r => r != RecursoAtencao.Contribuicao))
            Assert.NotNull(ServicoPainelGerencial.GrupoDoRecurso(recurso));
        Assert.Null(ServicoPainelGerencial.GrupoDoRecurso(RecursoAtencao.Contribuicao));
    }
}
