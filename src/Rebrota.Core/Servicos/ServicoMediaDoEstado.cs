using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>A média da arroba de um mês no estado (<c>media_mensal_estado</c>) e de onde ela veio.</summary>
public sealed record MediaDoMes(int Ano, int Mes, decimal Preco, string Fonte);

/// <summary>Um mês do gráfico de vários anos: a média do estado, nula no mês que falta (o gráfico mostra o buraco).</summary>
public sealed record MesDaSerie(int Ano, int Mes, decimal? Preco);

/// <summary>A média de um ano, pelos meses que ele tem. <see cref="Meses"/> abaixo de 12: o ano ainda não fechou ou falta mês.</summary>
public sealed record MediaDoAno(int Ano, decimal Media, int Meses, int UltimoMes)
{
    public bool Completo => Meses == 12;
}

/// <summary>Os meses em que a arroba costumou ficar mais alta e mais baixa no ano, na ordem do calendário.</summary>
public sealed record EpocaDoPreco(IReadOnlyList<int> Altos, IReadOnlyList<int> Baixos);

/// <summary>
/// Como a arroba andou em vários anos no estado da fazenda, pela média de cada mês (o gráfico da praça mostra só 12
/// meses). Sem banco e sem tela. Só o que já aconteceu: a média de cada ano e os meses em que o preço costumou ficar mais
/// alto e mais baixo; nada de previsão.
/// </summary>
public static class ServicoMediaDoEstado
{
    /// <summary>Com menos meses que isso, o gráfico da praça (12 meses) já mostra o que há: o bloco não aparece.</summary>
    public const int MinimoMeses = 24;

    /// <summary>A época do ano só com pelo menos tantos anos completos: com menos, um ano fora do comum decide sozinho.</summary>
    public const int MinimoAnosCompletos = 3;

    /// <summary>Quantos meses entram em "mais alta" e em "mais baixa".</summary>
    public const int MesesNaEpoca = 2;

    /// <summary>
    /// Diferença mínima, em porcentagem da média do ano, entre o mês que costumou ser o mais alto e o mais baixo. Abaixo
    /// disso o preço quase não muda no ano, e dizer "mais alta em..." enganaria.
    /// </summary>
    public const decimal EpocaMinimaPct = 3m;

    /// <summary>Os meses até o de <paramref name="hoje"/> (mês que ainda não chegou fica de fora), um por mês, do mais velho para o mais novo.</summary>
    public static IReadOnlyList<MediaDoMes> AteHoje(IEnumerable<MediaDoMes> meses, DateOnly hoje) =>
        [.. meses.Where(m => Indice(m.Ano, m.Mes) <= Indice(hoje.Year, hoje.Month) && m.Preco > 0)
            .GroupBy(m => (m.Ano, m.Mes)).Select(g => g.First()).OrderBy(m => Indice(m.Ano, m.Mes))];

    /// <summary>Todos os meses do primeiro ao último, sem pular nenhum (o que falta vem sem preço).</summary>
    public static IReadOnlyList<MesDaSerie> Serie(IReadOnlyList<MediaDoMes> meses)
    {
        if (meses.Count == 0) return [];
        var porMes = meses.ToDictionary(m => Indice(m.Ano, m.Mes), m => m.Preco);
        var inicio = Indice(meses[0].Ano, meses[0].Mes);
        var fim = Indice(meses[^1].Ano, meses[^1].Mes);
        return [.. Enumerable.Range(inicio, fim - inicio + 1).Select(i => new MesDaSerie(i / 12, i % 12 + 1, porMes.TryGetValue(i, out var p) ? p : null))];
    }

    /// <summary>A média de cada ano, do mais velho para o mais novo.</summary>
    public static IReadOnlyList<MediaDoAno> Anos(IReadOnlyList<MediaDoMes> meses) =>
        [.. meses.GroupBy(m => m.Ano).OrderBy(g => g.Key)
            .Select(g => new MediaDoAno(g.Key, Math.Round(g.Average(m => m.Preco), 2, MidpointRounding.AwayFromZero), g.Count(), g.Max(m => m.Mes)))];

