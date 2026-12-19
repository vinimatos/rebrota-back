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

    [Fact]
    public void Validar_CompraDeOutro_PedeQualInsumo()
    {
        Assert.Equal(FormularioRacao.ErroOutroSemNome, ServicoEstoque.ValidarCompra(" ", 1560, 4368, Hoje, Hoje, TipoSuplemento.Outro)["Nome"]);
        Assert.Empty(ServicoEstoque.ValidarCompra("DDG", 1560, 4368, Hoje, Hoje, TipoSuplemento.Outro));
        Assert.Empty(ServicoEstoque.ValidarCompra(null, 1560, 4368, Hoje, Hoje, TipoSuplemento.ProteicoEnergetico));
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

    [Fact]
    public void Validade_SemValidadeNaCompra_NaoHaOQueMostrar()
    {
        var s = Assert.Single(Servico.Calcular([Compra(10, 1, 30000, 15000)], [], [Comendo()], Hoje));

        Assert.Empty(s.Validades);
    }

    [Fact]
    public void Validade_VaiVencerAntesDeAcabar_DizQuantoSobra()
    {
        // 52 sacos de 30 kg em 1/11, vencem em 1/12; 30 kg por dia: 480 comidos, ficam 1.080; até 1/12 comem 420, sobram 660
        var compra = new CompraRacao(1, BoiForte, 1560, 4368, new DateOnly(2026, 11, 1), KgSaco: 30, VenceEm: new DateOnly(2026, 12, 1));
        var consumo = new ConsumoRacao(BoiForte, 30m / 64, 64, new DateOnly(2026, 11, 1), null);
        var v = Assert.Single(Assert.Single(Servico.Calcular([compra], [], [consumo], Hoje)).Validades);

        Assert.Equal(NivelValidade.VaiSobrar, v.Nivel);
        Assert.True(v.Alerta);
        Assert.Equal(1080m, v.KgNoEstoque);
        Assert.Equal(660m, v.KgQueVence);
        Assert.Equal("No ritmo de hoje, cerca de 660 kg (22 sacos de 30 kg) da compra de 1 de novembro vão vencer em 1 de dezembro sem ser usados. "
            + "Dá para dar mais, passar para outro lote ou segurar a próxima compra.", v.Frase);
    }

    [Fact]
    public void Validade_OQueVencePrimeiroEComidoPrimeiro()
    {
        // 3.000 kg em 1/10 (vence em 1/3/2027) e 1.000 kg em 1/11 (vence em 25/11); 20 kg por dia desde 1/10: 940 comidos, ficam 3.060.
        // A de novembro vence primeiro: foi a comida primeiro e restam 60 kg dela, que acabam em 3 dias. Da de outubro restam 3.000:
        // até 1/3 (104 dias) comem 2.080, 60 deles da de novembro; sobram 980
        var outubro = new CompraRacao(1, BoiForte, 3000, 3000, new DateOnly(2026, 10, 1), VenceEm: new DateOnly(2027, 3, 1));
        var novembro = new CompraRacao(2, BoiForte, 1000, 1000, new DateOnly(2026, 11, 1), VenceEm: new DateOnly(2026, 11, 25));
        var consumo = new ConsumoRacao(BoiForte, 0.2m, 100, new DateOnly(2026, 10, 1), null);
        var s = Assert.Single(Servico.Calcular([outubro, novembro], [], [consumo], Hoje));

        Assert.Equal(3060m, s.SaldoKg);
        Assert.Collection(s.Validades,
            v =>
            {
                Assert.Equal(2, v.CompraId);
                Assert.Equal(NivelValidade.AcabaAntes, v.Nivel);
                Assert.False(v.Alerta);
                Assert.Equal(60m, v.KgNoEstoque);
                Assert.Equal("A compra de 1 de novembro vence em 25 de novembro: no ritmo de hoje, acaba antes.", v.Frase);
            },
            v =>
            {
                Assert.Equal(1, v.CompraId);
                Assert.Equal(NivelValidade.VaiSobrar, v.Nivel);
                Assert.Equal(980m, v.KgQueVence);
            });
    }

    [Fact]
    public void Validade_CompraJaComida_NaoAparece()
    {
        // A compra de outubro (vence em 1/11) já foi toda comida: o que há hoje é da compra de novembro, sem validade
        var outubro = new CompraRacao(1, BoiForte, 1000, 1000, new DateOnly(2026, 10, 1), VenceEm: new DateOnly(2026, 11, 1));
        var novembro = Compra(11, 1, 5000, 2500);
        var s = Assert.Single(Servico.Calcular([outubro, novembro], [], [new ConsumoRacao(BoiForte, 1m, 100, new DateOnly(2026, 10, 1), null)], Hoje));

        Assert.Empty(s.Validades);
    }

    [Fact]
    public void Validade_VencidaESemConsumo()
    {
        var vencida = new CompraRacao(1, BoiForte, 600, 600, new DateOnly(2026, 9, 1), VenceEm: new DateOnly(2026, 11, 10));
        var v = Assert.Single(Assert.Single(Servico.Calcular([vencida], [], [], Hoje)).Validades);
        Assert.Equal(NivelValidade.Vencida, v.Nivel);
        Assert.Equal("600 kg da compra de 1 de setembro venceram em 10 de novembro. Confira antes de dar ao gado.", v.Frase);

        var parada = vencida with { VenceEm = new DateOnly(2027, 1, 10) };
        v = Assert.Single(Assert.Single(Servico.Calcular([parada], [], [], Hoje)).Validades);
        Assert.Equal(NivelValidade.SemConsumo, v.Nivel);
        Assert.Equal("600 kg da compra de 1 de setembro vencem em 10 de janeiro de 2027, e nenhum lote está comendo agora.", v.Frase);
    }

    [Fact]
    public void PeloTamanhoDoLote_DescontaOsAnimaisDeCadaPeriodo()
    {
        // 100 animais a 2 kg desde 1/10; vendeu 40 em 1/11 (60 animais hoje). Antes: 60 × 2 × 47 dias = 5.640 kg comidos.
        // Agora: 100 × 2 × 31 (outubro) + 60 × 2 × 16 (novembro) = 8.120 kg
        var venda = new MudancaDeTamanho(new DateOnly(2026, 11, 1), 100, 60);
        var pedacos = ServicoEstoque.PeloTamanhoDoLote(Comendo(), 60, [venda], Hoje).ToList();
        Assert.Equal([(100, new DateOnly(2026, 10, 1), (DateOnly?)new DateOnly(2026, 11, 1)), (60, new DateOnly(2026, 11, 1), null)],
            pedacos.Select(p => (p.Animais, p.Desde, p.Ate)));
        var s = Assert.Single(Servico.Calcular([Compra(10, 1, 30000, 15000)], [], pedacos, Hoje));
        Assert.Equal(30000m - 8120m, s.SaldoKg);
        // O consumo de hoje continua com os 60 de hoje
        Assert.Equal(120m, s.ConsumoKgDia);
    }

    [Fact]
    public void PeloTamanhoDoLote_SoAsMudancasDentroDoPeriodoDividem()
    {
        var inicio = new DateOnly(2026, 10, 1);
        // Sem histórico: um pedaço só, com os animais de hoje
        Assert.Equal(60, Assert.Single(ServicoEstoque.PeloTamanhoDoLote(Comendo(), 60, [], Hoje)).Animais);
        // Mudança antes de começar a comer: o lote já tinha o tamanho novo, um pedaço só
        var antes = new MudancaDeTamanho(new DateOnly(2026, 9, 1), 100, 80);
        var p = Assert.Single(ServicoEstoque.PeloTamanhoDoLote(Comendo(), 80, [antes], Hoje));
        Assert.Equal((80, inicio, (DateOnly?)null), (p.Animais, p.Desde, p.Ate));
        // Parou de comer antes da mudança: o período todo com o tamanho de antes dela
        var parou = Assert.Single(ServicoEstoque.PeloTamanhoDoLote(Comendo(ate: new DateOnly(2026, 10, 20)), 60,
            [new MudancaDeTamanho(new DateOnly(2026, 11, 1), 100, 60)], Hoje));
        Assert.Equal((100, (DateOnly?)new DateOnly(2026, 10, 20)), (parou.Animais, parou.Ate));
        // Mudança depois de hoje não divide; duas no mesmo dia valem pela última; o último pedaço fica com os animais de hoje
        var mudancas = new[]
        {
            new MudancaDeTamanho(new DateOnly(2026, 10, 10), 100, 90), new MudancaDeTamanho(new DateOnly(2026, 10, 10), 90, 85),
            new MudancaDeTamanho(new DateOnly(2026, 11, 5), 85, 70), new MudancaDeTamanho(new DateOnly(2026, 12, 1), 70, 50),
        };
        var pedacos = ServicoEstoque.PeloTamanhoDoLote(Comendo(), 70, mudancas, Hoje).ToList();
        Assert.Equal([(100, inicio), (85, new DateOnly(2026, 10, 10)), (70, new DateOnly(2026, 11, 5))], pedacos.Select(x => (x.Animais, x.Desde)));
        Assert.Null(pedacos[^1].Ate);
    }

    [Fact]
    public void PeloTamanhoDoLote_LancadoDepoisComDiaDeAntesFicaNoLugarCerto()
    {
        // 100 animais; a edição de 5/11 tirou 10 (vendidos); em 10/11 lançou a morte de 1 animal em 20/10. O registro da
        // morte diz "90 → 89" (o número do dia em que foi lançada), mas em 20/10 o lote tinha 100: ficou com 99 até 5/11
        var mudancas = new[]
        {
            new MudancaDeTamanho(new DateOnly(2026, 11, 5), 100, 90), new MudancaDeTamanho(new DateOnly(2026, 10, 20), 90, 89),
        };
        var pedacos = ServicoEstoque.PeloTamanhoDoLote(Comendo(), 89, mudancas, Hoje).ToList();
        Assert.Equal([(100, new DateOnly(2026, 10, 1)), (99, new DateOnly(2026, 10, 20)), (89, new DateOnly(2026, 11, 5))],
            pedacos.Select(x => (x.Animais, x.Desde)));

        // Corrigiu o número em 10/11 (30 → 32: eram 32 desde o começo) e só depois disse que entraram 3 em 1/11: a correção
        // vale desde o começo, e a entrada, desde 1/11
        var depois = new[]
        {
            new MudancaDeTamanho(new DateOnly(2026, 11, 10), 30, 32, Correcao: true), new MudancaDeTamanho(new DateOnly(2026, 11, 1), 32, 35),
        };
        Assert.Equal([(32, new DateOnly(2026, 10, 1)), (35, new DateOnly(2026, 11, 1))],
            ServicoEstoque.PeloTamanhoDoLote(Comendo(), 35, depois, Hoje).Select(x => (x.Animais, x.Desde)));
    }

    [Fact]
    public void PeloTamanhoDoLote_CorrecaoDoNumeroNaoDivide()
    {
        var inicio = new DateOnly(2026, 10, 1);
        // Cadastrou 1.200 por engano e corrigiu para 1.000 em 10/11: o lote sempre teve 1.000, um pedaço só
        var corrigiu = new MudancaDeTamanho(new DateOnly(2026, 11, 10), 1200, 1000, Correcao: true);
        var p = Assert.Single(ServicoEstoque.PeloTamanhoDoLote(Comendo(), 1000, [corrigiu], Hoje));
        Assert.Equal((1000, inicio, (DateOnly?)null), (p.Animais, p.Desde, p.Ate));

        // 50 no começo; vendeu 10 em 10/10 (ficou 40 na conta); corrigiu para 42 em 20/10 (eram 42 desde a venda); morreu 1
        // em 1/11. A correção troca o número do período da venda, sem abrir outro
        var mudancas = new[]
        {
            new MudancaDeTamanho(new DateOnly(2026, 10, 10), 50, 40), new MudancaDeTamanho(new DateOnly(2026, 10, 20), 40, 42, Correcao: true),
            new MudancaDeTamanho(new DateOnly(2026, 11, 1), 42, 41),
        };
        var pedacos = ServicoEstoque.PeloTamanhoDoLote(Comendo(), 41, mudancas, Hoje).ToList();
        Assert.Equal([(50, inicio), (42, new DateOnly(2026, 10, 10)), (41, new DateOnly(2026, 11, 1))], pedacos.Select(x => (x.Animais, x.Desde)));

        // A correção antes da primeira mudança vale desde o começo
        var antes = new[] { new MudancaDeTamanho(new DateOnly(2026, 10, 5), 60, 55, Correcao: true), new MudancaDeTamanho(new DateOnly(2026, 11, 1), 55, 45) };
        Assert.Equal([(55, inicio), (45, new DateOnly(2026, 11, 1))],
            ServicoEstoque.PeloTamanhoDoLote(Comendo(), 45, antes, Hoje).Select(x => (x.Animais, x.Desde)));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("2026-11-17", null)]
    [InlineData("2026-11-16", "A validade não pode ser antes do dia da compra.")]
    [InlineData("2031-11-23", "Confira a validade: até 5 anos depois da compra.")]
    public void Validade_DaCompraAteCincoAnos(string? venceEm, string? erro) =>
        Assert.Equal(erro, ServicoEstoque.ErroDaValidade(venceEm is null ? null : DateOnly.Parse(venceEm, System.Globalization.CultureInfo.InvariantCulture),
            Hoje, Frases.Padrao.Estoque));
}
