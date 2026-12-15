using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Transforma a medida do produtor (até onde o capim chega no corpo e quanto do chão ele cobre) em quilos de capim seco
/// por tarefa, para a conta da lotação. Sempre uma faixa; a conta usa a ponta de baixo.
/// <list type="bullet">
/// <item>Massa por hectare onde há capim: base + kg por centímetro x altura, com os dois números dos parâmetros do pasto
/// (padrão 177 kg/ha e 111 kg/ha por cm: Embrapa Cerrados, Boletim de Pesquisa 191, 2007, braquiária; conferido com o
/// capim-buffel da Embrapa Semiárido, Documentos 313, 2023). Ver a migration 0104 e <c>docs/capim-pela-altura.md</c>.</item>
/// <item>Cada altura é uma faixa de centímetros (<see cref="Centimetros"/>), tirada da altura do corpo de um adulto:
/// tornozelo até uns 15 cm, canela até uns 35, joelho até uns 60, cintura até 1 metro.</item>
/// <item>A cobertura multiplica a massa pela parte do chão com capim (<see cref="Cobertura"/>): pouca de 10% a 40%, metade de
/// 40% a 70%, quase toda de 70% a 100%.</item>
/// </list>
/// As faixas de centímetros e de cobertura são do app (não da Embrapa): provisórias como os dois parâmetros.
/// O estado (verde ou seco) não muda os quilos: o capim seco em pé ainda pesa; ele fica gravado e aparece na frase.
/// </summary>
public static class ServicoCapimPelaAltura
{
    /// <summary>A faixa de centímetros de cada altura pelo corpo.</summary>
    public static (decimal De, decimal Ate) Centimetros(AlturaPeloCorpo altura) => altura switch
    {
        AlturaPeloCorpo.RenteAoChao => (0m, 5m),
        AlturaPeloCorpo.Tornozelo => (5m, 15m),
        AlturaPeloCorpo.Canela => (15m, 35m),
        AlturaPeloCorpo.Joelho => (35m, 60m),
        _ => (60m, 100m),
    };

    /// <summary>A parte do chão coberta de capim, em fração (de, até).</summary>
    public static (decimal De, decimal Ate) Cobertura(CoberturaDoChao cobertura) => cobertura switch
    {
        CoberturaDoChao.Pouca => (0.10m, 0.40m),
        CoberturaDoChao.Metade => (0.40m, 0.70m),
        _ => (0.70m, 1.00m),
    };

    /// <summary>Os kg de capim seco por tarefa, de 10 em 10, com os números dos parâmetros do pasto em uso.</summary>
    public static CapimPelaAltura Estimar(AlturaPeloCorpo altura, CoberturaDoChao cobertura, ParametrosPasto parametros)
    {
        var porCm = parametros.Valor(CatalogoParametrosPasto.ChaveCapimPorCm);
        var baseKg = parametros.Valor(CatalogoParametrosPasto.ChaveCapimBase);
        var (cmDe, cmAte) = Centimetros(altura);
        var (cobDe, cobAte) = Cobertura(cobertura);
        var hectaresPorTarefa = Tarefas.MetrosQuadrados / 10_000m;
        decimal PorTarefa(decimal cm, decimal fracao) => Math.Round((baseKg + porCm * cm) * fracao * hectaresPorTarefa / 10m, MidpointRounding.AwayFromZero) * 10m;
        return new(PorTarefa(cmDe, cobDe), PorTarefa(cmAte, cobAte));
    }
}