    /// <summary>
    /// Os <see cref="MesesNaEpoca"/> meses em que a arroba costumou ficar mais alta e os em que costumou ficar mais baixa:
    /// em cada ano completo, cada mês comparado à média daquele ano (assim um ano caro não pesa mais que um barato), e a
    /// média dessas comparações. Nula com menos de <see cref="MinimoAnosCompletos"/> anos completos ou com o preço quase
    /// igual o ano todo (<see cref="EpocaMinimaPct"/>).
    /// </summary>
    public static EpocaDoPreco? Epoca(IReadOnlyList<MediaDoMes> meses)
    {
        var completos = meses.GroupBy(m => m.Ano).Where(g => g.Select(m => m.Mes).Distinct().Count() == 12).ToList();
        if (completos.Count < MinimoAnosCompletos) return null;
        var relativo = completos
            .SelectMany(g =>
            {
                var media = g.Average(m => m.Preco);
                return g.Select(m => (m.Mes, Relativo: m.Preco / media));
            })
            .GroupBy(x => x.Mes)
            .Select(g => (Mes: g.Key, Relativo: g.Average(x => x.Relativo)))
            .OrderByDescending(x => x.Relativo).ThenBy(x => x.Mes)
            .ToList();
        if ((relativo[0].Relativo - relativo[^1].Relativo) * 100m < EpocaMinimaPct) return null;
        return new(Calendario(relativo.Take(MesesNaEpoca).Select(x => x.Mes)),
            Calendario(relativo.TakeLast(MesesNaEpoca).Select(x => x.Mes)));
    }

    /// <summary>Na ordem do calendário; dezembro e janeiro juntos ficam "dezembro e janeiro" (a virada do ano).</summary>
    private static List<int> Calendario(IEnumerable<int> meses)
    {
        var ordem = meses.Order().ToList();
        return ordem is [1, 12] ? [12, 1] : ordem;
    }

    private static int Indice(int ano, int mes) => ano * 12 + mes - 1;

    // ---------------------------------------------------------------------------------------------------- frases

    /// <summary>"Média da Bahia" (o nome da média do estado; a sigla quando não é de um estado).</summary>
    public static string NomeDaMedia(string uf) => LeitorAgroDoc.Praca(uf) ?? uf.Trim().ToUpperInvariant();

    /// <summary>"Média da Bahia desde 2017".</summary>
    public static string Titulo(string uf, int primeiroAno, FrasesEstadoMercado t) =>
        Preencher(t.Titulo, ("media", NomeDaMedia(uf)), ("ano", primeiroAno));

    /// <summary>"Gráfico da arroba do boi gordo, média da Bahia de cada mês, de 2017 a 2026".</summary>
    public static string GraficoRotulo(string uf, int de, int ate, FrasesEstadoMercado t)
    {
        var media = NomeDaMedia(uf);
        return Preencher(t.GraficoRotulo, ("media", char.ToLowerInvariant(media[0]) + media[1..]), ("de", de), ("ate", ate));
    }

    /// <summary>"Nesses anos, a arroba costumou ficar mais alta em novembro e dezembro e mais baixa em junho e julho."</summary>
    public static string Epoca(EpocaDoPreco epoca, FrasesEstadoMercado t) =>
        Preencher(t.Epoca, ("altos", Meses(epoca.Altos)), ("baixos", Meses(epoca.Baixos)));

    /// <summary>"2026", ou "2027 (até março)" quando o ano não tem os 12 meses.</summary>
    public static string Ano(MediaDoAno ano, FrasesEstadoMercado t) =>
        ano.Completo ? ano.Ano.ToString(Numeros.PtBr) : Preencher(t.AteMes, ("ano", ano.Ano.ToString(Numeros.PtBr)), ("mes", Datas.NomeDoMes(ano.UltimoMes)));

    /// <summary>"Médias mensais do estado: Agrolink" (as fontes dos meses mostrados, sem repetir).</summary>
    public static string Fonte(IEnumerable<MediaDoMes> meses, FrasesEstadoMercado t) =>
        Preencher(t.Fonte, ("fonte", string.Join(", ", meses.Select(m => m.Fonte).Distinct())));

    private static string Meses(IReadOnlyList<int> meses) => meses.Count switch
    {
        0 => "",
        1 => Datas.NomeDoMes(meses[0]),
        _ => string.Join(", ", meses.Take(meses.Count - 1).Select(Datas.NomeDoMes)) + " e " + Datas.NomeDoMes(meses[^1]),
    };
}
