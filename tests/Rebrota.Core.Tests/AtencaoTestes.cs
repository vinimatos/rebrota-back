using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class AtencaoTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ServicoAtencao Servico = new();
    private static readonly FrasesAtencao Textos = Frases.Padrao.Atencao;

    private static SituacaoArea Area(string nome, Selo selo, Situacao? situacao, TipoArea tipo = TipoArea.Pasto, string? acao = null,
        DateOnly? foto = null) =>
        new(Guid.NewGuid(), nome, tipo, 100, selo, situacao, $"Frase de {nome}.", null, null, null, null, acao, null,
            foto ?? new DateOnly(2026, 11, 8), 0, 0, null);

    private static SituacaoRepresa Represa(string nome, NivelAgua nivel, bool pedirProfundidade = false) =>
        new(Guid.NewGuid(), nome, nivel, $"Água de {nome}.", [], null, new DateOnly(2026, 11, 12), pedirProfundidade ? null : 2,
            pedirProfundidade, 0, []);

    [Fact]
    public void AgruparAjudas_OMesmoPedidoDeProfundidadeViraUmBlocoComOsNomes()
    {
        var pontos = Servico.Montar([],
            [Represa("Açude", NivelAgua.Atencao, pedirProfundidade: true), Represa("Barreiro", NivelAgua.Boa, pedirProfundidade: true),
             Represa("Lagoa", NivelAgua.Boa, pedirProfundidade: true)], Hoje);
        var ajudas = pontos.Where(p => p.Gravidade == 0).ToList();
        Assert.Equal(3, ajudas.Count);

        var grupo = Assert.Single(Servico.AgruparAjudas(ajudas));
        Assert.Equal("Ainda não sabemos a profundidade de Açude, Barreiro e Lagoa.", grupo.Titulo);
        Assert.Equal(Textos.PorQueProfundidade, grupo.PorQue);
        Assert.Equal(Textos.ConferirProfundidadeVarias, grupo.OQueConferir);
        // Os pontos não mudam: cada nome continua com o próprio lugar de informar
        Assert.Equal(ajudas, grupo.Itens);

        // Um pedido só fica como era
        var um = Assert.Single(Servico.AgruparAjudas([ajudas[0]]));
        Assert.Equal((ajudas[0].OQueVimos, ajudas[0].OQueConferir), (um.Titulo, um.OQueConferir));
        // Outro tipo de pedido não se junta
        var outro = ajudas[1] with { Recurso = RecursoAtencao.Pasto, PorQue = "Outro motivo." };
        Assert.Equal(2, Servico.AgruparAjudas([ajudas[0], outro, ajudas[2]]).Count);
    }

    [Fact]
    public void SemNadaFora_DoNormal_NaoInventaAlerta()
    {
        var pontos = Servico.Montar([Area("Manga", Selo.Normal, Situacao.Normal), Area("Baixa", Selo.Bom, Situacao.Acima)],
            [Represa("Açude", NivelAgua.Boa)], Hoje);

        Assert.Empty(pontos);
    }

    [Fact]
    public void PastoSeco_DizOQueViuPorQueImportaEOQueConferir()
    {
        var area = Area("Manga de baixo", Selo.Atencao, Situacao.Abaixo, acao: "Passe no pasto e veja quanto capim ainda tem.");

        var p = Assert.Single(Servico.Montar([area], [], Hoje));

        Assert.Equal(RecursoAtencao.Pasto, p.Recurso);
        Assert.Equal("Manga de baixo", p.Onde);
        Assert.Equal("Mais seco que o normal", p.Rotulo);
        Assert.Equal("Frase de Manga de baixo.", p.OQueVimos);
        Assert.Equal(Textos.PorQuePastoSeco, p.PorQue);
        Assert.Equal("Passe no pasto e veja quanto capim ainda tem.", p.OQueConferir);
        Assert.Equal(new DateOnly(2026, 11, 8), p.Data);
        Assert.Equal(OrigemDado.Satelite, p.Origem);
    }

    [Fact]
    public void Caatinga_LembraQuePerderFolhaNaSecaENatural()
    {
        var p = Assert.Single(Servico.Montar([Area("Caatinga", Selo.Atencao, Situacao.Abaixo, TipoArea.Caatinga)], [], Hoje));

        Assert.Equal(Textos.PorQueCaatingaSeca, p.PorQue);
        Assert.Equal(Textos.ConferirPasto, p.OQueConferir);
    }

    [Fact]
    public void Agua_EstimativaComOrigemEAguaNaoIdentificadaComIncerteza()
    {
        var pontos = Servico.Montar([], [Represa("Açude", NivelAgua.Acabando), Represa("Barreiro", NivelAgua.Seca)], Hoje);

        Assert.Equal(OrigemDado.Estimativa, pontos[0].Origem);
        Assert.Equal(Textos.ConferirAguaAcabando, pontos[0].OQueConferir);
        Assert.Equal("Água não identificada", pontos[1].Rotulo);
        Assert.Equal(Textos.PorQueAguaNaoIdentificada, pontos[1].PorQue);
        Assert.Equal(OrigemDado.Satelite, pontos[1].Origem);
    }

    [Fact]
    public void Ordem_MaisUrgentePrimeiro_AguaNoEmpate_ContribuicaoNoFim()
    {
        var pontos = Servico.Montar(
            [Area("Sem foto", Selo.SemDados, null), Area("Manga", Selo.Atencao, Situacao.Abaixo), Area("Baixa", Selo.Critico, Situacao.MuitoAbaixo)],
            [Represa("Açude", NivelAgua.Atencao, pedirProfundidade: true), Represa("Nova", NivelAgua.SemDados, pedirProfundidade: true)], Hoje);

        Assert.Equal(["Baixa", "Açude", "Manga", "Sem foto", "Açude"], pontos.Select(p => p.Onde));
        Assert.Equal(Textos.PorQuePastoMuitoSeco, pontos[0].PorQue);
        Assert.Equal(RecursoAtencao.Imagem, pontos[3].Recurso);
        Assert.Equal("Sem foto boa do satélite desde 8 de novembro.", pontos[3].OQueVimos);
        // Represa sem medição suficiente não pede profundidade: ainda não há conta para melhorar
        Assert.Equal(RecursoAtencao.Contribuicao, pontos[4].Recurso);
        Assert.Equal(OrigemDado.Produtor, pontos[4].Origem);
    }

    [Fact]
    public void OQueSignifica_PorTipoESemInventarSemSituacao()
    {
        Assert.Equal(Textos.Significado.Pasto.Abaixo, Servico.OQueSignifica(Area("M", Selo.Atencao, Situacao.Abaixo)));
        Assert.Equal(Textos.Significado.Caatinga.Normal, Servico.OQueSignifica(Area("C", Selo.Normal, Situacao.Normal, TipoArea.Caatinga)));
        Assert.Null(Servico.OQueSignifica(Area("S", Selo.SemDados, null)));
    }

    [Fact]
    public void TodasAsFrasesDeAtencaoEstaoPreenchidas()
    {
        var textos = typeof(FrasesAtencao).GetProperties().Where(p => p.PropertyType == typeof(string)).Select(p => (p.Name, (string)p.GetValue(Textos)!));
        Assert.All(textos, t => Assert.False(string.IsNullOrWhiteSpace(t.Item2), t.Name));
        foreach (var tipo in new[] { Textos.Significado.Pasto, Textos.Significado.Caatinga })
            Assert.All(Enum.GetValues<Situacao>(), s => Assert.False(string.IsNullOrWhiteSpace(tipo.De(s))));
    }

    [Fact]
    public void MaisCerteza_DizOQueLancarQuandoHaOQueLancar()
    {
        var pontos = Servico.Montar(
            [Area("Manga", Selo.Atencao, Situacao.Abaixo), Area("Mata", Selo.Atencao, Situacao.Abaixo, TipoArea.Caatinga)],
            [Represa("Açude", NivelAgua.Atencao, pedirProfundidade: true), Represa("Barreiro", NivelAgua.Acabando)], Hoje);
        Assert.Equal(Textos.MaisCertezaPasto, pontos.Single(p => p.Onde == "Manga").MaisCerteza);
        // Na caatinga o produtor não lança altura do capim: nada a pedir
        Assert.Null(pontos.Single(p => p.Onde == "Mata").MaisCerteza);
        Assert.Equal(Textos.MaisCertezaProfundidade, pontos.First(p => p.Onde == "Açude").MaisCerteza);
        Assert.Null(pontos.Single(p => p.Onde == "Barreiro").MaisCerteza);

        SituacaoEstoque Silagem(DateOnly? contagem) => new(new ProdutoRacao(TipoSuplemento.Silagem, null), 500, 100, Hoje.AddDays(5), null,
            NivelEstoque.Acabando, contagem, "Silagem acaba em 5 dias.");
        string? Estoque(DateOnly? contagem) => Servico.Montar([], [], Hoje, [Silagem(contagem)])[0].MaisCerteza;
        Assert.Null(Estoque(Hoje.AddDays(-3)));
        Assert.Contains("última contagem", Estoque(Hoje.AddDays(-20)));
        Assert.Contains("ainda não há contagem", Estoque(null));
    }
}
