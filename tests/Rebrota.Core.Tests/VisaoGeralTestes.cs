using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>O alto do Início: os números grandes, a faixa de atenção e o financeiro do ano.</summary>
public class VisaoGeralTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 7);
    private static readonly ServicoPainelGerencial Servico = new(Frases.Padrao);
    private static readonly FrasesPainel Textos = Frases.Padrao.Painel;

    private static PontoDeAtencao Ponto(RecursoAtencao recurso, int gravidade, string rotulo, string onde) =>
        new(recurso, gravidade, Guid.NewGuid(), onde, rotulo, "Vimos", "Por quê", "Conferir", Hoje, OrigemDado.Satelite);

    private static FonteDaFazenda Comida(DateOnly? de, bool naoAcaba = false, string? semDado = null) =>
        new(TipoFonte.Comida, "Silagem", OrigemDado.Produtor, null, null, de, de, naoAcaba, semDado, null, "/");

    private static RelatorioAnual Gastos(decimal dezembro, decimal resto = 100) =>
        new(Hoje.Year, [.. Enumerable.Range(1, 12).Select(m => new MesFinanceiro(m, m == 12 ? dezembro : resto, 0, 0))], [], []);

    private static EntradasPainel Entradas(int animais = 86, int areasEmAtencao = 0, RelatorioAnual? gastos = null, decimal vendas = 5000,
        FonteDaFazenda? comida = null, bool comDinheiro = true, bool comGado = true, IReadOnlyList<PontoDeAtencao>? pontos = null) => new(
        Hoje,
        new EntradasPastagens(6, areasEmAtencao, true, 3, 3, 0),
        new EntradasAgua(2, new RepresaNoPainel("Açude", "Boa", false), Hoje, null),
        comGado ? new EntradasRebanho(new LotacaoDaArea(animais, 90, animais == 0 ? 0 : 3, 0), 3, 40, null, null) : null,
        comDinheiro && comGado ? new EntradasFinanceiro(gastos ?? Gastos(4850), vendas) : null,
        comGado ? new EntradasPlanejamento("A comida dá até janeiro.", null, null, true, comida ?? Comida(Hoje.AddDays(45))) : null,
        pontos ?? []);

    [Fact]
    public void OsQuatroNumerosDoProdutor_ComValorELink()
    {
        var v = Servico.Visao(Entradas());
        Assert.Equal([NumeroPainel.Despesas, NumeroPainel.Rebanho, NumeroPainel.Pastos, NumeroPainel.Autonomia], v.Numeros.Select(n => n.Numero));
        Assert.Equal(["R$ 4.850,00", "86 animais", "Como nos outros anos", "45 dias"], v.Numeros.Select(n => n.Valor));
        Assert.Equal([Textos.VerDespesas, Textos.VerRebanho, Textos.VerPastagens, Textos.VerPrevisao], v.Numeros.Select(n => n.Acao));
        Assert.DoesNotContain(v.Numeros, n => n.Falta);
    }

    [Theory]
    [InlineData(1, "em 1 lote")]
    [InlineData(2, "em 2 lotes")]
    [InlineData(6, "em 6 lotes")]
    public void Rebanho_QuantosAnimaisEEmQuantosLotes(int lotes, string detalhe)
    {
        var r = Servico.Visao(Entradas() with { Rebanho = new EntradasRebanho(new LotacaoDaArea(86, 90, lotes, 0), 2, 40, null, null) })
            .Numeros.Single(n => n.Numero == NumeroPainel.Rebanho);

        Assert.Equal(("86 animais", detalhe), (r.Valor, r.Detalhe));
    }

    [Fact]
    public void SemDado_FaltaLancarELevaACadastrar()
    {
        var v = Servico.Visao(Entradas(animais: 0, gastos: Gastos(0, 0), vendas: 0));
        var despesas = v.Numeros[0];
        Assert.True(despesas.Falta);
        Assert.Equal((Textos.LancarDespesa, DestinoPainel.NovaDespesa), (despesas.Acao, despesas.Destino));
        // Sem rebanho, a autonomia também depende de cadastrar o lote
        Assert.All(v.Numeros.Where(n => n.Numero is NumeroPainel.Rebanho or NumeroPainel.Autonomia),
            n => Assert.Equal((null, DestinoPainel.NovoLote), (n.Valor, n.Destino)));
        // Nada lançado no ano: o financeiro convida a lançar, sem gráfico
        Assert.Equal((null, DestinoPainel.NovaDespesa, 0), (v.Financeiro!.Frase, v.Financeiro.Destino, v.Financeiro.Barras.Count));

        var semConta = Servico.Visao(Entradas(comida: Comida(null, semDado: "falta o estoque"))).Numeros.Single(n => n.Numero == NumeroPainel.Autonomia);
        Assert.Equal((null, Textos.InformarComida), (semConta.Valor, semConta.Acao));
    }

    [Fact]
    public void MesSemGastoMasAnoComGasto_MostraZero()
    {
        var despesas = Servico.Visao(Entradas(gastos: Gastos(0))).Numeros[0];
        Assert.Equal("R$ 0,00", despesas.Valor);
    }

    [Theory]
    [InlineData(0, "Como nos outros anos", "Nenhum mais seco que o normal nesta época do ano")]
    [InlineData(1, "1 de 6 pastos", "mais seco que nos outros anos, nesta época")]
    [InlineData(2, "2 de 6 pastos", "mais secos que nos outros anos, nesta época")]
    public void CondicaoDosPastos_DizQuantosEComparadoComQue(int emAtencao, string valor, string detalhe)
    {
        // "2 de 6 secos" não dizia de quê nem comparado com quê (na seca todo pasto está seco)
        var pastos = Servico.Visao(Entradas(areasEmAtencao: emAtencao)).Numeros.Single(n => n.Numero == NumeroPainel.Pastos);
        Assert.Equal(("Pastos pelo satélite", valor, detalhe), (pastos.Rotulo, pastos.Valor, pastos.Detalhe));
    }

    [Fact]
    public void TodoNumeroComValor_TemODetalheQueExplica()
    {
        var v = Servico.Visao(Entradas(comDinheiro: false));
        Assert.Equal("Açude, a mais baixa das 2 represas", v.Numeros.Single(n => n.Numero == NumeroPainel.Agua).Detalhe);
        Assert.Equal("se não chover, com o que tem hoje", v.Numeros.Single(n => n.Numero == NumeroPainel.Autonomia).Detalhe);
        Assert.Equal("Comida para o gado", v.Numeros.Single(n => n.Numero == NumeroPainel.Autonomia).Rotulo);
    }

    [Fact]
    public void Autonomia_SemComidaDeVolume_MostraOSuplementoSemContarOPasto()
    {
        // O produtor no pasto com proteico-energético via "Falta lançar" mesmo com o suplemento lançado
        var proteico = new FonteDaFazenda(TipoFonte.Complemento, "Proteico-energético", OrigemDado.Estimativa, null, null,
            Hoje.AddDays(40), Hoje.AddDays(41), false, null, null, "/");
        var n = Numero(null, Conta(suplemento: proteico));
        Assert.Equal(("Comida para o gado", "40 dias", Textos.VerPrevisao), (n.Rotulo, n.Valor, n.Acao));
        Assert.Equal("do suplemento (Proteico-energético), sem contar o pasto", n.Detalhe);
        // Com a comida de volume, o número é o dela; sem nada, falta lançar
        Assert.Equal("se não chover, com o que tem hoje", Numero(Comida(Hoje.AddDays(45)), null).Detalhe);
        Assert.Equal((null, Textos.InformarComida), (Numero(null, null).Valor, Numero(null, null).Acao));
        Assert.Equal((null, Textos.InformarComida), (Numero(null, Conta()).Valor, Numero(null, Conta()).Acao));
    }

    [Fact]
    public void Autonomia_SuplementoQueAcabouPelaConta_DizOQueFazer()
    {
        var acabou = new FonteDaFazenda(TipoFonte.Complemento, "Proteico-energético", OrigemDado.Estimativa, "0 kg", null, Hoje, Hoje, false, null, null, "/");
        var n = Numero(null, Conta(suplemento: acabou));
        Assert.Equal((Textos.Acabou, "Proteico-energético, pela conta do estoque: conte o que tem ou lance a compra"), (n.Valor, n.Detalhe));
    }

    [Fact]
    public void Autonomia_ComidaGuardadaQueNinguemCome_ESoPasto()
    {
        var silagem = new ComidaGuardada("Silagem", 30000, 45);
        // Nada sendo comido: os dias da silagem guardada para o rebanho no pasto
        var guardada = Numero(null, Conta(guardadas: [silagem]));
        Assert.Equal(("45 dias", "da comida guardada, para o rebanho no pasto (nenhum lote come ainda)"), (guardada.Valor, guardada.Detalhe));
        // Com o suplemento no cocho, o número é o dele e a silagem vem no detalhe
        var proteico = new FonteDaFazenda(TipoFonte.Complemento, "Proteico-energético", OrigemDado.Estimativa, null, null,
            Hoje.AddDays(34), Hoje.AddDays(34), false, null, null, "/");
        var comSuplemento = Numero(null, Conta(suplemento: proteico, guardadas: [silagem]));
        Assert.Equal("34 dias", comSuplemento.Valor);
        Assert.Equal("do suplemento (Proteico-energético), sem contar o pasto. Guardada, sem lote comendo: Silagem (30.000 kg, cerca de 45 dias).",
            comSuplemento.Detalhe);
        // Só sal mineral: "Só pasto", e não os dias do sal como se fossem de comida
        var sal = new FonteDaFazenda(TipoFonte.Complemento, "Sal mineral", OrigemDado.Estimativa, null, null,
            Hoje.AddDays(131), Hoje.AddDays(131), false, null, null, "/");
        var soPasto = Numero(null, Conta(noPastoCom: sal));
        Assert.Equal(("Só pasto", "com sal mineral; meça o capim para saber até quando dá"), (soPasto.Valor, soPasto.Detalhe));
    }

    private static AutonomiaDaFazenda Conta(FonteDaFazenda? suplemento = null, FonteDaFazenda? noPastoCom = null,
        IReadOnlyList<ComidaGuardada>? guardadas = null) => new(null, null, [], [], [], suplemento, noPastoCom, guardadas);

    private static NumeroNoPainel Numero(FonteDaFazenda? volume, AutonomiaDaFazenda? conta) => Servico.Visao(Entradas() with
    {
        Planejamento = new("A comida dá.", null, null, true, volume, conta),
    }).Numeros.Single(n => n.Numero == NumeroPainel.Autonomia);

    [Fact]
    public void Autonomia_ComidaQueNaoAcabaOuJaAcabou()
    {
        string? Valor(FonteDaFazenda f) => Servico.Visao(Entradas(comida: f)).Numeros.Single(n => n.Numero == NumeroPainel.Autonomia).Valor;
        Assert.Equal(Textos.NaoAcabaCurta, Valor(Comida(null, naoAcaba: true)));
        Assert.Equal(Textos.Acabou, Valor(Comida(Hoje.AddDays(-3))));
        Assert.Equal(Textos.UmDia, Valor(Comida(Hoje.AddDays(1))));
    }

    [Fact]
    public void Vaqueiro_AguaNoLugarDasDespesas_SemFinanceiro()
    {
        var v = Servico.Visao(Entradas(comDinheiro: false));
        Assert.Equal([NumeroPainel.Agua, NumeroPainel.Rebanho, NumeroPainel.Pastos, NumeroPainel.Autonomia], v.Numeros.Select(n => n.Numero));
        Assert.Equal("Boa", v.Numeros[0].Valor);  // a água: o selo da represa
        Assert.Null(v.Financeiro);
        // Quem não vê o gado: água e pastos
        Assert.Equal([NumeroPainel.Agua, NumeroPainel.Pastos], Servico.Visao(Entradas(comGado: false)).Numeros.Select(n => n.Numero));
    }

    [Fact]
    public void Atencao_OMaisGravePrimeiro_PedidoDeAjudaNaoConta()
    {
        Assert.Equal((0, Textos.AlertasNenhum), (Servico.Visao(Entradas()).Atencao.Total, Servico.Visao(Entradas()).Atencao.Frase));
        var a = Servico.Visao(Entradas(pontos: [
            Ponto(RecursoAtencao.Pasto, 2, "Mais seco que o normal", "Pasto da Palma"),
            Ponto(RecursoAtencao.Saude, 4, "Dose atrasada", "Garrotes"),
            Ponto(RecursoAtencao.Contribuicao, 0, "Sua ajuda melhora a conta", "Açude"),
        ])).Atencao;
        Assert.Equal((2, 4, "Dose atrasada: Garrotes, e mais 1."), (a.Total, a.Gravidade, a.Frase));
        Assert.Equal("Mais seco que o normal: Pasto da Palma.",
            Servico.Visao(Entradas(pontos: [Ponto(RecursoAtencao.Pasto, 2, "Mais seco que o normal", "Pasto da Palma")])).Atencao.Frase);
    }

    [Fact]
    public void Financeiro_GastosEVendasDoAno_ComOsUltimosMesesNoGrafico()
    {
        var f = Servico.Visao(Entradas()).Financeiro!;
        Assert.Equal("Gastos em 2026: R$ 5.950,00. Vendas: R$ 5.000,00.", f.Frase);
        Assert.Equal(ServicoPainelGerencial.MesesNoGrafico, f.Barras.Count);
        Assert.Equal(("dez", 4850m), (f.Barras[^1].Rotulo, f.Barras[^1].Total));
        Assert.Equal(5, f.Barras[0].Mes);
        // Em março, só os meses do ano até março
        var marco = Servico.Visao(Entradas() with { Hoje = new DateOnly(2026, 3, 10) }).Financeiro!;
        Assert.Equal([1, 2, 3], marco.Barras.Select(b => b.Mes));
    }
}
