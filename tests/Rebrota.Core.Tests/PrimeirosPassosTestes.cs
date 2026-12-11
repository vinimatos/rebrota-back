using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Primeiros passos: a situação de cada passo sai do que foi lançado, na ordem, com o próximo a fazer.</summary>
public class PrimeirosPassosTestes
{
    private static readonly ServicoPrimeirosPassos Servico = new(Frases.Padrao);
    private static readonly ItemPendente Garrotes = new("1", "Garrotes");
    private static readonly ItemPendente Vacas = new("2", "Vacas");

    /// <summary>Uma fazenda com tudo lançado.</summary>
    private static readonly RetratoDaFazenda Completa = new()
    {
        TemDesenho = true, TemFoto = true, PastosConfirmados = true, Lotes = [Garrotes, Vacas], Represas = 1, Reservatorios = 1,
        ProdutosNoEstoque = 2, Contagens = 3, Minimos = 1, CustosFixos = 2, Estruturas = 4, ReservasNoCampo = 1, EventosSaude = 2,
        NotasDoCorpo = 1, DiasDePluviometro = 5, Equipe = 1,
    };

    private static PassoDaFazenda Passo(GuiaPrimeirosPassos guia, PassoInicial tipo) => guia.Passos.Single(p => p.Tipo == tipo);

    [Fact]
    public void FazendaNova_ComecaPeloRebanhoEEsperaODesenho()
    {
        var guia = Servico.Montar(new RetratoDaFazenda());

        Assert.Equal(PreparoFazenda.SemDesenho, guia.Preparo);
        Assert.Equal(Frases.Padrao.PrimeirosPassos.SemDesenho, guia.FrasePreparo);
        Assert.Equal(SituacaoPasso.Depois, Passo(guia, PassoInicial.Pastos).Situacao);
        Assert.Equal(SituacaoPasso.Falta, Passo(guia, PassoInicial.Rebanho).Situacao);
        // O que depende do lote espera o cadastro do rebanho, e diz isso
        var pesagem = Passo(guia, PassoInicial.Pesagem);
        Assert.Equal(SituacaoPasso.Depois, pesagem.Situacao);
        Assert.Equal(PassoInicial.Rebanho, pesagem.Antes);
        Assert.Equal("Faça antes: Cadastrar o rebanho.", pesagem.Detalhe);
        Assert.Equal(SituacaoPasso.Depois, Passo(guia, PassoInicial.EstoqueMinimo).Situacao);
        Assert.Equal(PassoInicial.Rebanho, guia.Proximo?.Tipo);
        Assert.Equal(0, guia.EssenciaisProntos);
        Assert.Equal(8, guia.Essenciais);
        Assert.Equal("0 de 8 passos essenciais feitos", guia.Progresso);
    }

    [Fact]
    public void FazendaCompleta_TodosOsEssenciaisFeitos()
    {
        var guia = Servico.Montar(Completa);

        Assert.Equal(PreparoFazenda.Pronta, guia.Preparo);
        Assert.Null(guia.FrasePreparo);
        Assert.True(guia.EssenciaisFeitos);
        Assert.All(guia.Passos, p => Assert.Equal(SituacaoPasso.Feito, p.Situacao));
        Assert.Null(guia.Proximo);
        Assert.Equal(15, guia.Passos.Count);
    }

    /// <summary>
    /// O Cássio não conseguia dizer onde os Garrotes bebem (a água certa não estava na lista) e o cartão mostrava só esse
    /// passo: deixado para depois, ele continua faltando, mas o próximo passo aparece.
    /// </summary>
    [Fact]
    public void FazerDepois_OProximoPulaOPassoQueContinuaFaltando()
    {
        var retrato = Completa with { LotesSemAgua = [Garrotes], Contagens = 0, Adiados = new HashSet<PassoInicial> { PassoInicial.AguaDoLote } };

        var guia = Servico.Montar(retrato);

        var agua = Passo(guia, PassoInicial.AguaDoLote);
        Assert.Equal(SituacaoPasso.Adiado, agua.Situacao);
        Assert.False(agua.Pronto);
        Assert.True(agua.PorFazer);
        Assert.Equal("Falta: Garrotes.", agua.Detalhe);
        Assert.Equal([Garrotes], agua.Pendentes);
        Assert.Equal(PassoInicial.ContagemEstoque, guia.Proximo?.Tipo);
        Assert.Equal(6, guia.EssenciaisProntos);
    }

