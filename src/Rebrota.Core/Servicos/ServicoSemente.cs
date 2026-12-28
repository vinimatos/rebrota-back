using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Um capim na conta da semente: quanta semente que nasce pede por hectare e, nos capins de semente fraca, o mínimo de semente
/// do saco. <paramref name="NaTerra"/>: como ele combina com a terra do pasto, quando o produtor contou.
/// </summary>
public sealed record CapimParaSemear(CapimParaPlantar Capim, string Nome, decimal KgViavelPorHectare, MinimoDeSemente? Minimo, CapimNaTerra? NaTerra);

/// <summary>Com o valor cultural abaixo de <paramref name="AbaixoDoValorCultural"/>%, nunca menos de <paramref name="KgPorHectare"/> kg.</summary>
public sealed record MinimoDeSemente(decimal AbaixoDoValorCultural, decimal KgPorHectare);

/// <summary>O que a tela precisa para fazer a conta da semente no aparelho, também sem sinal.</summary>
public sealed record ContaDaSemente(IReadOnlyList<CapimParaSemear> Capins, IReadOnlyList<string> Avisos);

/// <summary>
/// "Quanto vou gastar com semente": os números da conta (docs/estudo-capim-por-solo.md, com as fontes). Kg por hectare =
/// semente viável por hectare ÷ valor cultural do rótulo. A humidícola fica de fora: as fontes lidas não dão a quantidade
/// dela; na tela, "Outro capim" usa a que o técnico passar.
/// </summary>
public sealed class ServicoSemente(Frases frases, ServicoCapimPorTerra capins)
{
    /// <summary>Sementes puras viáveis por hectare (cartilha Forrageiras para o Semiárido, SENAR/CNA).</summary>
    public const decimal KgViavelPorHectare = 6m;

    /// <summary>
    /// "30 kg/ha" para andropógon, buffel áridus e corrente com valor cultural abaixo de 40% (a mesma cartilha). Com 15% a conta
    /// passa disso e vale a conta: 40 kg, o que a Embrapa plantou em Baixa Grande (Comunicado Técnico 177, Tabela 3).
    /// </summary>
    public static readonly MinimoDeSemente DaSementeFraca = new(40m, 30m);

    /// <param name="r">O que o produtor contou da terra. Nulo quando não contou nada.</param>
    /// <param name="naTerra">Que capim combina com ela, na ordem da tela.</param>
    public ContaDaSemente Montar(RespostasDoSolo? r, CapinsDaTerra? naTerra)
    {
        var daTerra = naTerra?.Capins.ToDictionary(c => c.Capim) ?? [];
        var ordem = naTerra?.Capins.Select(c => c.Capim) ?? Enum.GetValues<CapimParaPlantar>();
        return new([.. ordem.Where(c => c != CapimParaPlantar.Humidicola).Select(c => new CapimParaSemear(c, capins.Nome(c), KgViavelPorHectare,
                c is CapimParaPlantar.Buffel or CapimParaPlantar.Corrente or CapimParaPlantar.Andropogon ? DaSementeFraca : null, daTerra.GetValueOrDefault(c)))],
            r?.Pedra == QuantaPedra.Muita ? [frases.ContaSemente.Pedra] : []);
    }
}
