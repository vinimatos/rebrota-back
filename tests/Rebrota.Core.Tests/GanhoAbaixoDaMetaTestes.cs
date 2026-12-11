using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O ganho abaixo da meta, no que custa. Os exemplos: no confinamento, 100 animais que precisam de mais 25 dias a
/// R$ 15 de diária (2.500 diárias, R$ 37.500); no pasto, 300 animais com meta de 700 g e 550 g nas pesagens, que em
/// 90 dias ganham 4.050 kg a menos (R$ 40.500 com o quilo vivo a R$ 10, a arroba de 30 kg a R$ 300).
/// </summary>
public class GanhoAbaixoDaMetaTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly ServicoResultadoDoLote Servico = new(Frases.Padrao, new ConfiguracaoGado());
    private static readonly FrasesConfinamento Textos = Frases.Padrao.Confinamento;

    /// <summary>300 garrotes de 300 kg no pasto, engorda até 18 arrobas (540 kg), R$ 60 por cabeça por mês e R$ 0,50 de sal por dia.</summary>
    private static EntradaResultado Pasto(decimal? meta = 0.7m, decimal? medido = 0.55m, decimal? arroba = 300m, decimal? metaRecria = null,
        decimal? ganhoRecria = null) =>
        new(300, 600_000m, Hoje.AddDays(-60), 300m, Hoje, metaRecria, 18m, ganhoRecria, meta, medido, 0m, 60m, 0m, arroba, 0.5m);

    [Fact]
    public void Pasto_OExemplo_4050KgAMenosEm90Dias_ER40500()
    {
        var e = Pasto();
        var r = Servico.Calcular(e, Hoje)!;
        var g = Servico.GanhoAbaixo(e, r, Hoje)!;

        // 150 g × 300 animais × 90 dias = 4.050 kg; ÷ 30 kg = 135 arrobas × R$ 300 = R$ 40.500
        Assert.Equal((0.7m, 0.55m, 90, 4_050m, 40_500m), (g.Meta, g.Medido, g.Dias, g.KgAMenos, g.ValorAMenos!.Value));
        // Faltam 240 kg: 343 dias na meta, 437 nas pesagens; os 94 dias a mais custam R$ 60/mês e R$ 0,50/dia de cada um
        Assert.Equal(94, g.DiasAMais);
        Assert.Equal(Hoje.AddDays(437), g.VendaPeloMedido);
        Assert.Equal(56_400m + 14_100m, g.CustoAMais);
        // A conta que o cartão mostra é a do ganho das pesagens
        Assert.Equal((Hoje.AddDays(437), OrigemGanho.Pesagens), (g.PelasPesagens!.DataVenda, g.PelasPesagens.OrigemGanho));
        Assert.Equal(r.CustoTotal + g.CustoAMais, g.PelasPesagens.CustoTotal);

        Assert.Equal([
            "As pesagens mostram 550 g por dia, e a meta é 700 g.",
            "Em 90 dias, o lote ganha cerca de 4.050 kg a menos, uns R$ 40.500 pela arroba de hoje.",
            "A conta acima já segue o ganho das pesagens: a venda fica para o meio de fevereiro de 2028, 94 dias depois do que a meta dava, com cerca de R$ 70.500 a mais de custo.",
        ], Servico.FrasesGanhoAbaixo(g, Hoje));
        // Quem não vê dinheiro (o vaqueiro) fica com os quilos e os dias
        var semDinheiro = Servico.FrasesGanhoAbaixo(g, Hoje, comDinheiro: false);
        Assert.DoesNotContain(semDinheiro, f => f.Contains("R$", StringComparison.Ordinal));
        Assert.Equal("Em 90 dias, o lote ganha cerca de 4.050 kg a menos.", semDinheiro[1]);
    }

    [Fact]
    public void Pasto_PertoDaMeta_SemMeta_OuSemPesagens_NaoAvisa()
    {
        bool Avisa(EntradaResultado e) => Servico.GanhoAbaixo(e, Servico.Calcular(e, Hoje)!, Hoje) is not null;

        // 650 g contra 700 g: 93% da meta, a balança erra mais que isso
        Assert.False(Avisa(Pasto(medido: 0.65m)));
        Assert.True(Avisa(Pasto(medido: 0.62m)));
        // Sem meta informada a conta já usa as pesagens; sem pesagens não há o que comparar
        Assert.False(Avisa(Pasto(meta: null)));
        Assert.False(Avisa(Pasto(medido: null)));
    }

    [Fact]
    public void Pasto_NaRecria_ComparaComAMetaDaRecria_ESemPrecoSemValor()
    {
        // Recria até 15 arrobas (450 kg) a 800 g; as pesagens mostram 600 g. A engorda segue com 1 kg informado
        var e = Pasto(meta: 1m, medido: 0.6m, arroba: null, metaRecria: 15m, ganhoRecria: 0.8m);
        var r = Servico.Calcular(e, Hoje)!;
        var g = Servico.GanhoAbaixo(e, r, Hoje)!;

        Assert.Equal((0.8m, 90, 5_400m), (g.Meta, g.Dias, g.KgAMenos));
        Assert.Null(g.ValorAMenos);
        // 150 kg da recria: 188 dias a 800 g, 250 a 600 g
        Assert.Equal(62, g.DiasAMais);
        Assert.Equal("Em 90 dias, o lote ganha cerca de 5.400 kg a menos.", Servico.FrasesGanhoAbaixo(g, Hoje)[1]);
    }

    [Fact]
    public void Pasto_PertoDaVenda_ContaSoOsDiasQueFaltam()
    {
        // 525 kg: faltam 15 kg, 22 dias na meta
        var e = Pasto() with { PesoKg = 525m };
        var g = Servico.GanhoAbaixo(e, Servico.Calcular(e, Hoje)!, Hoje)!;
        Assert.Equal((22, 990m), (g.Dias, g.KgAMenos));
    }

    [Fact]
    public void Confinamento_OExemplo_25DiasA15Reais_2500Diarias()
    {
        var atraso = new AtrasoDaEngorda(0.6m, 0.8m, 100, new DateOnly(2027, 1, 2), 25, 37_500m, 0, null);

        Assert.Equal(2_500, atraso.Diarias);
        Assert.Equal("O lote está ganhando 600 g por dia, e o plano era 800 g. Para chegar ao peso de saída, precisa de mais 25 dias no curral, " +
            "até 2 de janeiro de 2027: 2.500 diárias, cerca de R$ 37.500.", ServicoAlertasDaEngorda.FraseDoAtraso(atraso, Textos, Hoje, comDinheiro: true));
        Assert.Equal("O lote está ganhando 600 g por dia, e o plano era 800 g. Para chegar ao peso de saída, precisa de mais 25 dias no curral, " +
            "até 2 de janeiro de 2027.", ServicoAlertasDaEngorda.FraseDoAtraso(atraso, Textos, Hoje, comDinheiro: false));

        // Saída por data: os quilos a menos no dia
        var naData = new AtrasoDaEngorda(0.6m, 0.8m, 100, new DateOnly(2027, 1, 2), 0, null, 2_000m, 20_000m);
        Assert.EndsWith("No dia da saída, 2 de janeiro de 2027, o lote sai com cerca de 2.000 kg a menos, uns R$ 20.000 a menos na venda.",
            ServicoAlertasDaEngorda.FraseDoAtraso(naData, Textos, Hoje, comDinheiro: true), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(37_480, "R$ 37.500")]
    [InlineData(40_500, "R$ 40.500")]
    [InlineData(864, "R$ 860")]
    public void Cerca_ValorRedondo(decimal valor, string esperado) => Assert.Equal(esperado, ServicoResultadoDoLote.Cerca(valor));
}
