using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Como o pasto pode ficar num prazo, comparado com o normal do mês da data alvo.</summary>
public enum TendenciaPasto { MaisSeco, TendeMaisSeco, PertoDoNormal, TendeMaisVerde, MaisVerde }

/// <summary>Uma linha do cartão "Como pode ficar": o mês alvo, o prazo e a tendência.</summary>
public sealed record PrevisaoNaTela(int HorizonteDias, DateOnly DataAlvo, TendenciaPasto Tendencia, string Frase);

/// <summary>
/// Previsão do pasto para o produtor (entrega 6), sem banco e sem tela. Recebe só previsões que passaram no portão 1
/// (<see cref="PortaoDoModelo.Liberadas"/>) e compara a faixa do verde (NDVI) na data alvo com a faixa normal daquele mês
/// (p25 a p75 dos anos anteriores), sem mostrar número:
/// <list type="bullet">
/// <item>a faixa inteira abaixo do normal: mais seco que o normal; a faixa inteira acima: mais verde;</item>
/// <item>o meio da faixa abaixo ou acima do normal, mas a faixa encostando nele: tende a ficar mais seco (ou mais verde);</item>
/// <item>o meio dentro do normal: perto do normal.</item>
/// </list>
/// O modelo não sabe a chuva que ainda vai cair: a frase diz "se a chuva vier como nos outros anos".
/// </summary>
public sealed class ServicoPrevisaoPasto(Frases frases)
{
    private FrasesPrevisaoPasto Textos => frases.PrevisaoPasto;

    public static TendenciaPasto Tendencia(double p10, double p50, double p90, FaixaMes normal) =>
        p90 < normal.P25 ? TendenciaPasto.MaisSeco
        : p10 > normal.P75 ? TendenciaPasto.MaisVerde
        : p50 < normal.P25 ? TendenciaPasto.TendeMaisSeco
        : p50 > normal.P75 ? TendenciaPasto.TendeMaisVerde
        : TendenciaPasto.PertoDoNormal;

    /// <summary>
    /// As linhas do cartão de uma área, do prazo mais curto ao mais longo: só previsões do verde, liberadas pelo portão,
    /// com data alvo depois de hoje e com a faixa normal do mês alvo. Um modelo por prazo (o primeiro por nome, se houver
    /// mais de um aprovado).
    /// </summary>
    public IReadOnlyList<PrevisaoNaTela> DaArea(IEnumerable<PrevisaoParaGravar> liberadas, IReadOnlyList<FaixaMes> faixas, TipoArea tipo,
        DateOnly hoje)
    {
        var sujeito = tipo == TipoArea.Caatinga ? Textos.SujeitoCaatinga : Textos.SujeitoPasto;
        return [.. liberadas.Select(p => p.Linha)
            .Where(l => l.Alvo == AlvoModelo.Ndvi && l.DataAlvo > hoje)
            .GroupBy(l => l.HorizonteDias).Select(g => g.OrderBy(l => l.Modelo, StringComparer.Ordinal).First())
            .OrderBy(l => l.HorizonteDias)
            .Select(l => (Linha: l, Normal: faixas.FirstOrDefault(f => f.Indice == Indice.Ndvi && f.Mes == l.DataAlvo.Month)))
            .Where(x => x.Normal is { AnosUsados: >= 3 })
            .Select(x =>
            {
                var tendencia = Tendencia(x.Linha.P10, x.Linha.P50, x.Linha.P90, x.Normal!);
                var frase = Preencher(Textos.Linha, ("mes", Datas.MesPorExtenso(x.Linha.DataAlvo.Year, x.Linha.DataAlvo.Month, hoje.Year)),
                    ("sujeito", sujeito), ("tendencia", NomeDa(tendencia)));
                return new PrevisaoNaTela(x.Linha.HorizonteDias, x.Linha.DataAlvo, tendencia, Datas.Maiuscula(frase));
            })];
    }

    public string Titulo => Textos.Titulo;
    public string Condicao => Textos.Condicao;

    private string NomeDa(TendenciaPasto t) => t switch
    {
        TendenciaPasto.MaisSeco => Textos.MaisSeco,
        TendenciaPasto.TendeMaisSeco => Textos.TendeMaisSeco,
        TendenciaPasto.TendeMaisVerde => Textos.TendeMaisVerde,
        TendenciaPasto.MaisVerde => Textos.MaisVerde,
        _ => Textos.PertoDoNormal,
    };
}
