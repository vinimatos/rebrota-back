using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Venda, margem, reserva no campo, calculadoras e "se a fonte secar".</summary>
public sealed class VendaEComidaTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);
    private static readonly ProdutoRacao Palma = new(TipoSuplemento.Palma, null);

    [Fact]
    public void Venda_ValidacaoEValor()
    {
        Assert.Contains("Valor", ServicoVendaEComida.ValidarVenda(10, 40, 480, null, null, Hoje, null, Hoje).Keys);
        Assert.Contains("Peso", ServicoVendaEComida.ValidarVenda(10, 40, null, 300, null, Hoje, null, Hoje).Keys);
        Assert.Contains("Animais", ServicoVendaEComida.ValidarVenda(41, 40, 480, 300, null, Hoje, null, Hoje).Keys);
        Assert.Empty(ServicoVendaEComida.ValidarVenda(40, 40, null, null, 90000, Hoje, "Frigorífico", Hoje));
        // 10 x 480 kg / 30 kg por arroba x R$ 300
        Assert.Equal(48000, ServicoVendaEComida.Valor(10, 480, 300, null, 30));
        var venda = new Venda(1, Guid.NewGuid(), "Garrotes", Hoje, 10, 480, null, 48000, null, false);
        Assert.Equal(300, venda.PorArroba(30));
        Assert.Equal(4800, venda.PorCabeca);
    }

    [Fact]
    public void Margem_ComOQueEstaLancado()
    {
        var lote = Guid.NewGuid();
        var vendas = new[] { new Venda(1, lote, "Garrotes", Hoje, 20, 480, 300, 96000, null, true) };
        var suplementos = new[] { new Suplemento(1, TipoSuplemento.Palma, null, 30, null, Hoje.AddDays(-100), Hoje.AddDays(-10)) };
        var compras = new[] { new CompraRacao(1, Palma, 10000, 1500, Hoje.AddDays(-120)) };
        var despesas = new[] { new Despesa(1, CategoriaDespesa.Outros, null, 500, Hoje, lote, "Garrotes") };
        var saude = new[] { new EventoSaude(1, lote, "Garrotes", TipoSaude.Vacina, Hoje, "Aftosa", null, null, 200, null, null) };
        var m = ServicoVendaEComida.Margem(vendas, suplementos, 20, compras, despesas, saude, 1000, Hoje);
        // 30 kg x 20 animais x 90 dias x R$ 0,15
        Assert.Equal(8100, m.Racao);
        Assert.Equal(96000 - 8100 - 500 - 200 - 1000, m.Margem);
        Assert.False(m.FaltaPrecoDaRacao);
    }

    [Fact]
    public void Reserva_CorteEntraNoEstoqueSemMudarOPreco()
    {
        var reserva = new ReservaNoCampo(1, TipoReserva.Palma, "Palmal", null, null, 40, Hoje.AddDays(-30), 5000);
        Assert.Equal(35000, reserva.RestaKg);
        var entradas = ServicoVendaEComida.ComoEntradas([new CorteDaReserva(7, 1, TipoReserva.Palma, Hoje.AddDays(-1), 800)]).ToList();
        var compras = new List<CompraRacao> { new(1, Palma, 1000, 150, Hoje.AddDays(-5)) };
        compras.AddRange(entradas);
        var s = Assert.Single(new ServicoEstoque(Frases.Padrao).Calcular(compras, [], [], Hoje));
        Assert.Equal(1800, s.SaldoKg);
        Assert.Equal(0.15m, s.PrecoKg);
        Assert.Equal(35000, Assert.Single(ServicoVendaEComida.RestoNoCampo([reserva], Hoje)).Kg);
    }

    [Fact]
    public void Calculadoras()
    {
        Assert.Equal(new ResultadoSilagem(80, 266), ServicoVendaEComida.Silagem(10, 10, 20, 300));
        Assert.Equal(new ResultadoPalma(81, 2.7m), ServicoVendaEComida.Palma(30, 30, 90, 30));
        var c = ServicoVendaEComida.ComprarOuProduzir(12000, 80, 0.4m);
        Assert.Equal(0.15m, c.ProduzirKg);
        Assert.Equal(0.25m, c.DiferencaKg);
    }

    [Fact]
    public void SeAFonteSecar_ParaOndeLevarOsLotes()
    {
        var lote = Guid.NewGuid();
        var entradas = new EntradasAutonomia(Guid.NewGuid(), Hoje, [], [], [], [], [],
            [new Estrutura(1, TipoEstrutura.Cisterna, "Cisterna", null, null, null, null, 20000, 100, Hoje),
             new Estrutura(2, TipoEstrutura.Poco, "Poço", null, null, null, null)],
            [new LoteNaConta(new LoteBebendo(lote, "Garrotes", 4, null), null, 1)]);
        var secar = new ServicoAutonomia().SeSecar(entradas, new ServicoEstoque(Frases.Padrao),
            new ServicoRepresa(Frases.Padrao, new ConfiguracaoRepresa(), new ConfiguracaoGado()));
        var s = Assert.Single(secar);
        Assert.Equal(("Cisterna", 4), (s.Fonte, s.Animais));
        var alternativa = Assert.Single(s.Alternativas);
        Assert.Equal("Poço", alternativa.Nome);
        Assert.True(alternativa.NaoAcaba);
    }
}
