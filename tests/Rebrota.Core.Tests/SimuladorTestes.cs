using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Simulador "E se...": vender, comprar, mudar o trato e segurar, sem mexer no passado, e o dinheiro para atravessar.</summary>
public sealed class SimuladorTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);
    private static readonly Guid Lote = Guid.NewGuid();
    private static readonly ProdutoRacao Silagem = new(TipoSuplemento.Silagem, null);
    private static readonly ServicoSimulador Simulador = new(new ServicoAutonomia(), new ServicoEstoque(Frases.Padrao),
        new ServicoRepresa(Frases.Padrao, new ConfiguracaoRepresa(), new ConfiguracaoGado()), new ConfiguracaoGado());

    // 20 garrotes de 360 kg comendo 15 kg de silagem por dia; 9.000 kg no estoque hoje (30 dias); água encanada
    private static EntradasAutonomia Fazenda(decimal? ganho = null) => new(Guid.NewGuid(), Hoje,
        [new CompraRacao(1, Silagem, 12000, 4800, Hoje.AddDays(-10))], [], [new ConsumoRacao(Silagem, 15, 20, Hoje.AddDays(-10), null, Lote)], [],
        [], [new Estrutura(9, TipoEstrutura.AguaEncanada, "Água da rua", null, null, null, null)],
        [new LoteNaConta(new LoteBebendo(Lote, "Garrotes", 20, 360m, Hoje, ganho), null, 9)]);

    [Fact]
    public void Vender_TiraAnimaisDaquiParaFrente_SemMudarOQueJaFoiComido()
    {
        var mudada = ServicoSimulador.Aplicar(Fazenda(), new Cenario(60, Venda: new VendaSimulada(Lote, 10, 300, null)));
        Assert.Equal(10, mudada.Lotes.Single().Lote.Quantidade);
        Assert.Equal([(20, (DateOnly?)Hoje), (10, null)], mudada.Consumos.Select(c => (c.Animais, c.Ate)));
        var r = Simulador.Simular(Fazenda(), new Cenario(60, Venda: new VendaSimulada(Lote, 10, 300, null)), 0);
        // 9.000 kg: 30 dias com 20 animais, 60 dias com 10
        Assert.Equal(Hoje.AddDays(30), r.Antes.Comida!.Ate);
        Assert.Equal(Hoje.AddDays(60), r.Depois.Comida!.Ate);
        // 10 x 360 kg / 30 kg por arroba x R$ 300
        Assert.Equal(new Faixa(36000, 36000), r.ReceitaDaVenda);
        Assert.True(r.ComidaChega);
    }

    [Fact]
    public void Comprar_EOQueFaltaComprarComOsCustosFixos()
    {
        var r = Simulador.Simular(Fazenda(), new Cenario(60), custosFixosPorMes: 1500);
        // 300 kg por dia x 60 = 18.000; tem 9.000: faltam 9.000 kg a R$ 0,40
        var falta = Assert.Single(r.Falta);
        Assert.Equal(9000, falta.Kg.De);
        Assert.Equal(3600, falta.Reais!.De);
        Assert.Equal(3000, r.CustosFixos);
        Assert.Equal(6600, r.Dinheiro.De);
        Assert.False(r.ComidaChega);
        var comCompra = Simulador.Simular(Fazenda(), new Cenario(60, Compra: new CompraSimulada(Silagem, 9000, null)), 0);
        Assert.Equal(3600, comCompra.CustoDaCompra);
        Assert.Empty(comCompra.Falta);
        Assert.True(comCompra.ComidaChega);
    }

    [Fact]
    public void MudarOTrato_EParar()
    {
        var r = Simulador.Simular(Fazenda(), new Cenario(30, Trato: new TratoSimulado(Lote, Silagem, 10)), 0);
        Assert.Equal(Hoje.AddDays(45), r.Depois.Comida!.Ate);
        Assert.Equal((120m, 80m), (r.TratoPorDiaAntes!.Value, r.TratoPorDiaDepois!.Value));
        var parar = ServicoSimulador.Aplicar(Fazenda(), new Cenario(30, Trato: new TratoSimulado(Lote, Silagem, 0)));
        Assert.All(parar.Consumos, c => Assert.NotNull(c.Ate));
    }

    [Fact]
    public void Segurar_ComparaVenderAgoraEDepois_EAvisaORisco()
    {
        var r = Simulador.Simular(Fazenda(ganho: 0.6m), new Cenario(60, Segurar: new SegurarSimulado(Lote, 60, 300)), 0);
        var s = r.Segurar!;
        Assert.Equal(new Faixa(72000, 72000), s.ReceitaAgora);
        // 20 x (360 + 0,6 x 60) / 30 x 300 = 79.200
        Assert.Equal(new Faixa(72000, 79200), s.ReceitaDepois);
        Assert.True(s.CustoDeManter.De >= 120 * 60);
        Assert.True(s.ComidaOuAguaAcabaAntes);
    }

    [Fact]
    public void CarroPipa_EntraNaContaDaCisternaENoDinheiro()
    {
        // Cisterna com 8.000 litros; 20 garrotes de 360 kg bebem 800 litros por dia: 10 dias
        var cisterna = new Estrutura(5, TipoEstrutura.Cisterna, "Cisterna", null, null, null, null, 16000, 50, Hoje);
        var e = Fazenda() with
        {
            Estruturas = [cisterna],
            Lotes = [new LoteNaConta(new LoteBebendo(Lote, "Garrotes", 20, 360m, Hoje), null, 5)],
        };
        Assert.Equal(Hoje.AddDays(10), Simulador.Simular(e, new Cenario(60), 0).Antes.Agua!.Ate);
        // 2.800 litros por semana (400 por dia): saem 400 líquidos por dia, 20 dias
        var meio = Simulador.Simular(e, new Cenario(60, CarroPipa: new CarroPipaSimulado(5, 2800, 1, 350)), 0);
        Assert.Equal(Hoje.AddDays(20), meio.Depois.Agua!.Ate);
        Assert.Contains("carro-pipa", meio.Depois.Agua.Nota);
        // 60 dias: 60 / 7 viagens de R$ 350
        Assert.Equal(3000, meio.CustoCarroPipa);
        Assert.Equal(3000 + meio.DinheiroComida.De, meio.Dinheiro.De);
        // 7.000 litros por semana (1.000 por dia): entra mais do que sai, a água chega
        var cheio = Simulador.Simular(e, new Cenario(60, CarroPipa: new CarroPipaSimulado(5, 7000, 1, null)), 0);
        Assert.True(cheio.AguaChega);
        Assert.Null(cheio.CustoCarroPipa);
        // Carro-pipa num poço não muda nada
        Assert.Equal(Hoje.AddDays(10), Simulador.Simular(e, new Cenario(60, CarroPipa: new CarroPipaSimulado(9, 7000, 1, null)), 0).Depois.Agua!.Ate);
    }
}
