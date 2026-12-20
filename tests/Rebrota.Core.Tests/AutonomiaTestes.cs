using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Autonomia da fazenda: comida de volume x complemento, represa, cisterna, poço, o que falta e a faixa com o ganho de peso.</summary>
public sealed class AutonomiaTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);
    private static readonly Guid Fazenda = Guid.NewGuid();
    private static readonly ServicoAutonomia Regra = new();
    private static readonly ServicoRepresa Agua = new(Frases.Padrao, new ConfiguracaoRepresa(), new ConfiguracaoGado());

    private static SituacaoEstoque Estoque(TipoSuplemento tipo, decimal saldo, decimal porDia) =>
        new(new ProdutoRacao(tipo, null), saldo, porDia, porDia > 0 ? Hoje.AddDays((int)Math.Floor(saldo / porDia)) : null, null, NivelEstoque.Bom, null, "");

    private static AutonomiaDaFazenda Calcular(IReadOnlyList<SituacaoEstoque>? estoque = null, IReadOnlyList<SituacaoRepresa>? represas = null,
        IReadOnlyList<FonteDeAgua>? fontes = null, Func<int, double>? fator = null) =>
        Regra.Calcular(Fazenda, estoque ?? [], represas ?? [], fontes ?? [], [], [], fator ?? (_ => 1.0), (lotes, _) => lotes.Sum(l => l.Quantidade) * 50.0, Hoje);

    [Fact]
    public void Comida_EhAVolumeQueAcabaPrimeiro_EOComplementoQueAcabaAntesAparece()
    {
        var a = Calcular([Estoque(TipoSuplemento.Silagem, 4000, 100), Estoque(TipoSuplemento.Palma, 9000, 150), Estoque(TipoSuplemento.Proteinado, 300, 20)]);
        Assert.Equal("Silagem", a.Comida!.Nome);
        Assert.Equal(Hoje.AddDays(40), a.Comida.Ate);
        Assert.Equal(["Proteinado"], a.ComplementosAntes.Select(c => c.Nome));
        Assert.Contains("40 dias", Regra.Faixa(a.Comida, Hoje));
    }

    [Fact]
    public void Faixa_DataMaisCedoComOGanhoDePeso()
    {
        var a = Calcular([Estoque(TipoSuplemento.Feno, 6000, 100)], fator: dias => 1 + dias / 600.0);
        Assert.Equal(Hoje.AddDays(60), a.Comida!.Ate);
        Assert.Equal(Hoje.AddDays(54), a.Comida.De);
        Assert.Equal("de 54 a 60 dias (de 12 de janeiro de 2027 a 18 de janeiro de 2027)", Regra.Faixa(a.Comida, Hoje));
    }

    [Fact]
    public void Agua_RepresaCisternaEPoco_EOQueFalta()
    {
        var lote = new LoteBebendo(Guid.NewGuid(), "Garrotes", 40, null);
        var represa = new SituacaoRepresa(Guid.NewGuid(), "Açude", NivelAgua.Atencao, "", [], null, Hoje, null, true, 40, [], Hoje.AddDays(90), Hoje.AddDays(120));
        var cisterna = new Estrutura(1, TipoEstrutura.Cisterna, "Cisterna", null, null, null, null, 16000, 50, Hoje);
        var poco = new Estrutura(2, TipoEstrutura.Poco, "Poço", null, null, null, null);
        var semNivel = new Estrutura(3, TipoEstrutura.CaixaDagua, "Caixa", null, null, null, null);
        var a = Calcular(represas: [represa], fontes: [new(cisterna, [lote with { Quantidade = 2 }]), new(poco, [lote]), new(semNivel, [lote])]);
        // 8000 litros, 2 animais x 50 litros = 100 por dia: 80 dias, antes do açude
        Assert.Equal("Cisterna", a.Agua!.Nome);
        Assert.Equal(Hoje.AddDays(80), a.Agua.Ate);
        Assert.True(a.Fontes.Single(f => f.Nome == "Poço").NaoAcaba);
        Assert.Contains(a.Falta, f => f.StartsWith("Caixa", StringComparison.Ordinal));
    }

    [Fact]
    public void Agua_FundoQueNaoSeUsaSaiDaConta()
    {
        var lote = new LoteBebendo(Guid.NewGuid(), "Garrotes", 2, null);
        // 16000 litros, metade cheia, um quarto no fundo: sobram 4000 litros úteis, 100 por dia = 40 dias
        var cisterna = new Estrutura(1, TipoEstrutura.Cisterna, "Cisterna", null, null, null, null, 16000, 50, Hoje, 25);
        var a = Calcular(fontes: [new(cisterna, [lote])]);
        Assert.Equal(Hoje.AddDays(40), a.Agua!.Ate);
        Assert.Contains("sem o fundo", a.Agua.Tem);
        // Nível abaixo do fundo: nada para usar, a água já acabou na conta
        Assert.Equal(0, (cisterna with { NivelPct = 10 }).LitrosUteis);
        Assert.Equal(8000, (cisterna with { FundoPct = null }).LitrosUteis);
    }

    [Fact]
    public void Resposta_CurtaParaOCelular_DiasEmDestaque_DatasEmbaixo_EOQueAcabaPrimeiro()
    {
        var lote = new LoteBebendo(Guid.NewGuid(), "Garrotes", 2, null);
        var cisterna = new Estrutura(1, TipoEstrutura.Cisterna, "Cisterna", null, null, null, null, 16000, 50, Hoje);
        var a = Calcular([Estoque(TipoSuplemento.Feno, 6000, 100)], fontes: [new(cisterna, [lote])], fator: dias => 1 + dias / 600.0);
        var resposta = Regra.Resposta(a, Hoje);
        var (comida, agua) = (resposta[0], resposta[1]);
        Assert.Equal((ParteDaResposta.Comida, "Comida guardada", "54 a 60 dias"), (comida.Tipo, comida.Rotulo, comida.Destaque));
        Assert.Equal("12 jan a 18 jan 2027", comida.Detalhe);
        Assert.Equal(SituacaoDaResposta.Folga, comida.Situacao);
        Assert.Equal(ParteDaResposta.Agua, agua.Tipo);
        // O que acaba antes leva a nota com o nome; o outro, não
        var primeiro = resposta.Single(l => l.Nota is not null);
        Assert.EndsWith("acaba primeiro", primeiro.Nota);
        Assert.Single(resposta, l => l.Nota is null);

        // Sem dado: "Falta lançar" e o que lançar, em amarelo de pendência; acabando em menos de 15 dias, urgente
        var vazio = Regra.Resposta(Calcular(), Hoje);
        Assert.All(vazio, l => Assert.Equal((SituacaoDaResposta.Pendente, "Falta lançar"), (l.Situacao, l.Destaque)));
        Assert.Equal(["O que o gado come e o estoque", "Onde cada lote bebe"], vazio.Select(l => l.Detalhe));
        var curta = Regra.Resposta(Calcular([Estoque(TipoSuplemento.Silagem, 1000, 100)]), Hoje)[0];
        Assert.Equal((SituacaoDaResposta.Urgente, "10 dias", "Até 29 nov", "Silagem acaba primeiro"),
            (curta.Situacao, curta.Destaque, curta.Detalhe, curta.Nota));
    }

    [Fact]
    public void SemDado_SemNumero_EPontosQuandoAcabaEmMenosDe30Dias()
    {
        var vazio = Calcular();
        Assert.Null(vazio.Comida);
        Assert.Contains("falta", Regra.FrasesDoCartao(vazio, Hoje).Comida);
        var curta = Calcular([Estoque(TipoSuplemento.Silagem, 1000, 100)]);
        var ponto = Assert.Single(Regra.Pontos(curta, Hoje));
        Assert.Equal((RecursoAtencao.Autonomia, 4), (ponto.Recurso, ponto.Gravidade));
        Assert.Empty(Regra.Pontos(Calcular([Estoque(TipoSuplemento.Silagem, 10000, 100)]), Hoje));
    }

    [Fact]
    public void Suplemento_SemComidaDeVolume_ATelaMostraOSuplemento_EAContaDaSecaNao()
    {
        // Gado no pasto com proteico-energético (1.207 kg, 29,4 kg por dia): o caso que pedia "silagem, palma ou feno"
        var a = Calcular([Estoque(TipoSuplemento.ProteicoEnergetico, 1207, 29.4m)]);
        Assert.Null(a.Comida);
        Assert.Equal(("Proteico-energético", Hoje.AddDays(41)), (a.Suplemento!.Nome, a.Suplemento.Ate));
        Assert.Same(a.Suplemento, a.ComidaNaTela);
        // A frase do cartão diz que é o suplemento e que ele não substitui o capim
        var frase = Regra.FrasesDoCartao(a, Hoje).Comida;
        Assert.StartsWith("O suplemento (Proteico-energético) dá 41 dias", frase);
        Assert.Contains("não substitui o capim", frase);
        // O lado da comida na resposta: "Suplemento", os dias e a nota do pasto (sem "Falta lançar")
        var lado = Regra.Resposta(a, Hoje)[0];
        Assert.Equal((ParteDaResposta.Comida, "Suplemento", "41 dias", "Até 30 dez", SituacaoDaResposta.Folga),
            (lado.Tipo, lado.Rotulo, lado.Destaque, lado.Detalhe, lado.Situacao));
        Assert.Equal("Proteico-energético acaba primeiro", lado.Nota);
        // Com uma água que acaba antes, a nota do suplemento lembra o pasto
        var lote = new LoteBebendo(Guid.NewGuid(), "Garrotes", 2, null);
        var caixa = new Estrutura(1, TipoEstrutura.CaixaDagua, "Caixa", null, null, null, null, 2000, 100, Hoje);
        var comAgua = Regra.Resposta(Calcular([Estoque(TipoSuplemento.ProteicoEnergetico, 1207, 29.4m)], fontes: [new(caixa, [lote])]), Hoje);
        Assert.Equal(("Proteico-energético, com o gado no pasto", "Caixa acaba primeiro"), (comAgua[0].Nota, comAgua[1].Nota));
        // Fora das contas da seca: sem ponto da autonomia (o estoque já avisa quando acaba) e sem seca longa
        Assert.Empty(Regra.Pontos(Calcular([Estoque(TipoSuplemento.ProteicoEnergetico, 200, 29.4m)]), Hoje));
        Assert.Empty(new ServicoSecaLonga(Frases.Padrao).Testar(a, Hoje));
        // Com comida de volume, a comida é ela e o suplemento não aparece no lugar dela
        var comSilagem = Calcular([Estoque(TipoSuplemento.Silagem, 4000, 100), Estoque(TipoSuplemento.ProteicoEnergetico, 1207, 29.4m)]);
        Assert.Equal("Silagem", comSilagem.ComidaNaTela!.Nome);
        Assert.Null(comSilagem.Suplemento);
        Assert.Equal("Comida guardada", Regra.Resposta(comSilagem, Hoje)[0].Rotulo);
    }

    [Fact]
    public void Montar_LoteComSuplementoLancadoNaoPedeSilagem_SoOLoteSemNada()
    {
        var garrotes = Guid.NewGuid();
        var proteico = new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, null);
        var entradas = new EntradasAutonomia(Fazenda, Hoje,
            [new CompraRacao(1, proteico, 1560, 4368, Hoje.AddDays(-20))], [],
            [new ConsumoRacao(proteico, 1.4m, 21, Hoje.AddDays(-10), null, garrotes)], [], [], [],
            [new LoteNaConta(new LoteBebendo(garrotes, "Garrotes", 21, 300m), null, null),
                new LoteNaConta(new LoteBebendo(Guid.NewGuid(), "Bezerros", 10, null), null, null)]);
        var a = Regra.Montar(entradas, new ServicoEstoque(Frases.Padrao), Agua);
        Assert.Equal("Proteico-energético", a.Suplemento!.Nome);
        var comida = a.Falta.Where(f => f.Contains("come", StringComparison.Ordinal)).ToList();
        Assert.Equal(["Lance o que o lote Bezerros come no cocho: silagem, palma, feno, ração ou suplemento."], comida);
    }

    [Fact]
    public void SalMineralEUreia_NaoViramDiasDeComida_OGadoEstaSoNoPasto()
    {
        // Só sal mineral no cocho: não é comida, então nada de "131 dias de comida"
        var a = Calcular([Estoque(TipoSuplemento.SalMineral, 500, 3.8m)]);
        Assert.Null(a.ComidaNaTela);
        Assert.Equal("Sal mineral", a.NoPastoCom!.Nome);
        Assert.StartsWith("O gado está só no pasto com sal mineral.", Regra.FrasesDoCartao(a, Hoje).Comida);
        var lado = Regra.Resposta(a, Hoje)[0];
        // O rótulo não diz "Comida guardada": não há comida guardada
        Assert.Equal(("Comida do gado", "Só pasto", "Com sal mineral", "Meça o capim para a conta", SituacaoDaResposta.Pendente),
            (lado.Rotulo, lado.Destaque, lado.Detalhe, lado.Nota, lado.Situacao));
        // A ureia pura também não
        var ureia = new SituacaoEstoque(new ProdutoRacao(TipoSuplemento.Outro, "Ureia pecuária"), 100, 1, Hoje.AddDays(100), null, NivelEstoque.Bom, null, "");
        var soUreia = Calcular([ureia]);
        Assert.Null(soUreia.Suplemento);
        Assert.Equal("Ureia pecuária", soUreia.NoPastoCom!.Nome);
        // Com o proteico-energético, o suplemento é ele, mesmo com o sal acabando antes
        var comProteico = Calcular([Estoque(TipoSuplemento.SalMineral, 100, 3.8m), Estoque(TipoSuplemento.ProteicoEnergetico, 1207, 29.4m)]);
        Assert.Equal("Proteico-energético", comProteico.Suplemento!.Nome);
        Assert.Null(comProteico.NoPastoCom);
    }

    [Fact]
    public void Montar_LoteComendoProdutoSemEstoque_PedeACompraOuAContagem()
    {
        var (garrotes, vacas, bezerros) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var proteinado = new ProdutoRacao(TipoSuplemento.Proteinado, null);
        var proteico = new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, null);
        var boiForte = new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, "Boi Forte");
        var entradas = new EntradasAutonomia(Fazenda, Hoje,
            [new CompraRacao(1, proteico, 1000, 3000, Hoje.AddDays(-5))], [],
            [new ConsumoRacao(proteinado, 1, 20, Hoje.AddDays(-10), null, garrotes), new ConsumoRacao(proteinado, 1, 30, Hoje.AddDays(-10), null, vacas),
                new ConsumoRacao(boiForte, 1, 10, Hoje.AddDays(-10), null, bezerros),
                // O que o lote já parou de comer não conta
                new ConsumoRacao(new ProdutoRacao(TipoSuplemento.Racao, null), 1, 10, Hoje.AddDays(-30), Hoje.AddDays(-20), bezerros)], [], [], [],
            [new LoteNaConta(new LoteBebendo(garrotes, "Garrotes", 20, null), null, null), new LoteNaConta(new LoteBebendo(vacas, "Vacas", 30, null), null, null),
                new LoteNaConta(new LoteBebendo(bezerros, "Bezerros", 10, null), null, null)]);
        var a = Regra.Montar(entradas, new ServicoEstoque(Frases.Padrao), Agua);
        Assert.Contains("Lance a compra ou a contagem de Proteinado: os lotes Garrotes e Vacas comem, mas o estoque não tem.", a.Falta);
        Assert.Contains("Boi Forte: o lote Bezerros come, mas o estoque não tem com esse nome. Se for Proteico-energético, use o mesmo nome no que o lote come; se não, lance a compra ou a contagem.", a.Falta);
        Assert.DoesNotContain(a.Falta, f => f.Contains("Ração", StringComparison.Ordinal));
    }

    [Fact]
    public void Montar_SilagemGuardadaQueNenhumLoteCome_AvisaEEstimaOsDias()
    {
        var garrotes = Guid.NewGuid();
        var silagem = new ProdutoRacao(TipoSuplemento.Silagem, null);
        var proteico = new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, null);
        EntradasAutonomia Entradas(decimal demanda, IReadOnlyList<ReservaNoCampo>? campo = null) => new(Fazenda, Hoje,
            [new CompraRacao(1, silagem, 30000, 6000, Hoje.AddDays(-30)), new CompraRacao(2, proteico, 1207, 3000, Hoje)], [],
            [new ConsumoRacao(proteico, 1.4m, 21, Hoje, null, garrotes)], [], [], [],
            [new LoteNaConta(new LoteBebendo(garrotes, "Garrotes", 21, 300m), null, null)], campo,
            DemandaKgSecoDia: demanda, MateriaSeca: new Dictionary<string, decimal> { [CodigosIngrediente.SilagemSorgo] = 30.82m, [CodigosIngrediente.Palma] = 11m });

        // 30.000 kg × 30,82% ÷ 147 kg de matéria seca por dia = 62 dias. A conta da seca continua só com a comida comida.
        var a = Regra.Montar(Entradas(147), new ServicoEstoque(Frases.Padrao), Agua);
        Assert.Null(a.Comida);
        var guardada = Assert.Single(a.Guardadas!);
        Assert.Equal(("Silagem", 30000m, (int?)62, false), (guardada.Nome, guardada.Kg, guardada.Dias, guardada.SemPeso));
        Assert.Equal(["Silagem: 30.000 kg guardados, que nenhum lote come ainda. Daria cerca de 62 dias de comida ao rebanho no pasto."],
            Regra.LinhasGuardadas(a));
        // O cartão mostra o suplemento e lembra a silagem guardada
        Assert.EndsWith("Guardada, sem lote comendo: Silagem (30.000 kg, cerca de 62 dias).", Regra.FrasesDoCartao(a, Hoje).Comida);

        // Sem o peso dos lotes, não dá para estimar: diz o que falta
        var semPeso = Regra.Montar(Entradas(0), new ServicoEstoque(Frases.Padrao), Agua);
        Assert.Equal(["Silagem: 30.000 kg guardados, que nenhum lote come ainda. Para saber quantos dias dá, informe o peso dos lotes."],
            Regra.LinhasGuardadas(semPeso));
        Assert.EndsWith("Guardada, sem lote comendo: Silagem (30.000 kg).", Regra.FrasesDoCartao(semPeso, Hoje).Comida);

        // A palma no campo que ninguém come também é guardada, e a linha diz quanto é do campo
        var palma = new ReservaNoCampo(1, TipoReserva.Palma, "Palmal", null, null, 20, Hoje.AddDays(-10), 0);
        var comPalma = Regra.Montar(Entradas(147, [palma]) with
        {
            Compras = [new CompraRacao(1, silagem, 30000, 6000, Hoje.AddDays(-30)), new CompraRacao(2, proteico, 1207, 3000, Hoje),
                new CompraRacao(3, new ProdutoRacao(TipoSuplemento.Palma, null), 20000, 0, Hoje.AddDays(-10))],
        }, new ServicoEstoque(Frases.Padrao), Agua);
        var linhaPalma = Regra.LinhasGuardadas(comPalma)[1];
        Assert.Equal("Palma: 20.000 kg guardados, que nenhum lote come ainda. Daria cerca de 14 dias de comida ao rebanho no pasto. Inclui 20.000 kg ainda no campo. A palma não pode ser a única comida do rebanho.",
            linhaPalma);
    }

    [Fact]
    public void Resposta_SemComidaSendoComida_MostraOsDiasDaGuardada()
    {
        var a = new AutonomiaDaFazenda(null, null, [], [], [], Guardadas: [new ComidaGuardada("Silagem", 30000, 62), new ComidaGuardada("Feno", 2000, null)]);
        Assert.Equal(62, a.DiasGuardada);
        var lado = Regra.Resposta(a, Hoje)[0];
        Assert.Equal(("Comida guardada", "Cerca de 62 dias", "Para o rebanho no pasto", "Nenhum lote come ainda", SituacaoDaResposta.Folga),
            (lado.Rotulo, lado.Destaque, lado.Detalhe, lado.Nota, lado.Situacao));
        Assert.Equal("A comida guardada daria cerca de 62 dias ao rebanho no pasto. Nenhum lote come ainda.",
            Regra.FrasesDoCartao(a, Hoje).Comida);
        // Fora das contas da seca: a comida da conta continua vazia
        Assert.Null(a.Comida);
        Assert.Empty(Regra.Pontos(a, Hoje));
    }

    [Fact]
    public void EstoqueQueAcabou_JaAcabouEmVezDeFaltaLancar_SoSemOutraComidaComDias()
    {
        // O consumo passou do estoque: pela conta, acabou (o estoque diz "conte o que tem e registre")
        static SituacaoEstoque Acabou(TipoSuplemento tipo, decimal porDia) =>
            new(new ProdutoRacao(tipo, null), 0, porDia, null, null, NivelEstoque.Acabou, null, "");
        const string conte = "pela conta, já acabou. Se ainda tem, conte e registre; se comprou, lance a compra.";

        // Só o proteico, e ele acabou: a tela diz que acabou e o que fazer, sem "Falta lançar"
        var a = Calcular([Acabou(TipoSuplemento.ProteicoEnergetico, 29.4m)]);
        Assert.Equal(("Proteico-energético", Hoje), (a.Suplemento!.Nome, a.Suplemento.Ate));
        Assert.Contains($"Proteico-energético: {conte}", a.Falta);
        var cartao = Regra.FrasesDoCartao(a, Hoje);
        Assert.Equal("Pela conta, o suplemento (Proteico-energético) já acabou: conte o que tem ou lance a compra.", cartao.Comida);
        Assert.Null(cartao.Primeiro);
        var lado = Regra.Resposta(a, Hoje)[0];
        Assert.Equal(("Suplemento", "Já acabou", "Pela conta", "Conte o que tem ou lance a compra", SituacaoDaResposta.Urgente),
            (lado.Rotulo, lado.Destaque, lado.Detalhe, lado.Nota, lado.Situacao));
        // A linha do balanço não fica "sem dado": diz que acabou
        var linha = Assert.Single(a.Fontes);
        Assert.Null(linha.SemDado);
        Assert.True(ServicoAutonomia.JaAcabou(linha, Hoje));
        Assert.Equal("pela conta, já acabou", Regra.Faixa(linha, Hoje));

        // A silagem que acabou: a comida da conta é ela, sem ponto da autonomia (o ponto do estoque já pede a contagem)
        var silagem = Calcular([Acabou(TipoSuplemento.Silagem, 300)]);
        Assert.Equal(Hoje, silagem.Comida!.De);
        Assert.Equal("Pela conta, a comida guardada (Silagem) já acabou: conte o que tem ou lance a compra.", Regra.FrasesDoCartao(silagem, Hoje).Comida);
        Assert.Empty(Regra.Pontos(silagem, Hoje));

        // Com outra comida com dias, a resposta é ela; o que acabou fica no que falta
        var comPalma = Calcular([Acabou(TipoSuplemento.Silagem, 300), Estoque(TipoSuplemento.Palma, 8000, 200)]);
        Assert.Equal(("Palma", Hoje.AddDays(40)), (comPalma.Comida!.Nome, comPalma.Comida.Ate));
        Assert.Contains($"Silagem: {conte}", comPalma.Falta);
        // A silagem acabou e o proteico dá 41 dias: o suplemento continua na tela
        var comProteico = Calcular([Acabou(TipoSuplemento.Silagem, 300), Estoque(TipoSuplemento.ProteicoEnergetico, 1207, 29.4m)]);
        Assert.Null(comProteico.Comida);
        Assert.Equal(Hoje.AddDays(41), comProteico.Suplemento!.Ate);
    }

    [Fact]
    public void Montar_JuntaEstoqueLotesEFontes()
    {
        var lote = Guid.NewGuid();
        var outro = Guid.NewGuid();
        var silagem = new ProdutoRacao(TipoSuplemento.Silagem, null);
        var entradas = new EntradasAutonomia(Fazenda, Hoje,
            [new CompraRacao(1, silagem, 12000, 4800, Hoje.AddDays(-10))], [],
            [new ConsumoRacao(silagem, 15, 20, Hoje.AddDays(-10), null, lote)], [],
            [], [new Estrutura(9, TipoEstrutura.AguaEncanada, "Água da rua", null, null, null, null)],
            [new LoteNaConta(new LoteBebendo(lote, "Garrotes", 20, 350m), null, 9), new LoteNaConta(new LoteBebendo(outro, "Bezerros", 10, null), null, null)]);
        var a = Regra.Montar(entradas, new ServicoEstoque(Frases.Padrao), Agua);
        // 12000 - 15 x 20 x 10 = 9000 kg; 300 kg por dia: 30 dias
        Assert.Equal(Hoje.AddDays(30), a.Comida!.Ate);
        Assert.True(a.Agua!.NaoAcaba);
        Assert.Contains(a.Falta, f => f.Contains("Bezerros", StringComparison.Ordinal) && f.Contains("come", StringComparison.Ordinal));
        Assert.Contains(a.Falta, f => f.Contains("Bezerros", StringComparison.Ordinal) && f.Contains("bebe", StringComparison.Ordinal));
    }

    [Fact]
    public void Reserva_QuandoAPrincipalAcabaOLoteVaiParaAReserva()
    {
        // Caixa: 2000 litros úteis para 2 garrotes (100 L/dia) = 20 dias. Cisterna: 16000 litros, ninguém bebe nela hoje.
        var garrotes = Guid.NewGuid();
        var caixa = new Estrutura(1, TipoEstrutura.CaixaDagua, "Caixa", null, null, null, null, 2000, 100, Hoje);
        var cisterna = new Estrutura(2, TipoEstrutura.Cisterna, "Cisterna", null, null, null, null, 16000, 100, Hoje);
        EntradasAutonomia Entradas(long? reserva) => new(Fazenda, Hoje, [], [], [], [], [], [caixa, cisterna],
            [new LoteNaConta(new LoteBebendo(garrotes, "Garrotes", 2, 450m), null, 1, null, reserva)]);

        var sem = Regra.Montar(Entradas(null), new ServicoEstoque(Frases.Padrao), Agua);
        Assert.Equal(("Caixa", Hoje.AddDays(20)), (sem.Agua!.Nome, sem.Agua.Ate));

        var com = Regra.Montar(Entradas(2), new ServicoEstoque(Frases.Padrao), Agua);
        // A caixa acaba no dia 20 e não é mais o fim da água: os garrotes vão para a cisterna, que dá 160 dias a partir daí
        var linhaCaixa = com.Fontes.Single(f => f.Nome == "Caixa");
        Assert.True(linhaCaixa.ComReserva);
        Assert.Contains("Cisterna", linhaCaixa.Nota);
        Assert.Equal(("Cisterna", Hoje.AddDays(180)), (com.Agua!.Nome, com.Agua.Ate));
        var linhaCisterna = com.Fontes.Single(f => f.Nome == "Cisterna");
        Assert.Contains("Garrotes", linhaCisterna.Nota);
        // Ninguém bebe nela hoje: o por dia é o de quem vai chegar
        Assert.Contains("100", linhaCisterna.PorDia);
        // A reserva igual à principal não conta
        var igual = Regra.Montar(Entradas(1), new ServicoEstoque(Frases.Padrao), Agua);
        Assert.Equal("Caixa", igual.Agua!.Nome);
    }

    [Fact]
    public void Pontos_MaisCertezaDoMesmoAssunto()
    {
        // Água curta (20 dias) e um lote sem comida lançada: o ponto da água não pede comida
        var caixa = new Estrutura(1, TipoEstrutura.CaixaDagua, "Caixa", null, null, null, null, 2000, 100, Hoje);
        var entradas = new EntradasAutonomia(Fazenda, Hoje, [], [], [], [], [], [caixa],
            [new LoteNaConta(new LoteBebendo(Guid.NewGuid(), "Garrotes", 2, 450m), null, 1)]);
        var a = Regra.Montar(entradas, new ServicoEstoque(Frases.Padrao), Agua);
        var ponto = Assert.Single(Regra.Pontos(a, Hoje));
        Assert.Null(ponto.MaisCerteza);
        // Com o nível de 40 dias atrás, pede para lançar o nível
        var velho = Regra.Montar(entradas with { Estruturas = [caixa with { NivelEm = Hoje.AddDays(-40), CapacidadeLitros = 6000 }] },
            new ServicoEstoque(Frases.Padrao), Agua);
        Assert.Contains("confira", Assert.Single(Regra.Pontos(velho, Hoje)).MaisCerteza);
    }

    // Para o quadro do Pasto: 10 bois de 400 kg comem 100 kg de comida seca por dia; 10 tarefas com 1.000 kg de capim seco
    // por tarefa e 50% de uso dão 5.000 kg, 50 dias (37 a 62, com a margem da conta)
    private static LoteParaAjuste Bois(decimal? peso = 400, bool curral = false) => new(Guid.NewGuid(), "Bois", CategoriaLote.Boi, 10, peso, curral);
    private static PastoParaAjuste Capim(decimal? kg = 1000, DateOnly? medidoEm = null, string nome = "Manga") =>
        new(Guid.NewGuid(), nome, TipoArea.Pasto, 10, kg, kg is null ? null : medidoEm ?? Hoje);
    private static AjusteDeLotacao Lotacao(IReadOnlyList<LoteParaAjuste>? lotes = null, params PastoParaAjuste[] pastos) =>
        ServicoAjusteLotacao.Calcular(lotes ?? [Bois()], pastos.Length == 0 ? [Capim()] : pastos, [], AjusteLotacaoTestes.P, Hoje, null);

    [Fact]
    public void QuadroDoPasto_OsDiasDoCapimPelaContaDaLotacao_EmFaixa_ComoOsOutros()
    {
        var pasto = Regra.LadoDoPasto(Lotacao(), Hoje)!;
        Assert.Equal((ParteDaResposta.Pasto, "Pasto", "37 a 62 dias", "26 dez a 20 jan 2027", (string?)null, SituacaoDaResposta.Folga),
            (pasto.Tipo, pasto.Rotulo, pasto.Destaque, pasto.Detalhe, pasto.Nota, pasto.Situacao));
        // Pouco capim (10 dias pelo meio): urgente, como a comida e a água
        Assert.Equal(("7 a 12 dias", SituacaoDaResposta.Urgente), (Regra.LadoDoPasto(Lotacao(null, Capim(200)), Hoje)!.Destaque,
            Regra.LadoDoPasto(Lotacao(null, Capim(200)), Hoje)!.Situacao));

        // O que deixa a conta fraca vai na nota: pasto sem medida que ficou de fora, ou a medida velha
        Assert.Equal("1 pasto sem medida ficou fora da conta", Regra.LadoDoPasto(Lotacao(null, Capim(), Capim(null, nome: "Baixa")), Hoje)!.Nota);
        Assert.Equal("2 pastos sem medida ficaram fora da conta",
            Regra.LadoDoPasto(Lotacao(null, Capim(), Capim(null, nome: "Baixa"), Capim(null, nome: "Alta")), Hoje)!.Nota);
        Assert.Equal("Capim medido em 10 out: meça de novo", Regra.LadoDoPasto(Lotacao(null, Capim(medidoEm: Hoje.AddDays(-40))), Hoje)!.Nota);
        Assert.Null(Regra.LadoDoPasto(Lotacao(null, Capim(medidoEm: Hoje.AddDays(-ServicoAutonomia.DiasMedidaRecente))), Hoje)!.Nota);

        // Sem medida nenhuma: "Falta medir" a altura do capim; sem o peso dos lotes: "Falta lançar" o peso (nunca zero dias)
        var semMedida = Regra.LadoDoPasto(Lotacao(null, Capim(null)), Hoje)!;
        Assert.Equal(("Falta medir", "A altura do capim nos pastos", SituacaoDaResposta.Pendente), (semMedida.Destaque, semMedida.Detalhe, semMedida.Situacao));
        var semPeso = Regra.LadoDoPasto(Lotacao([Bois(peso: null)]), Hoje)!;
        Assert.Equal(("Falta lançar", "O peso dos lotes", SituacaoDaResposta.Pendente), (semPeso.Destaque, semPeso.Detalhe, semPeso.Situacao));
        // Todo o gado no curral, ou sem a conta: nada a dizer do pasto
        Assert.Null(Regra.LadoDoPasto(Lotacao([Bois(curral: true)]), Hoje));
        Assert.Null(Regra.LadoDoPasto(null, Hoje));
    }

    [Fact]
    public void RespostaDoInicio_OPastoEntreAComidaEAAgua_EAcabaPrimeiroSoQuandoOCapimNaoAcabaAntes()
    {
        var lote = new LoteBebendo(Guid.NewGuid(), "Garrotes", 2, null);
        var caixa = new Estrutura(1, TipoEstrutura.CaixaDagua, "Caixa", null, null, null, null, 200000, 100, Hoje);
        // Suplemento para 41 dias e água de sobra: sem o pasto, o suplemento "acaba primeiro"
        var a = Calcular([Estoque(TipoSuplemento.ProteicoEnergetico, 1207, 29.4m)], fontes: [new(caixa, [lote])]);
        Assert.Equal("Proteico-energético acaba primeiro", Regra.Resposta(a, Hoje)[0].Nota);
        // Com o capim acabando antes (37 a 62 dias), ninguém diz "acaba primeiro": o suplemento volta a lembrar o pasto
        var tres = Regra.RespostaComPasto(a, Lotacao(), Hoje);
        Assert.Equal([ParteDaResposta.Comida, ParteDaResposta.Pasto, ParteDaResposta.Agua], tres.Select(l => l.Tipo));
        Assert.Equal("Proteico-energético, com o gado no pasto", tres[0].Nota);
        Assert.DoesNotContain(tres, l => l.Nota?.EndsWith("acaba primeiro", StringComparison.Ordinal) == true);
        // Com capim de sobra, o suplemento segue acabando primeiro
        Assert.Equal("Proteico-energético acaba primeiro", Regra.RespostaComPasto(a, Lotacao(null, Capim(10000)), Hoje)[0].Nota);
        // Sem a conta da lotação: a mesma resposta da tela da seca, com dois quadros
        Assert.Equal(Regra.Resposta(a, Hoje), Regra.RespostaComPasto(a, null, Hoje));

        // Gado só no pasto com sal mineral: com o quadro do Pasto ao lado, a comida não repete "Meça o capim"
        var soPasto = Regra.RespostaComPasto(Calcular([Estoque(TipoSuplemento.SalMineral, 500, 3.8m)]), Lotacao(null, Capim(null)), Hoje);
        Assert.Equal(("Só pasto", (string?)null), (soPasto[0].Destaque, soPasto[0].Nota));
        Assert.Equal("Falta medir", soPasto[1].Destaque);
    }
}
