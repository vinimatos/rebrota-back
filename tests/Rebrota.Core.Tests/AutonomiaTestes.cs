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
        Assert.Equal((TipoFonte.Comida, "Comida guardada", "54 a 60 dias"), (comida.Tipo, comida.Rotulo, comida.Destaque));
        Assert.Equal("12 jan a 18 jan 2027", comida.Detalhe);
        Assert.Equal(SituacaoDaResposta.Folga, comida.Situacao);
        Assert.Equal(TipoFonte.Agua, agua.Tipo);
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
        Assert.Equal((TipoFonte.Comida, "Suplemento", "41 dias", "Até 30 dez", SituacaoDaResposta.Folga),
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
}
