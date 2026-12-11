using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Estoque mínimo: o saldo chega no mínimo do produtor, o cartão avisa e vai para "O que merece sua atenção?".</summary>
public class EstoqueMinimoTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ServicoEstoque Servico = new(Frases.Padrao);
    private static readonly ServicoAtencao Atencao = new(Frases.Padrao);
    private static readonly ProdutoRacao BoiForte = new(TipoSuplemento.ProteicoEnergetico, "Boi Forte");

    // 30.000 kg em 1/10 e 200 kg por dia desde 1/10: sobram 20.600 kg em 17/11, que dão 103 dias
    private static SituacaoEstoque Calcular(decimal? minimo, ProdutoRacao? doMinimo = null) => Assert.Single(Servico.Calcular(
        [new CompraRacao(1, BoiForte, 30000, 15000, new DateOnly(2026, 10, 1))], [],
        [new ConsumoRacao(BoiForte, 2m, 100, new DateOnly(2026, 10, 1), null)], Hoje, [],
        minimo is { } kg ? [new MinimoRacao(1, doMinimo ?? BoiForte, kg)] : []));

    [Fact]
    public void AcimaDoMinimo_MostraOMinimoSemAvisar()
    {
        var s = Calcular(5000);

        Assert.Equal(5000m, s.MinimoKg);
        Assert.False(s.AbaixoDoMinimo);
        Assert.Null(s.FraseMinimo);
        Assert.Empty(Atencao.Montar([], [], Hoje, [s]));
    }

    [Fact]
    public void ChegouNoMinimo_AvisaComOQueOProdutorPediu()
    {
        // O estoque dá para 103 dias (não está "acabando"), mas o produtor pediu aviso abaixo de 25.000 kg
        var s = Calcular(25000);

        Assert.Equal(NivelEstoque.Bom, s.Nivel);
        Assert.True(s.AbaixoDoMinimo);
        Assert.Equal("Pela conta, tem cerca de 20.600 kg de Boi Forte: chegou ao mínimo que você definiu, de 25.000 kg.", s.FraseMinimo);
        var p = Assert.Single(Atencao.Montar([], [], Hoje, [s]));
        Assert.Equal(RecursoAtencao.Estoque, p.Recurso);
        Assert.Equal("Estoque no mínimo", p.Rotulo);
        Assert.Equal(s.FraseMinimo, p.OQueVimos);
        Assert.Equal(OrigemDado.Estimativa, p.Origem);
    }

    [Fact]
    public void ProdutoComOutroJeitoDeEscrever_ValeOMesmoMinimo()
    {
        var s = Calcular(25000, new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, "  boi FORTE "));

        Assert.True(s.AbaixoDoMinimo);
    }

    [Fact]
    public void OutroProduto_NaoPegaOMinimo()
    {
        var s = Calcular(25000, new ProdutoRacao(TipoSuplemento.SalMineral, "Boi Forte"));

        Assert.Null(s.MinimoKg);
        Assert.False(s.AbaixoDoMinimo);
    }

    [Fact]
    public void JaAcabando_NaoRepeteOPonto()
    {
        // 18 dias de estoque com 3.600 kg: "Fique de olho" não vira ponto; com 2.400 kg (12 dias), "acabando" vira um só
        var acabando = Assert.Single(Servico.Calcular(
            [new CompraRacao(1, BoiForte, 30000, 15000, new DateOnly(2026, 10, 1))],
            [new ContagemRacao(1, BoiForte, 3800, new DateOnly(2026, 11, 10))],
            [new ConsumoRacao(BoiForte, 2m, 100, new DateOnly(2026, 10, 1), null)], Hoje, [], [new MinimoRacao(1, BoiForte, 5000)]));

        Assert.Equal(NivelEstoque.Acabando, acabando.Nivel);
        Assert.True(acabando.AbaixoDoMinimo);
        var p = Assert.Single(Atencao.Montar([], [], Hoje, [acabando]));
        Assert.Equal(Frases.Padrao.Estoque.AtencaoRotulo, p.Rotulo);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("0", true)]
    [InlineData("-5", true)]
    [InlineData("1000001", true)]
    [InlineData("500", false)]
    public void ValidarMinimo(string? kg, bool erro)
    {
        var erros = ServicoEstoque.ValidarMinimo(kg is null ? null : decimal.Parse(kg, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(erro, erros.ContainsKey("Kg"));
    }
}
