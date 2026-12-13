using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class EstoqueTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ServicoEstoque Servico = new(Frases.Padrao);
    private static readonly ProdutoRacao BoiForte = new(TipoSuplemento.ProteicoEnergetico, "Boi Forte");

    private static CompraRacao Compra(int mes, int dia, decimal kg, decimal valor, ProdutoRacao? produto = null) =>
        new(dia, produto ?? BoiForte, kg, valor, new DateOnly(2026, mes, dia));

    // 100 animais comendo 2 kg por dia desde 1/10: 200 kg por dia
    private static ConsumoRacao Comendo(ProdutoRacao? produto = null, DateOnly? ate = null) =>
        new(produto ?? BoiForte, 2m, 100, new DateOnly(2026, 10, 1), ate);

    [Fact]
    public void Calcular_CompraMenosOQueOsLotesComemEAteQuandoDa()
    {
        // 30.000 kg em 1/10, 47 dias × 200 kg = 9.400 kg comidos: sobram 20.600, que dão 103 dias
        var s = Assert.Single(Servico.Calcular([Compra(10, 1, 30000, 15000)], [], [Comendo()], Hoje));

        Assert.Equal(20600m, s.SaldoKg);
        Assert.Equal(200m, s.ConsumoKgDia);
        Assert.Equal(new DateOnly(2027, 2, 28), s.Ate);
        Assert.Equal(0.50m, s.PrecoKg);
        Assert.Equal(NivelEstoque.Bom, s.Nivel);
        Assert.Equal("Deve ter cerca de 20.600 kg de Boi Forte. Com os lotes comendo 200 kg por dia, dá até 28 de fevereiro de 2027.", s.Frase);
    }

    [Fact]
    public void Calcular_ContagemRecomecaAConta()
    {
        // Contou 5.000 kg em 10/11: 7 dias × 200 = 1.400; sobram 3.600, 18 dias
        var s = Assert.Single(Servico.Calcular([Compra(10, 1, 30000, 15000)],
            [new ContagemRacao(1, new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, " boi forte "), 5000, new DateOnly(2026, 11, 10))], [Comendo()], Hoje));

        Assert.Equal(3600m, s.SaldoKg);
        Assert.Equal(NivelEstoque.Atencao, s.Nivel);
        Assert.Equal(new DateOnly(2026, 11, 10), s.UltimaContagem);
    }

    [Fact]
    public void Calcular_AcabouESemConsumo()
    {
        var acabou = Assert.Single(Servico.Calcular([Compra(10, 1, 5000, 2500)], [], [Comendo()], Hoje));
        var parado = Assert.Single(Servico.Calcular([Compra(10, 1, 5000, 2500)], [], [Comendo(ate: new DateOnly(2026, 10, 11))], Hoje));

        Assert.Equal(NivelEstoque.Acabou, acabou.Nivel);
        Assert.Equal("Pela conta, o estoque de Boi Forte já acabou. Conte o que tem e registre.", acabou.Frase);
        Assert.Equal(NivelEstoque.SemConsumo, parado.Nivel);
        Assert.Equal(3000m, parado.SaldoKg);
    }

    [Fact]
    public void Calcular_SoDescontaOMesmoProdutoEPrecoDaUltimaCompra()
    {
        var sal = new ProdutoRacao(TipoSuplemento.SalMineral, null);
        var lista = Servico.Calcular([Compra(9, 1, 10000, 4000), Compra(10, 1, 20000, 11000), Compra(10, 2, 1000, 3000, sal)], [], [Comendo()], Hoje);

        Assert.Equal(2, lista.Count);
        var boi = lista.Single(s => s.Produto.Chave == BoiForte.Chave);
        Assert.Equal(0.55m, boi.PrecoKg);
        Assert.Equal(1000m, lista.Single(s => s.Produto.Tipo == TipoSuplemento.SalMineral).SaldoKg);
        Assert.Equal("Sal mineral", sal.NomeNaTela);
        Assert.Equal(0.55m, ServicoEstoque.PrecoDoEstoque([Compra(9, 1, 10000, 4000), Compra(10, 1, 20000, 11000)], new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, "BOI FORTE")));
        Assert.Null(ServicoEstoque.PrecoDoEstoque([], BoiForte));
    }

    [Fact]
    public void Atencao_RacaoAcabandoViraPonto()
    {
        var estoque = Servico.Calcular([Compra(11, 10, 2000, 1000)], [], [Comendo()], Hoje);

        var ponto = Assert.Single(new ServicoAtencao().Montar([], [], Hoje, estoque));
        Assert.Equal(RecursoAtencao.Estoque, ponto.Recurso);
        Assert.Equal("Ração acabando", ponto.Rotulo);
        Assert.Equal(OrigemDado.Estimativa, ponto.Origem);
    }

    [Fact]
    public void Validar_CompraEContagem()
    {
        Assert.Empty(ServicoEstoque.ValidarCompra("Boi Forte", 30000, 15000, Hoje, Hoje));
        var erros = ServicoEstoque.ValidarCompra(new string('a', 61), 0, null, Hoje.AddDays(1), Hoje);
        Assert.Equal(["Data", "Kg", "Nome", "Valor"], erros.Keys.Order());
        Assert.Empty(ServicoEstoque.ValidarContagem(null, 0, Hoje, Hoje));
    }

    // ------------------------------------------------------------------ o que os lotes comem sem estar no estoque
    private static readonly Guid Bezerros = Guid.NewGuid();

    private static ConsumoRacao NoLote(ProdutoRacao produto, DateOnly? ate = null) =>
        new(produto, 0.47m, 64, new DateOnly(2026, 11, 1), ate, Bezerros, 7);

    [Fact]
    public void SemEstoque_FazendaQueNaoUsaOEstoque_NaoAvisa()
    {
        var semNome = new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, null);
        Assert.Empty(ServicoEstoque.SemEstoque([NoLote(semNome)], [], Hoje));
    }

    [Fact]
    public void SemEstoque_LigadoPeloTipoEPeloNome_NaoAvisa()
    {
        Assert.Empty(ServicoEstoque.SemEstoque([NoLote(new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, " boi FORTE "))], [BoiForte], Hoje));
    }

    [Fact]
    public void SemEstoque_MesmoTipoComOutroNome_SugereOProdutoDoEstoque()
    {
        // Comprou "Boi Forte" e lançou no lote o proteico sem nome: o estoque não desconta nada
        var semNome = new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, null);
        var aviso = Assert.Single(ServicoEstoque.SemEstoque([NoLote(semNome)], [BoiForte], Hoje));

        Assert.Equal((Bezerros, (long?)7, semNome), (aviso.LoteId, aviso.SuplementoId, aviso.Produto));
        Assert.Equal([BoiForte], aviso.Parecidos);
    }

    [Fact]
    public void SemEstoque_OutroTipoComNomeParecido_SugereCorrigirACompra()
    {
        // A compra foi lançada como ração, com o nome "Proteico"; o lote come proteico-energético
        var comprado = new ProdutoRacao(TipoSuplemento.Racao, "Proteico");
        var milho = new ProdutoRacao(TipoSuplemento.Racao, "Milho");
        var aviso = Assert.Single(ServicoEstoque.SemEstoque([NoLote(new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, null))], [milho, comprado], Hoje));

        Assert.Equal([comprado], aviso.Parecidos);
    }

    [Fact]
    public void SemEstoque_OQueParouOuAindaNaoComecou_NaoAvisa()
    {
        var semNome = new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, null);
        Assert.Empty(ServicoEstoque.SemEstoque([NoLote(semNome, ate: new DateOnly(2026, 11, 10))], [BoiForte], Hoje));
        Assert.Empty(ServicoEstoque.SemEstoque([NoLote(semNome) with { Desde = Hoje.AddDays(1) }], [BoiForte], Hoje));
    }

    [Fact]
    public void Calcular_CompraEmSacos_MostraOSaldoEmSacos()
    {
        // 52 sacos de 30 kg em 1/11; 64 bezerros comendo 30 kg por dia desde 1/11: 16 dias × 30 = 480 kg; sobram 1.080
        var compra = new CompraRacao(1, BoiForte, 1560, 4368, new DateOnly(2026, 11, 1), KgSaco: 30);
        var consumo = new ConsumoRacao(BoiForte, 30m / 64, 64, new DateOnly(2026, 11, 1), null);
        var s = Assert.Single(Servico.Calcular([compra], [], [consumo], Hoje));

        Assert.Equal(1080m, s.SaldoKg);
        Assert.Equal(30m, s.KgSaco);
        Assert.StartsWith("Deve ter cerca de 1.080 kg (36 sacos de 30 kg) de Boi Forte.", s.Frase);
    }
}