    [Fact]
    public void FazerDepois_SemOutroPorFazer_OAdiadoVoltaASerOProximo()
    {
        var guia = Servico.Montar(Completa with { LotesSemAgua = [Garrotes], Adiados = new HashSet<PassoInicial> { PassoInicial.AguaDoLote } });

        Assert.Equal(PassoInicial.AguaDoLote, guia.Proximo?.Tipo);
        Assert.Equal(SituacaoPasso.Adiado, guia.Proximo?.Situacao);
        Assert.False(guia.EssenciaisFeitos);
    }

    [Fact]
    public void FazerDepois_ODadoChegou_FicaFeito()
    {
        var guia = Servico.Montar(Completa with { Adiados = new HashSet<PassoInicial> { PassoInicial.AguaDoLote } });

        Assert.Equal(SituacaoPasso.Feito, Passo(guia, PassoInicial.AguaDoLote).Situacao);
        Assert.True(guia.EssenciaisFeitos);
    }

    [Fact]
    public void FazerDepois_EssencialAdiado_RecomendadoQueFaltaVemAntes()
    {
        var guia = Servico.Montar(Completa with { LotesSemAgua = [Garrotes], Equipe = 0, Adiados = new HashSet<PassoInicial> { PassoInicial.AguaDoLote } });

        Assert.Equal(PassoInicial.Equipe, guia.Proximo?.Tipo);
    }

    [Fact]
    public void LoteSemPesagem_ListaOsLotesQueFaltam()
    {
        var guia = Servico.Montar(Completa with { LotesSemPeso = [Garrotes, Vacas] });

        var pesagem = Passo(guia, PassoInicial.Pesagem);
        Assert.Equal(SituacaoPasso.Falta, pesagem.Situacao);
        Assert.Equal("Falta: Garrotes e Vacas.", pesagem.Detalhe);
        Assert.Equal([Garrotes, Vacas], pesagem.Pendentes);
        Assert.Equal(PassoInicial.Pesagem, guia.Proximo?.Tipo);
        Assert.Equal(7, guia.EssenciaisProntos);
    }

    [Fact]
    public void Faltando_MostraTresNomesEOResto()
    {
        Assert.Equal("Falta: A, B e C e mais 2.", Servico.Faltando([new("1", "A"), new("2", "B"), new("3", "C"), new("4", "D"), new("5", "E")]));
        Assert.Equal("Falta: A.", Servico.Faltando([new("1", "A")]));
        Assert.Null(Servico.Faltando([]));
    }

    [Fact]
    public void NaoUsoIsso_ContaComoPronto()
    {
        var guia = Servico.Montar(Completa with { Contagens = 0, Minimos = 0, ProdutosNoEstoque = 0, NaoUsa = new HashSet<PassoInicial> { PassoInicial.ContagemEstoque, PassoInicial.EstoqueMinimo } });

        Assert.Equal(SituacaoPasso.NaoUso, Passo(guia, PassoInicial.ContagemEstoque).Situacao);
        Assert.Equal(SituacaoPasso.NaoUso, Passo(guia, PassoInicial.EstoqueMinimo).Situacao);
        Assert.True(guia.EssenciaisFeitos);
    }

