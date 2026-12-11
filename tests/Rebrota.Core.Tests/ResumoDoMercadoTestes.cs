using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Tests;

/// <summary>
/// O resumo do mercado escrito pelas regras: o preço com a data primeiro, o preço velho como velho (e sem conta de lote),
/// o lote que pede atenção, a bolsa no mês da venda contra o empate, e nada da bolsa velha ou sem a região medida.
/// </summary>
public sealed class ResumoDoMercadoTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly DateOnly Pregao = new(2026, 12, 7);
    private static readonly FrasesMercado T = Padrao.Mercado;

    private static PracaComPreco Praca(int diasAtras = 1, bool velha = false) =>
        new(new PrecoNaPraca("Feira de Santana", "feira de santana", "BA", Hoje.AddDays(-diasAtras), 302m, 33), diasAtras, velha, false);

    private static readonly TendenciaDoPreco Parecido =
        new(new PrecoDoDia(Hoje.AddDays(-1), 302), new PrecoDoDia(Hoje.AddDays(-31), 301), RumoDoPreco.Parecido);

    private static LoteNoMercado Lote(string nome, SituacaoResultado situacao, decimal empate = 300, int mesVenda = 3) =>
        new(Guid.NewGuid(), nome, situacao, empate, new DateOnly(2027, mesVenda, 20));

    private static readonly PrecoFuturo[] Curva =
        [.. Enumerable.Range(0, 8).Select(m => new PrecoFuturo(new DateOnly(2026, 12, 1).AddMonths(m), Pregao, 400 + m))];

    private static readonly DiferencaDaRegiao Medida = new(-95, 21);

    private static IReadOnlyList<LinhaDoResumo> Montar(PracaComPreco? praca, IReadOnlyList<LoteNoMercado> lotes, IReadOnlyList<PrecoFuturo>? curva = null,
        DiferencaDaRegiao? diferenca = null, TendenciaDoPreco? tendencia = null, DateOnly? hoje = null) =>
        ServicoResumoDoMercado.Montar(praca, tendencia ?? Parecido, lotes, curva ?? Curva, diferenca ?? Medida, hoje ?? Hoje, T);

    [Fact]
    public void Preco_ComOndeEQuando_PrimeiraLinha()
    {
        var linhas = Montar(Praca(), []);
        Assert.Equal("A arroba está em R$ 302 em Feira de Santana (7 de dezembro), parecida com um mês atrás.", linhas[0].Texto);
        Assert.Equal((AssuntoDoResumo.Preco, false), (linhas[0].Assunto, linhas[0].Atencao));
        var subiu = Montar(Praca(), [], tendencia: Parecido with { Antes = new PrecoDoDia(Hoje.AddDays(-31), 290), Rumo = RumoDoPreco.Subiu });
        Assert.EndsWith("R$ 12 acima de um mês atrás.", subiu[0].Texto);
    }

    [Fact]
    public void PrecoVelho_AvisaEDeixaOsLotesDeFora()
    {
        var linhas = Montar(Praca(12, velha: true), [Lote("Represa", SituacaoResultado.Prejuizo)]);
        Assert.True(linhas[0].Atencao);
        Assert.Contains("12 dias atrás", linhas[0].Texto);
        Assert.DoesNotContain(linhas, l => l.Assunto is AssuntoDoResumo.Lotes or AssuntoDoResumo.Bolsa && l.Lote is not null);
    }

    [Fact]
    public void SemPraca_DizQueNaoHaPreco()
    {
        var linhas = Montar(null, [Lote("Represa", SituacaoResultado.SemPreco)], curva: []);
        Assert.Equal((T.Resumo.SemPreco, true), (Assert.Single(linhas).Texto, linhas[0].Atencao));
    }

    [Fact]
    public void Lotes_OPrejuizoPrimeiro_ComOEmpate()
    {
        var represa = Lote("Represa", SituacaoResultado.Prejuizo, 353);
        var linha = Montar(Praca(), [Lote("Baixada", SituacaoResultado.Lucro), represa], diferenca: new(-95, 3))[1];
        Assert.Equal(("Represa dá prejuízo pelo preço de hoje: empata com a arroba a R$ 353.", true, represa.Id),
            (linha.Texto, linha.Atencao, linha.Lote));

        var dois = Montar(Praca(), [Lote("Represa", SituacaoResultado.Prejuizo), Lote("Baixada", SituacaoResultado.Prejuizo)], diferenca: new(-95, 3))[1];
        Assert.Equal(("2 lotes dão prejuízo pelo preço de hoje: Represa e Baixada.", (Guid?)null), (dois.Texto, dois.Lote));
        Assert.Equal("Os 2 lotes dão lucro pelo preço de hoje.",
            Montar(Praca(), [Lote("A", SituacaoResultado.Lucro), Lote("B", SituacaoResultado.Lucro)], diferenca: new(-95, 3))[1].Texto);
        Assert.Equal("A fica perto do empate pelo preço de hoje.",
            Montar(Praca(), [Lote("A", SituacaoResultado.Empata), Lote("B", SituacaoResultado.Lucro)], diferenca: new(-95, 3))[1].Texto);
        // Lote sem preço não vira lucro nem prejuízo
        Assert.Single(Montar(Praca(), [Lote("A", SituacaoResultado.SemPreco)], curva: []));
    }

    [Fact]
    public void Bolsa_NoMesDaVenda_ContraOEmpate_AtencaoPrimeiro()
    {
        // Março na bolsa: 403; na região, 403 − 95 = 308
        var abaixo = Montar(Praca(), [Lote("Baixada", SituacaoResultado.Lucro, 200, 5), Lote("Represa", SituacaoResultado.Prejuizo, 353)]);
        Assert.Equal([AssuntoDoResumo.Preco, AssuntoDoResumo.Lotes, AssuntoDoResumo.Bolsa], abaixo.Select(l => l.Assunto));
        Assert.Equal("Represa, venda em março de 2027: a bolsa indica perto de R$ 308 na região, abaixo dos R$ 353 do empate (bolsa de 7 de dezembro).",
            abaixo[2].Texto);
        Assert.True(abaixo[2].Atencao);

        // Lucro hoje mas a bolsa abaixo do empate no mês da venda: a bolsa pede atenção e sobe acima da linha dos lotes
        var vira = Montar(Praca(), [Lote("Baixada", SituacaoResultado.Lucro, 320)]);
        Assert.Equal([AssuntoDoResumo.Preco, AssuntoDoResumo.Bolsa, AssuntoDoResumo.Lotes], vira.Select(l => l.Assunto));

        Assert.Contains("acima dos R$ 250", Montar(Praca(), [Lote("A", SituacaoResultado.Lucro, 250)])[2].Texto);
        Assert.Contains("quase igual aos R$ 305", Montar(Praca(), [Lote("A", SituacaoResultado.Lucro, 305)])[2].Texto);
    }

    [Fact]
    public void Bolsa_SemLoteNoMes_AFaixaDosProximosMeses()
    {
        var linhas = Montar(Praca(), [Lote("A", SituacaoResultado.Lucro, 250, mesVenda: 1) with { DataVenda = new(2029, 1, 1) }]);
        Assert.Equal("Nos próximos meses, a bolsa indica de R$ 305 a R$ 310 a arroba na região (bolsa de 7 de dezembro).", linhas[^1].Texto);
        Assert.Equal(AssuntoDoResumo.Bolsa, Montar(Praca(), [])[1].Assunto);
    }

    [Fact]
    public void Bolsa_SemRegiaoMedida_SoOPrecoDaBolsa_VelhaFicaDeFora()
    {
        var lotes = new[] { Lote("Represa", SituacaoResultado.Prejuizo, 353) };
        // Sem 10 dias comparados: a faixa da bolsa, sem comparar com o empate do lote
        var semRegiao = Assert.Single(Montar(Praca(), lotes, diferenca: new(-95, 9)), l => l.Assunto == AssuntoDoResumo.Bolsa);
        Assert.Equal(("Nos próximos meses, a bolsa (B3) paga de R$ 400 a R$ 405 a arroba (fechamento de 7 de dezembro).", false, (Guid?)null),
            (semRegiao.Texto, semRegiao.Atencao, semRegiao.Lote));
        Assert.Contains("perto de R$ 400", Assert.Single(Montar(null, [], curva: [Curva[0]], diferenca: new(-95, 0)), l => l.Assunto == AssuntoDoResumo.Bolsa).Texto);
        Assert.DoesNotContain(Montar(Praca(), lotes, curva: []), l => l.Assunto == AssuntoDoResumo.Bolsa);
        // Fechamento de 6 dias atrás: o cartão da bolsa avisa a idade, o resumo não usa
        Assert.DoesNotContain(Montar(Praca(), lotes, hoje: Pregao.AddDays(6)), l => l.Assunto == AssuntoDoResumo.Bolsa);
        Assert.Contains(Montar(Praca(), lotes, hoje: Pregao.AddDays(5)), l => l.Assunto == AssuntoDoResumo.Bolsa);
    }

    [Fact]
    public void SemQuebrarReais_JuntaOSimboloAoValor() =>
        Assert.Equal("perto de R$\u00A0308, abaixo dos R$\u00A01.353", Numeros.SemQuebrarReais("perto de R$ 308, abaixo dos R$ 1.353"));

    [Fact]
    public void Frases_DoResumoPreenchidas()
    {
        foreach (var propriedade in typeof(FrasesResumoMercado).GetProperties())
            Assert.False(string.IsNullOrWhiteSpace((string?)propriedade.GetValue(T.Resumo)), $"Falta a frase mercado.resumo.{propriedade.Name}.");
    }
}
