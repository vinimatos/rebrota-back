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

    // O mesmo pasto, o mesmo id (dois lotes no mesmo pasto)
    private static readonly Dictionary<string, Guid> Pastos = [];

    private static LoteResumo Lote(int quantidade, string? pasto = null, bool curral = false) => new()
    {
        Id = Guid.NewGuid(), Nome = "Lote", Quantidade = quantidade,
        AreaId = pasto is null ? null : Pastos.TryGetValue(pasto, out var id) ? id : Pastos[pasto] = Guid.NewGuid(),
        AreaNome = pasto, CurralId = curral ? Guid.NewGuid() : null, CurralNome = curral ? "Curral 1" : null,
    };

    private static NumeroNoPainel Rebanho(int lotes, params LoteResumo[] doLote) =>
        Servico.Visao(Entradas() with
        {
            Rebanho = new EntradasRebanho(new LotacaoDaArea(doLote.Sum(l => l.Quantidade), 90, lotes, 0), 2, 40, null, null, GadoNoLugar.DosLotes(doLote)),
        }).Numeros.Single(n => n.Numero == NumeroPainel.Rebanho);

    [Fact]
    public void Rebanho_QuantosLotesEQuantosEmCadaPasto_DoMaiorParaOMenor()
    {
        // Os garrotes e os bezerros em pastos diferentes; dois lotes no mesmo pasto somam
        var r = Rebanho(3, Lote(36, "Baixada"), Lote(30, "Pasto da Palma"), Lote(20, "Pasto da Palma"));

        Assert.Equal(("86 animais", "em 3 lotes"), (r.Valor, r.Detalhe));
        Assert.Equal([new LinhaDoNumero("50", "Pasto da Palma"), new LinhaDoNumero("36", "Baixada")], r.Linhas);
        Assert.Equal("em 1 lote", Rebanho(1, Lote(12, "Baixada")).Detalhe);
    }

    [Fact]
    public void Rebanho_ConfinamentoESemLugar_TemLinhaPropria()
    {
        var r = Rebanho(3, Lote(40, "Baixada"), Lote(25, curral: true), Lote(5));

        Assert.Equal([new LinhaDoNumero("40", "Baixada"), new LinhaDoNumero("25", "Confinamento"), new LinhaDoNumero("5", "Sem pasto marcado")], r.Linhas);
    }

    [Fact]
    public void Rebanho_MaisDeTresLugares_OsDoisMaioresEORestoJunto()
    {
        var r = Rebanho(5, Lote(40, "A"), Lote(30, "B"), Lote(10, "C"), Lote(5, "D"), Lote(1, "E"));

        Assert.Equal([new LinhaDoNumero("40", "A"), new LinhaDoNumero("30", "B"), new LinhaDoNumero("16", "Mais 3 lugares")], r.Linhas);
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
