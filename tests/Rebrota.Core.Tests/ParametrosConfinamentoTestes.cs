using System.Reflection;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>O catálogo dos parâmetros do confinamento e a montagem dos valores em uso (sistema e fazenda).</summary>
public sealed class ParametrosConfinamentoTestes
{
    private static readonly Guid Fazenda = Guid.NewGuid();
    private static readonly DateTimeOffset Antes = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Catalogo_ChavesUnicas_PadraoDentroDaFaixa()
    {
        var todos = CatalogoParametros.Todos;
        Assert.Equal(74, todos.Count);
        Assert.Equal(todos.Count, todos.Select(p => p.Chave).Distinct().Count());
        Assert.All(todos, p =>
        {
            Assert.Matches("^[a-z][a-z0-9_]*$", p.Chave);
            Assert.InRange(p.Padrao, p.Minimo, p.Maximo);
            Assert.False(string.IsNullOrWhiteSpace(p.Fonte));
        });
    }

    [Fact]
    public void CadaChave_TemUmaPropriedade_ECadaPropriedade_UmaChave()
    {
        var propriedades = typeof(ParametrosConfinamento).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(decimal) && p.GetIndexParameters().Length == 0)
            .Select(p => ParametrosConfinamento.Chave(p.Name)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(CatalogoParametros.Todos.Select(p => p.Chave).Order(StringComparer.Ordinal), propriedades);
        // E cada propriedade lê o próprio padrão
        Assert.Equal(12m, ParametrosConfinamento.Padrao.AreaM2PorCabeca);
        Assert.Equal(0.44m, ParametrosConfinamento.Padrao.UreiaGKgPvTratoMax);
        Assert.Equal(40m, ParametrosConfinamento.Padrao.ConcentradoFase1Pct);
        Assert.Equal(54m, ParametrosConfinamento.Padrao.RcSaidaPct);
        Assert.Equal(15m, ParametrosConfinamento.Padrao.CotacaoValidadeDias);
    }

    [Fact]
    public void Montar_FazendaVenceSistema_NuloVoltaAoSistema_SemNadaFicaOPadrao()
    {
        ValorParametro V(long id, string chave, Guid? fazenda, decimal? valor, int minutos) =>
            new(id, chave, fazenda, valor, null, "Técnico", Antes.AddMinutes(minutos));

        var historico = new[]
        {
            V(1, "cms_pct_pv", null, 2.2m, 0),
            V(2, "cms_pct_pv", null, 2.4m, 10),         // o mais novo do sistema
            V(3, "rc_saida_pct", null, 53m, 0),
            V(4, "rc_saida_pct", Fazenda, 55m, 5),      // a fazenda tem o dela
            V(5, "mortalidade_pct", Fazenda, 1m, 0),
            V(6, "mortalidade_pct", Fazenda, null, 20), // e voltou ao do sistema
        };
        var p = ParametrosConfinamento.Montar(historico);
        Assert.Equal(2.4m, p.CmsPctPv);
        Assert.Equal(55m, p.RcSaidaPct);
        Assert.Equal(0.5m, p.MortalidadePct);
        Assert.Equal(12m, p.AreaM2PorCabeca);
        Assert.True(p.Mudou("cms_pct_pv"));
        Assert.False(p.Mudou("mortalidade_pct"));
    }

    [Fact]
    public void ValidarValor_ForaDaFaixaOuVazio_Recusa()
    {
        var cms = CatalogoParametros.Obter("cms_pct_pv")!;
        Assert.Null(CatalogoParametros.ValidarValor(cms, 2.5m));
        Assert.Equal("Informe um número.", CatalogoParametros.ValidarValor(cms, null));
        Assert.Equal("Use um valor de 1 a 4 (% do peso vivo).", CatalogoParametros.ValidarValor(cms, 5m));
        Assert.Throws<ArgumentException>(() => new ParametrosConfinamento(new Dictionary<string, decimal> { ["nao_existe"] = 1 }));
        Assert.Equal(3m, ParametrosConfinamento.Padrao.Com(("cms_pct_pv", 3m)).CmsPctPv);
    }
}
