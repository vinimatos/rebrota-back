using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class ComidaParaASecaTestes
{
    private static readonly ServicoComidaParaASeca Servico = new(Frases.Padrao);
    private static readonly Guid Fazenda = Guid.Parse("00000000-0000-0000-0000-0000000000aa");

    private static InvernoDoAno Ano(int ano, EstadoInverno estado, DateOnly? data = null) =>
        new(ano, estado, data, 25, null, null, null, new(ano + 1, 5, 1));

    /// <summary>Três invernos completos: a chuva pegou duas vezes em dezembro e uma em janeiro.</summary>
    private static List<InvernoDoAno> Invernos(params InvernoDoAno[] atual) =>
    [
        .. atual,
        Ano(2025, EstadoInverno.Pegou, new(2025, 12, 12)),
        Ano(2024, EstadoInverno.Pegou, new(2025, 1, 9)),
        Ano(2023, EstadoInverno.Pegou, new(2023, 12, 20)),
        Ano(2022, EstadoInverno.NaoPegou),
    ];

    [Fact]
    public void Alvo_FimDoMesEmQueAChuvaMaisPegou_ComOPrimeiroInverno()
    {
        var alvo = ServicoComidaParaASeca.Alvo(Invernos(Ano(2026, EstadoInverno.AindaNao)), EpocaDasChuvas.DoSertao, new(2026, 11, 10));
        Assert.Equal(new AlvoDaSeca(new(2026, 12, 31), 12, 2022), alvo);
    }

    [Fact]
    public void Alvo_PertoDoFimDoMesSemAChuvaPegar_VaiParaOMesSeguinte()
    {
        var alvo = ServicoComidaParaASeca.Alvo(Invernos(Ano(2026, EstadoInverno.Esperando, new(2026, 12, 10))), EpocaDasChuvas.DoSertao, new(2026, 12, 20));
        Assert.Equal(new DateOnly(2027, 1, 31), alvo!.Data);
    }

    [Fact]
    public void Alvo_ForaDaEpoca_ProximoInverno()
    {
        var alvo = ServicoComidaParaASeca.Alvo(Invernos(Ano(2026, EstadoInverno.AindaNao)), EpocaDasChuvas.DoSertao, new(2026, 7, 1));
        Assert.Equal(new DateOnly(2026, 12, 31), alvo!.Data);
    }

    [Fact]
    public void Alvo_ChuvaJaPegouOuPoucosInvernos_SemData()
    {
        Assert.Null(ServicoComidaParaASeca.Alvo(Invernos(Ano(2026, EstadoInverno.Pegou, new(2026, 11, 2))), EpocaDasChuvas.DoSertao, new(2026, 11, 20)));
        Assert.Null(ServicoComidaParaASeca.Alvo([Ano(2025, EstadoInverno.Pegou, new(2025, 12, 1)), Ano(2024, EstadoInverno.Pegou, new(2024, 12, 1))], EpocaDasChuvas.DoSertao, new(2026, 11, 10)));
    }

    [Fact]
    public void Alvo_FimDaEpocaPassou_SemData()
    {
        // Em 20 de abril a época acaba em 10 dias: não há data com folga, e a tela não inventa uma
        Assert.Null(ServicoComidaParaASeca.Alvo(Invernos(Ano(2025, EstadoInverno.Esperando, new(2026, 4, 1))), EpocaDasChuvas.DoSertao, new(2026, 4, 20)));
    }

    private static FonteDaFazenda Fonte(TipoFonte tipo, DateOnly acaba) =>
        new(tipo, tipo == TipoFonte.Agua ? "Cisterna" : "Silagem", OrigemDado.Estimativa, null, null, acaba, acaba, false, null, null, "");

    [Fact]
    public void Montar_ComAlvo_FraseDaLotacaoEAguaQueNaoChegaPioraOSelo()
    {
        var hoje = new DateOnly(2026, 11, 10);
        var alvo = new AlvoDaSeca(new(2026, 12, 31), 12, 2018);
        var conta = new AutonomiaDaFazenda(Fonte(TipoFonte.Comida, new(2027, 3, 1)), Fonte(TipoFonte.Agua, new(2026, 12, 1)), [], [], []);
        var cartao = Servico.Montar(Fazenda, hoje, alvo, new AjusteDeLotacao(), new RespostaLotacao("Até 31 de dezembro, a comida dá.", Selo.Bom, "Dá"),
            conta, ("A comida guardada dá muito.", "A água dá pouco.", null), "chance", null, chuvaPegou: false);

        Assert.Equal("Até 31 de dezembro, a comida dá.", cartao.Frase);
        Assert.Equal($"/fazenda/{Fazenda}/lotacao?ate=2026-12-31", cartao.Link);
        Assert.Equal(Selo.Critico, cartao.Selo);
        Assert.False(cartao.Pendente);
        Assert.Null(cartao.Acao);
        // De onde vem a data: explicação do método, no "Ver mais"
        Assert.Contains("desde 2018", cartao.PorQueEssaData!.Texto);
        Assert.Contains("dezembro", cartao.PorQueEssaData.Texto);
        Assert.Equal(["A comida guardada dá muito."], cartao.AVista.Select(l => l.Texto));
        // A água: a data mais cedo à vista, antes da data da conta (risco), e a faixa inteira como detalhe
        Assert.Equal("Água suficiente por 21 dias.", cartao.Agua!.Principal);
        Assert.True(cartao.Agua.Risco);
        Assert.Contains("31 de dezembro", cartao.Agua.Aviso);
        Assert.Equal("A água dá pouco.", cartao.Agua.Detalhe[0]);
        Assert.Contains("Cisterna", cartao.Agua.Detalhe[1]);
        Assert.Equal([EstadoDaParte.Pendente, EstadoDaParte.Ok, EstadoDaParte.Atencao], cartao.Partes.Select(p => p.Estado));
        // "Capim: falta medir" leva direto ao bloco da medida, aberto (#capim), e não ao alto da conta
        Assert.Equal($"/fazenda/{Fazenda}/lotacao?ate=2026-12-31#capim", cartao.Partes[0].Link);
        Assert.Contains("chance", cartao.Mais);
        Assert.Contains(cartao.Mais, m => m.Contains("Embrapa"));
    }

    [Fact]
    public void Montar_SemAlvo_FraseDaComidaGuardadaESeloPelosDias()
    {
        var hoje = new DateOnly(2026, 11, 10);
        var conta = new AutonomiaDaFazenda(Fonte(TipoFonte.Comida, hoje.AddDays(10)), null, [], [], []);
        var cartao = Servico.Montar(Fazenda, hoje, null, null, null, conta, ("A comida guardada dá 10 dias.", "Água: falta dizer.", null),
            null, null, chuvaPegou: false);

        Assert.Equal("A comida guardada dá 10 dias.", cartao.Frase);
        Assert.Equal($"/fazenda/{Fazenda}/autonomia", cartao.Link);
        Assert.Equal(Selo.Critico, cartao.Selo);
        Assert.Equal($"/fazenda/{Fazenda}/lotacao", cartao.AVista[0].Link);
        Assert.DoesNotContain(cartao.AVista, l => l.Texto == "A comida guardada dá 10 dias.");
    }

    [Fact]
    public void Montar_ChuvaPegouSemConta_SeloFaltaLancar()
    {
        var hoje = new DateOnly(2026, 12, 20);
        var cartao = Servico.Montar(Fazenda, hoje, null, null, null, new AutonomiaDaFazenda(null, null, [], [], []),
            ("Comida guardada: falta lançar.", "Água: falta dizer.", null), null, null, chuvaPegou: true);
        Assert.Equal(Selo.SemDados, cartao.Selo);
        Assert.True(cartao.Pendente);
        Assert.Equal("Falta informar", cartao.SeloTexto);
        Assert.Equal(Frases.Padrao.ComidaParaASeca.SemConta, cartao.Frase);
        Assert.Equal(Frases.Padrao.ComidaParaASeca.ChuvaPegou, cartao.AVista[0].Texto);
    }

    [Fact]
    public void Montar_SemComidaInformada_DizOQueFaltaEmVezDeZeroAZero()
    {
        var hoje = new DateOnly(2026, 12, 11);
        var alvo = new AlvoDaSeca(new(2027, 1, 31), 1, 2018);
        // Gado na conta, nenhum pasto com o capim medido e nada guardado: a lotação daria "0 a 0"
        var lotacao = new AjusteDeLotacao { DemandaKgDia = 100m, Cabecas = 22 };
        var conta = new AutonomiaDaFazenda(null, Fonte(TipoFonte.Agua, new(2027, 4, 3)), [], [], []);
        var cartao = Servico.Montar(Fazenda, hoje, alvo, lotacao,
            new RespostaLotacao("Até 31 de janeiro de 2027, a comida dá para 0 a 0 dos 22 animais.", Selo.Critico, "Falta comida"),
            conta, ("Comida guardada: falta lançar o que o gado come e o estoque para fazer a conta.", "A água dá muito.", null), null, null,
            chuvaPegou: false);

        Assert.Equal("Informe o estoque de comida.", cartao.Frase);
        Assert.DoesNotContain("0 a 0", cartao.Frase);
        Assert.Equal(Selo.SemDados, cartao.Selo);
        Assert.True(cartao.Pendente);
        Assert.Equal("Falta informar", cartao.SeloTexto);
        Assert.Equal(new LinhaDaSeca("Lançar comida guardada", $"/fazenda/{Fazenda}/autonomia"), cartao.Acao);
        // A linha da comida guardada continua, com o mesmo destino do botão
        Assert.Contains(cartao.AVista, l => l.Link == cartao.Acao!.Link && l.Texto.StartsWith("Comida guardada", StringComparison.Ordinal));
        Assert.Equal([EstadoDaParte.Pendente, EstadoDaParte.Pendente, EstadoDaParte.Ok], cartao.Partes.Select(p => p.Estado));
        Assert.False(cartao.Agua!.Risco);
    }

    [Fact]
    public void Montar_SoComSuplemento_ComidaLancadaEOQueFaltaEMedirOCapim()
    {
        var hoje = new DateOnly(2026, 12, 18);
        var alvo = new AlvoDaSeca(new(2027, 1, 31), 1, 2018);
        var lotacao = new AjusteDeLotacao { DemandaKgDia = 100m, Cabecas = 21 };
        var proteico = new FonteDaFazenda(TipoFonte.Complemento, "Proteico-energético", OrigemDado.Estimativa, null, null,
            new(2027, 1, 25), new(2027, 1, 27), false, null, null, "");
        var conta = new AutonomiaDaFazenda(null, Fonte(TipoFonte.Agua, new(2027, 4, 3)), [proteico], [], [], proteico);
        const string fraseSuplemento = "O suplemento (Proteico-energético) dá de 38 a 40 dias.";
        var cartao = Servico.Montar(Fazenda, hoje, alvo, lotacao,
            new RespostaLotacao("Até 31 de janeiro de 2027, a comida dá para 0 a 0 dos 21 animais.", Selo.Critico, "Falta comida"),
            conta, (fraseSuplemento, "A água dá muito.", null), null, null, chuvaPegou: false);

        // Não pede comida guardada: o suplemento já está lançado, falta medir o capim
        Assert.Equal(Frases.Padrao.ComidaParaASeca.SemContaSuplemento, cartao.Frase);
        Assert.Equal(new LinhaDaSeca("Medir o capim", $"/fazenda/{Fazenda}/lotacao?ate=2027-01-31#capim"), cartao.Acao);
        Assert.Contains(cartao.AVista, l => l.Texto == fraseSuplemento);
        Assert.Equal([EstadoDaParte.Pendente, EstadoDaParte.Ok, EstadoDaParte.Ok], cartao.Partes.Select(p => p.Estado));
        Assert.Equal("suplemento lançado", cartao.Partes[1].Texto);

        // Sem a data da chuva: a frase é a do suplemento, sem o botão de lançar comida
        var semAlvo = Servico.Montar(Fazenda, hoje, null, null, null, conta with { Agua = null }, (fraseSuplemento, "Água: falta dizer.", null),
            null, null, chuvaPegou: false);
        Assert.Equal(fraseSuplemento, semAlvo.Frase);
        Assert.Null(semAlvo.Acao);
    }

    [Fact]
    public void Montar_SoPastoComSal_PedeMedirOCapim_ESemAlvoDizSoPasto()
    {
        var hoje = new DateOnly(2026, 12, 18);
        var alvo = new AlvoDaSeca(new(2027, 1, 31), 1, 2018);
        var lotacao = new AjusteDeLotacao { DemandaKgDia = 100m, Cabecas = 21 };
        var sal = new FonteDaFazenda(TipoFonte.Complemento, "Sal mineral", OrigemDado.Estimativa, null, null,
            new(2027, 4, 1), new(2027, 4, 3), false, null, null, "");
        var conta = new AutonomiaDaFazenda(null, Fonte(TipoFonte.Agua, new(2027, 4, 3)), [sal], [], [], NoPastoCom: sal);
        var cartao = Servico.Montar(Fazenda, hoje, alvo, lotacao,
            new RespostaLotacao("Até 31 de janeiro de 2027, a comida dá para 0 a 0 dos 21 animais.", Selo.Critico, "Falta comida"),
            conta, ("O gado está só no pasto com sal mineral.", "A água dá muito.", null), null, null, chuvaPegou: false);

        // O sal não é comida guardada: não pede "lançar comida", pede medir o capim
        Assert.Equal("O gado está só no pasto com sal mineral. Para a conta até a chuva, falta medir o capim dos pastos.", cartao.Frase);
        Assert.Equal(new LinhaDaSeca("Medir o capim", $"/fazenda/{Fazenda}/lotacao?ate=2027-01-31#capim"), cartao.Acao);
        Assert.Equal(("Comida do gado", EstadoDaParte.Pendente, "só pasto"), (cartao.Partes[1].Nome, cartao.Partes[1].Estado, cartao.Partes[1].Texto));

        // Sem a data da chuva, o botão também é o de medir o capim
        var semAlvo = Servico.Montar(Fazenda, hoje, null, null, null, conta, ("O gado está só no pasto com sal mineral.", "A água dá muito.", null),
            null, null, chuvaPegou: false);
        Assert.Equal("O gado está só no pasto com sal mineral.", semAlvo.Frase);
        Assert.Equal("Medir o capim", semAlvo.Acao!.Texto);
    }

    [Fact]
    public void Montar_ComidaGuardadaQueNenhumLoteCome_ContaComoLancada()
    {
        var hoje = new DateOnly(2026, 12, 18);
        var conta = new AutonomiaDaFazenda(null, Fonte(TipoFonte.Agua, new(2027, 4, 3)), [], [], [],
            Guardadas: [new ComidaGuardada("Silagem", 30000, 62)]);
        const string frase = "A comida guardada daria cerca de 62 dias ao rebanho no pasto. Nenhum lote come ainda.";
        var cartao = Servico.Montar(Fazenda, hoje, null, null, null, conta, (frase, "A água dá muito.", null), null, null, chuvaPegou: false);

        // Não pede para lançar a comida que já está no estoque (sem a conta da lotação, a primeira parte é a comida)
        Assert.Equal(frase, cartao.Frase);
        Assert.Null(cartao.Acao);
        Assert.Equal((EstadoDaParte.Ok, "lançada"), (cartao.Partes[0].Estado, cartao.Partes[0].Texto));
    }

    [Fact]
    public void Montar_ComidaQueAcabouPelaConta_PedeParaConferirOEstoque()
    {
        var hoje = new DateOnly(2026, 12, 18);
        var acabou = new FonteDaFazenda(TipoFonte.Complemento, "Proteico-energético", OrigemDado.Estimativa, "0 kg", null, hoje, hoje, false, null, null, "");
        var conta = new AutonomiaDaFazenda(null, Fonte(TipoFonte.Agua, new(2027, 4, 3)), [acabou], [], [], acabou);
        const string frase = "Pela conta, o suplemento (Proteico-energético) já acabou: conte o que tem ou lance a compra.";
        var estoque = new LinhaDaSeca("Conferir o estoque", $"/fazenda/{Fazenda}/estoque");

        // Sem a data da chuva: a frase do que acabou e o botão de conferir o estoque (não "lançar comida")
        var semAlvo = Servico.Montar(Fazenda, hoje, null, null, null, conta, (frase, "A água dá muito.", null), null, null, chuvaPegou: false);
        Assert.Equal((frase, estoque), (semAlvo.Frase, semAlvo.Acao));
        Assert.Equal((EstadoDaParte.Atencao, "acabou pela conta"), (semAlvo.Partes[0].Estado, semAlvo.Partes[0].Texto));

        // Com a data da chuva e sem capim medido: também não diz "o suplemento já está lançado"
        var alvo = new AlvoDaSeca(new(2027, 1, 31), 1, 2018);
        var comAlvo = Servico.Montar(Fazenda, hoje, alvo, new AjusteDeLotacao { DemandaKgDia = 100m, Cabecas = 21 },
            new RespostaLotacao("dá para 0 a 0", Selo.Critico, "Falta comida"), conta, (frase, "A água dá muito.", null), null, null, chuvaPegou: false);
        Assert.Equal((frase, estoque), (comAlvo.Frase, comAlvo.Acao));
        Assert.Equal((EstadoDaParte.Atencao, "acabou pela conta"), (comAlvo.Partes[1].Estado, comAlvo.Partes[1].Texto));
    }

    [Fact]
    public void Montar_PastoMedidoComZero_EContaDeVerdade()
    {
        var hoje = new DateOnly(2026, 12, 11);
        var alvo = new AlvoDaSeca(new(2027, 1, 31), 1, 2018);
        var lotacao = new AjusteDeLotacao { DemandaKgDia = 100m, PastosMedidos = [new(Guid.NewGuid(), "Manga", TipoArea.Pasto, 10m, 0m)] };
        var cartao = Servico.Montar(Fazenda, hoje, alvo, lotacao, new RespostaLotacao("dá para 0 a 0", Selo.Critico, "Falta comida"),
            new AutonomiaDaFazenda(null, null, [], [], []), ("Comida guardada: falta lançar.", "Água: falta dizer.", null), null, null, chuvaPegou: false);

        Assert.Equal("dá para 0 a 0", cartao.Frase);
        Assert.Equal(Selo.Critico, cartao.Selo);
        Assert.False(cartao.Pendente);
        Assert.Null(cartao.Acao);
    }
}
