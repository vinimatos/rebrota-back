using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class AvisosDoEstoqueTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 13);
    private static readonly Guid Fazenda = Guid.Parse("7d0c3e1a-0000-4000-8000-000000000001");
    private static readonly ServicoEstoque Servico = new(Frases.Padrao);
    private static readonly ProdutoRacao Proteico = new(TipoSuplemento.ProteicoEnergetico, "Boi Forte");

    // 52 sacos de 30 kg comprados em outubro; 64 bezerros comendo 1 saco por dia desde o dia da compra
    private static CompraRacao Compra(DateOnly data, decimal kg = 1560, DateOnly? venceEm = null) =>
        new(1, Proteico, kg, 4368, data, KgSaco: 30, VenceEm: venceEm);

    private static ConsumoRacao Comendo(DateOnly desde) => new(Proteico, 30m / 64, 64, desde, null);

    private static IReadOnlyList<NovaNotificacao> Avisos(IReadOnlyList<CompraRacao> compras, IReadOnlyList<ConsumoRacao> consumos,
        IReadOnlyList<MinimoRacao>? minimos = null) =>
        ServicoAvisosDoEstoque.Avisos(Servico.Calcular(compras, [], consumos, Hoje, minimos: minimos), Fazenda, Hoje, Frases.Padrao.Estoque);

    [Theory]
    [InlineData(31, null)]
    [InlineData(30, 30)]
    [InlineData(16, 30)]
    [InlineData(15, 15)]
    [InlineData(8, 15)]
    [InlineData(7, 7)]
    [InlineData(0, 7)]
    public void Etapa_DoDiaQueFalta(int dias, int? etapa) => Assert.Equal(etapa, ServicoAvisosDoEstoque.Etapa(dias));

    [Fact]
    public void AcabaEmDias_AvisaComAConta_ELinkParaOEstoque()
    {
        // 1.560 kg − 30 kg × 42 dias = 300 kg: dá 10 dias (etapa dos 15)
        var aviso = Assert.Single(Avisos([Compra(Hoje.AddDays(-42))], [Comendo(Hoje.AddDays(-42))]));

        Assert.Equal(TipoNotificacao.Estoque, aviso.Tipo);
        Assert.Equal("Boi Forte: o estoque acaba em cerca de 10 dias", aviso.Titulo);
        Assert.StartsWith("Deve ter cerca de 300 kg (10 sacos de 30 kg) de Boi Forte.", aviso.Texto);
        Assert.Equal($"/fazenda/{Fazenda}/estoque", aviso.Link);
        Assert.Null(aviso.UsuarioId);
        Assert.Matches("^estoque:[0-9a-f]{16}:15d:2026-11-01$", aviso.Chave);
    }

    [Fact]
    public void MesmaEtapa_MesmaChave_CompraNovaAvisaDeNovo()
    {
        var antes = Assert.Single(Avisos([Compra(Hoje.AddDays(-42))], [Comendo(Hoje.AddDays(-42))])).Chave;
        // Um dia depois a etapa é a mesma: a chave também (o sino não repete)
        var compraOutroDia = Compra(Hoje.AddDays(-43), kg: 1590);
        Assert.Equal(antes.Replace("2026-11-01", "2026-10-31", StringComparison.Ordinal),
            Assert.Single(Avisos([compraOutroDia], [Comendo(Hoje.AddDays(-42))])).Chave);
        // Comprou mais e o estoque voltou a acabar: a última entrada muda a chave
        var depois = Avisos([Compra(Hoje.AddDays(-42)), Compra(Hoje.AddDays(-2), kg: 30) with { Id = 2 }], [Comendo(Hoje.AddDays(-42))]);
        Assert.NotEqual(antes, Assert.Single(depois).Chave);
    }

    [Fact]
    public void SobrandoMaisDe30Dias_OuSemNinguemComendo_NaoAvisa()
    {
        Assert.Empty(Avisos([Compra(Hoje.AddDays(-1))], [Comendo(Hoje.AddDays(-1))]));
        Assert.Empty(Avisos([Compra(Hoje.AddDays(-1))], []));
    }

    [Fact]
    public void Amanha_E_Acabou()
    {
        // 1.560 − 30 × 51 = 30 kg: acaba amanhã
        Assert.Equal("Boi Forte: o estoque acaba amanhã", Assert.Single(Avisos([Compra(Hoje.AddDays(-51))], [Comendo(Hoje.AddDays(-51))])).Titulo);

        var acabou = Assert.Single(Avisos([Compra(Hoje.AddDays(-60))], [Comendo(Hoje.AddDays(-60))]));
        Assert.Equal("Boi Forte: pela conta, o estoque acabou", acabou.Titulo);
        Assert.Contains(":acabou:", acabou.Chave, StringComparison.Ordinal);
    }

    [Fact]
    public void Minimo_AvisaJuntoComAEtapa()
    {
        var avisos = Avisos([Compra(Hoje.AddDays(-42))], [Comendo(Hoje.AddDays(-42))], [new MinimoRacao(1, Proteico, 600)]);

        Assert.Equal(2, avisos.Count);
        Assert.Equal("Boi Forte: chegou ao estoque mínimo", avisos[1].Titulo);
        Assert.Contains(":minimo:", avisos[1].Chave, StringComparison.Ordinal);
    }

    [Fact]
    public void Validade_VaiSobrarVencidaOuParadaPerto_Avisa()
    {
        // Comendo 30 kg por dia, 1.260 kg duram 42 dias: vencendo em 20, sobram 660 kg
        var sobra = Avisos([Compra(Hoje.AddDays(-10), venceEm: Hoje.AddDays(20))], [Comendo(Hoje.AddDays(-10))]);
        var aviso = Assert.Single(sobra);
        Assert.Equal("Boi Forte: confira a validade da compra", aviso.Titulo);
        Assert.Equal("validade:1:vai_sobrar", aviso.Chave);
        Assert.Contains("660 kg (22 sacos de 30 kg)", aviso.Texto, StringComparison.Ordinal);

        // Parada (ninguém comendo): só avisa quando vence em até 30 dias
        Assert.Empty(Avisos([Compra(Hoje.AddDays(-10), venceEm: Hoje.AddDays(31))], []));
        Assert.Equal("validade:1:sem_consumo", Assert.Single(Avisos([Compra(Hoje.AddDays(-10), venceEm: Hoje.AddDays(30))], [])).Chave);
        Assert.Equal("validade:1:vencida", Assert.Single(Avisos([Compra(Hoje.AddDays(-10), venceEm: Hoje.AddDays(-1))], [])).Chave);
    }
}