    [Fact]
    public void PassosQueTodoProdutorPrecisa_NaoAceitamNaoUso()
    {
        var guia = Servico.Montar(new RetratoDaFazenda { TemDesenho = true, NaoUsa = Enum.GetValues<PassoInicial>().ToHashSet() });

        foreach (var tipo in new[] { PassoInicial.Pastos, PassoInicial.Rebanho, PassoInicial.Pesagem, PassoInicial.AguaDoLote })
        {
            Assert.False(Passo(guia, tipo).PodeNaoUsar);
            Assert.NotEqual(SituacaoPasso.NaoUso, Passo(guia, tipo).Situacao);
        }
        Assert.Equal(SituacaoPasso.NaoUso, Passo(guia, PassoInicial.Comida).Situacao);
    }

    [Fact]
    public void PastosMexidos_ContaComoConferido()
    {
        var guia = Servico.Montar(Completa with { PastosConfirmados = false, PastosMexidos = true });

        Assert.Equal(SituacaoPasso.Feito, Passo(guia, PassoInicial.Pastos).Situacao);
        Assert.Equal(SituacaoPasso.Falta, Passo(Servico.Montar(Completa with { PastosConfirmados = false }), PassoInicial.Pastos).Situacao);
    }

    [Fact]
    public void AguaGuardada_SemFonte_PedeParaCadastrar_EComFaltaListaRepresaECisterna()
    {
        var semFonte = Passo(Servico.Montar(Completa with { Represas = 0, Reservatorios = 0 }), PassoInicial.AguaGuardada);
        Assert.Equal(SituacaoPasso.Falta, semFonte.Situacao);
        Assert.Equal(Frases.Padrao.PrimeirosPassos.SemFonteDeAgua, semFonte.Detalhe);
        Assert.Empty(semFonte.Pendentes);

        var faltando = Passo(Servico.Montar(Completa with
        {
            RepresasSemProfundidade = [new("8c0a7c56-4c3b-4a8e-9a55-3b7c0d1e2f10", "Açude")],
            ReservatoriosSemCapacidade = [new("7", "Cisterna da casa")],
        }), PassoInicial.AguaGuardada);
        Assert.Equal("Falta: Açude e Cisterna da casa.", faltando.Detalhe);
        Assert.Equal(2, faltando.Pendentes.Count);
    }

    [Fact]
    public void SemFoto_AvisaQueOSateliteAindaVem()
    {
        var guia = Servico.Montar(Completa with { TemFoto = false });

        Assert.Equal(PreparoFazenda.SemFoto, guia.Preparo);
        Assert.Equal(Frases.Padrao.PrimeirosPassos.SemFoto, guia.FrasePreparo);
    }

    [Fact]
    public void ProximoPasso_EssencialAntesDoRecomendado()
    {
        var guia = Servico.Montar(Completa with { Minimos = 0, CustosFixos = 0 });
        Assert.Equal(PassoInicial.EstoqueMinimo, guia.Proximo?.Tipo);

        var soRecomendado = Servico.Montar(Completa with { CustosFixos = 0 });
        Assert.True(soRecomendado.EssenciaisFeitos);
        Assert.Equal(PassoInicial.CustosFixos, soRecomendado.Proximo?.Tipo);
    }

    [Fact]
    public void SemEquipeESemDinheiro_SomemOsPassos()
    {
        var guia = Servico.Montar(Completa, comEquipe: false, comDinheiro: false);

        Assert.DoesNotContain(guia.Passos, p => p.Tipo is PassoInicial.Equipe or PassoInicial.CustosFixos);
    }

    [Fact]
    public void TodoPassoTemFrases()
    {
        foreach (var tipo in Enum.GetValues<PassoInicial>())
        {
            var f = Frases.Padrao.PrimeirosPassos.DoPasso(tipo);
            Assert.False(string.IsNullOrWhiteSpace(f.Titulo), tipo.ToString());
            Assert.False(string.IsNullOrWhiteSpace(f.OQueFazer), tipo.ToString());
            Assert.False(string.IsNullOrWhiteSpace(f.PorQue), tipo.ToString());
            Assert.False(string.IsNullOrWhiteSpace(f.Botao), tipo.ToString());
        }
    }
}
