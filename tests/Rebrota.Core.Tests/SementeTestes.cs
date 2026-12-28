using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Os números da conta da semente: os da cartilha, e o mínimo só nos capins de semente fraca.</summary>
public sealed class SementeTestes
{
    private static readonly ServicoCapimPorTerra Capins = new(Frases.Padrao);
    private static readonly ServicoSemente Servico = new(Frases.Padrao, Capins);
    private static readonly RespostasDoSolo Terra = new(TipoDeTerra.Areia, QuantaPedra.QuaseNada, false, false, null, null, null);

    [Fact]
    public void SemTerraContada_TodosOsCapins_SemDizerQueCombina()
    {
        var conta = Servico.Montar(null, null);
        Assert.Equal([CapimParaPlantar.Buffel, CapimParaPlantar.Corrente, CapimParaPlantar.Andropogon, CapimParaPlantar.Massai, CapimParaPlantar.PiataPaiaguas,
            CapimParaPlantar.Marandu], conta.Capins.Select(c => c.Capim));
        Assert.All(conta.Capins, c => { Assert.Null(c.NaTerra); Assert.Equal(6m, c.KgViavelPorHectare); });
        Assert.Equal([CapimParaPlantar.Buffel, CapimParaPlantar.Corrente, CapimParaPlantar.Andropogon], conta.Capins.Where(c => c.Minimo is not null).Select(c => c.Capim));
        Assert.Empty(conta.Avisos);
    }

    [Fact]
    public void ComATerraContada_SegueAOrdemDaTela_EAvisaDaPedra()
    {
        var chuva = new ChuvaMediaDoAno(660, 2018, 2025);
        var r = Terra with { Empoca = true, Pedra = QuantaPedra.Muita };
        var naTerra = Capins.Avaliar(r, chuva, [])!;
        var conta = Servico.Montar(r, naTerra);
        // A humidícola aparece em "que capim combina" e não aqui: não há quantidade dela nas fontes
        Assert.Contains(naTerra.Capins, c => c.Capim == CapimParaPlantar.Humidicola);
        Assert.Equal(naTerra.Capins.Where(c => c.Capim != CapimParaPlantar.Humidicola), conta.Capins.Select(c => c.NaTerra!));
        Assert.Equal(ComoCombina.NaoCombina, Assert.Single(conta.Capins, c => c.Capim == CapimParaPlantar.Buffel).NaTerra!.Como);
        Assert.Equal([Frases.Padrao.ContaSemente.Pedra], conta.Avisos);
        Assert.NotEmpty(Frases.Padrao.ContaSemente.Pedra);
    }
}
