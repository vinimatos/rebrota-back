using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Um corte de 1 m² (capim seco por hectare, média dos cortes do dia no pasto) e o verde do satélite mais perto do dia.</summary>
public sealed record ParCorteSatelite(Guid AreaId, DateOnly Data, decimal KgSecoHa, double Ndvi);

/// <summary>
/// A reta da fazenda: capim seco por hectare = <see cref="A"/> + <see cref="B"/> × verde do satélite, com o erro típico
/// (<see cref="ErroKgHa"/>, o desvio dos cortes em torno da reta) e quantos cortes e pastos entraram.
/// </summary>
public sealed record CalibracaoCapim(double A, double B, double ErroKgHa, int Pares, int Pastos, double R2);

/// <summary>O capim de um pasto pelo satélite, na data da leitura: o centro e a faixa (± erro), em kg de capim seco por tarefa.</summary>
public sealed record CapimDoSatelite(Guid AreaId, DateOnly Leitura, decimal KgSecoPorTarefa, decimal De, decimal Ate);

/// <summary>Um pasto que perde força: o auge do verde a cada inverno caindo, descontada a chuva, desde <see cref="DesdeAno"/>.</summary>
/// <param name="ComChuva">A conta descontou a chuva de cada ano (falso: sem chuva medida que bastasse, só o verde).</param>
public sealed record PerdaDeForca(Guid AreaId, string Nome, int DesdeAno, int Invernos, bool ComChuva);

/// <summary>
/// O satélite na conta do capim, sem banco e sem tela. Os limites vêm de publicações da Embrapa:
/// <list type="bullet">
/// <item>Calibração: os cortes de 1 m² com o peso seco da fazenda contra o verde medido pelo satélite no mesmo pasto,
/// no máximo <see cref="DiasDoPar"/> dias de diferença (a volta do Sentinel-2, que passa a cada 5 dias). Cada pasto e dia
/// só entra com <see cref="MinimoCortesNoDia"/> cortes, para a média representar o pasto inteiro, que é o que o satélite
/// mede ("em geral, são retiradas de 10 a 30 amostras": Embrapa Rondônia, Método do quadrado, 2006; 10 por piquete na
/// Embrapa Cerrados, Boletim 191, 2007). A reta tem de subir e explicar pelo menos <see cref="R2Minimo"/> da variação com
/// <see cref="MinimoPares"/> pares ou mais: no Boletim 191, a reta da estimativa indireta com R² de 0,50 é "considerada
/// baixa" e a usada tem 0,71. Com 6 pares e R² de 0,7, a reta também passa no teste F a 5% (F = 9,3 &gt; 7,7). Sem isso,
/// nada: o pasto sem medida fica fora da conta, como antes.</item>
/// <item>Estimativa: a leitura válida mais nova (até <see cref="DiasDaLeitura"/> dias) na reta, com a faixa do erro. A
/// conta da lotação usa a ponta de baixo (a mais segura para o gado).</item>
/// <item>Perda de força: o método da Embrapa Monitoramento por Satélite (Andrade et al., Boletim de Pesquisa 19, 2011;
/// Andrade et al., Embrapa, 2017 e 2023): a reta dos mínimos quadrados sobre o verde máximo de cada ano, em pelo menos
/// <see cref="MinimoInvernos"/> anos (a série do boletim), com inclinação abaixo de −<see cref="QuedaMinimaPorAno"/> por ano,
/// o nível "moderado" de degradação, o que bateu com os pastos degradados do IBGE (r = 0,88). Aqui o ano é o inverno
/// (a época das chuvas da fazenda e mais <see cref="MesesDepoisDaChuva"/> meses), onde está o auge no semiárido. Como o boletim atribui parte da variação entre anos à chuva, com chuva
/// medida e variando entre os invernos a queda tem de continuar depois de descontada a chuva (só tira avisos, nunca
/// acrescenta). Um nível só, "pasto mais fraco", pois o estudo de 2023 achou concordância baixa ao separar três graus de
/// degradação e indica usar duas classes.</item>
/// </list>
/// </summary>
public sealed class ServicoCapimPeloSatelite(Frases frases)
{
    public const int DiasDoPar = 5;
    public const int MinimoCortesNoDia = 10;
    public const int MinimoPares = 6;
    public const double R2Minimo = 0.7;
    public const int DiasDaLeitura = 20;

    public const int MinimoInvernos = 6;
    public const double QuedaMinimaPorAno = 0.005;
    /// <summary>Um inverno só entra na conta da chuva com pelo menos esta parte dos dias da época das chuvas com chuva medida.</summary>
    public const double CoberturaDaChuva = 0.9;
    /// <summary>O verde ainda está no auge por uns meses depois que a época das chuvas acaba.</summary>
    public const int MesesDepoisDaChuva = 2;
    /// <summary>Abaixo desta variação da chuva entre os invernos (desvio ÷ média), a chuva conta como parecida e não se desconta.</summary>
    public const double VariacaoDaChuva = 0.1;

    private FrasesCapimPeloSatelite T => frases.CapimPeloSatelite;

    /// <summary>
    /// Os pares corte × satélite: a média dos cortes com peso seco de cada pasto e dia (só com
    /// <see cref="MinimoCortesNoDia"/> cortes ou mais), com a leitura mais perto.
    /// </summary>
    public static IReadOnlyList<ParCorteSatelite> Pares(IEnumerable<(Guid AreaId, CorteCapim Corte)> cortes,
        IReadOnlyDictionary<Guid, List<LeituraPonto>> leituras) =>
        [.. cortes.Select(c => (c.AreaId, c.Corte.Data, Kg: ServicoCapim.KgSecoPorHectare(c.Corte)))
            .Where(c => c.Kg is not null)
            .GroupBy(c => (c.AreaId, c.Data))
            .Where(g => g.Count() >= MinimoCortesNoDia)
            .Select(g => (g.Key.AreaId, g.Key.Data, Kg: g.Average(c => c.Kg!.Value),
                Leitura: (leituras.GetValueOrDefault(g.Key.AreaId) ?? [])
                    .Where(l => l.Valida && Math.Abs(l.Data.DayNumber - g.Key.Data.DayNumber) <= DiasDoPar)
                    .OrderBy(l => Math.Abs(l.Data.DayNumber - g.Key.Data.DayNumber)).FirstOrDefault()))
            .Where(x => x.Leitura is not null)
            .Select(x => new ParCorteSatelite(x.AreaId, x.Data, Math.Round(x.Kg, 0), x.Leitura!.Ndvi))
            .OrderBy(p => p.Data)];

    /// <summary>A reta da fazenda pelos mínimos quadrados, ou nula quando os cortes não bastam (ver as regras acima).</summary>
    public static CalibracaoCapim? Calibrar(IReadOnlyList<ParCorteSatelite> pares)
    {
        if (pares.Count < MinimoPares) return null;
        var (x, y) = (pares.Select(p => p.Ndvi).ToArray(), pares.Select(p => (double)p.KgSecoHa).ToArray());
        if (Reta(x, y) is not var (a, b) || b <= 0) return null;
        var mediaY = y.Average();
        var residuos = x.Zip(y, (xi, yi) => yi - (a + b * xi)).ToArray();
        var sqTotal = y.Sum(v => (v - mediaY) * (v - mediaY));
        var sqResiduo = residuos.Sum(r => r * r);
        var r2 = sqTotal == 0 ? 0 : 1 - sqResiduo / sqTotal;
        if (r2 < R2Minimo) return null;
        var erro = Math.Sqrt(sqResiduo / (pares.Count - 2));
        return new(a, b, erro, pares.Count, pares.Select(p => p.AreaId).Distinct().Count(), r2);
    }

    /// <summary>A reta y = a + b·x pelos mínimos quadrados (nula sem variação em x).</summary>
    public static (double A, double B)? Reta(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        var (mx, my) = (x.Average(), y.Average());
        var sxx = x.Sum(v => (v - mx) * (v - mx));
        if (sxx == 0) return null;
        var b = x.Zip(y, (xi, yi) => (xi - mx) * (yi - my)).Sum() / sxx;
        return (my - b * mx, b);
    }

    /// <summary>O capim do pasto pela leitura válida mais nova (até <see cref="DiasDaLeitura"/> dias), na reta; nulo sem leitura recente.</summary>
    public static CapimDoSatelite? Estimar(CalibracaoCapim c, Guid areaId, IReadOnlyList<LeituraPonto> leituras, DateOnly hoje)
    {
        var ultima = leituras.Where(l => l.Valida && l.Data <= hoje && hoje.DayNumber - l.Data.DayNumber <= DiasDaLeitura).MaxBy(l => l.Data);
        if (ultima is null) return null;
        var kgHa = Math.Max(0, c.A + c.B * ultima.Ndvi);
        decimal Tarefa(double v) => ServicoCapim.KgPorTarefa((decimal)Math.Max(0, v));
        return new(areaId, ultima.Data, Tarefa(kgHa), Tarefa(kgHa - c.ErroKgHa), Tarefa(kgHa + c.ErroKgHa));
    }

    /// <summary>
    /// O pasto perde força? Os invernos completos (a época das chuvas e os meses logo depois, já passados), o auge do
    /// verde de cada um e a inclinação da reta entre os anos (o método da Embrapa); com chuva medida que baste em todos e
    /// variando entre eles, a queda tem de continuar depois de descontar a chuva. Nulo quando não perde força ou quando os
    /// invernos não bastam. <see cref="PerdaDeForca.DesdeAno"/> é o primeiro inverno da série.
    /// </summary>
    public static PerdaDeForca? PerdeForca(Guid areaId, string nome, IReadOnlyList<LeituraPonto> leituras, IReadOnlyList<ChuvaDia> chuva,
        EpocaDasChuvas epoca, DateOnly hoje)
    {
        var meses = epoca.Meses + MesesDepoisDaChuva;
        var ultimoCompleto = epoca.Inicio(epoca.AnoDe(hoje)).AddMonths(meses) <= hoje ? epoca.AnoDe(hoje) : epoca.AnoDe(hoje) - 1;
        var invernos = leituras.Where(l => l.Valida)
            .Select(l => (Inverno: EpocaDasChuvas.Distancia(epoca.MesInicio, l.Data.Month) < meses ? epoca.AnoDe(l.Data) : -1, l.Data, l.Ndvi))
            .Where(l => l.Inverno >= 0 && l.Inverno <= ultimoCompleto)
            .GroupBy(l => l.Inverno)
            .Select(g => (Ano: g.Key, Auge: g.GroupBy(l => l.Data.Month).Select(m => Mediana([.. m.Select(l => l.Ndvi)])).Max(),
                Meses: g.Select(l => l.Data.Month).Distinct().Count()))
            .Where(i => i.Meses >= 5)
            .OrderBy(i => i.Ano).ToList();
        if (invernos.Count < MinimoInvernos) return null;

        var mm = invernos.Select(i => ChuvaDoInverno(chuva, epoca, i.Ano)).ToList();
        var comChuva = mm.All(m => m is not null);
        var anos = invernos.Select(i => (double)i.Ano).ToArray();
        var auges = invernos.Select(i => i.Auge).ToArray();
        // A inclinação do verde máximo entre os anos, como no boletim da Embrapa
        if (Reta(anos, auges) is not var (_, queda) || queda >= -QuedaMinimaPorAno) return null;
        // Com a chuva medida e variando entre os anos, a queda tem de continuar sem a parte que a chuva explica
        if (comChuva)
        {
            var chuvas = mm.Select(m => m!.Value).ToArray();
            var mediaChuva = chuvas.Average();
            var variacao = mediaChuva > 0 ? Math.Sqrt(chuvas.Sum(c => (c - mediaChuva) * (c - mediaChuva)) / chuvas.Length) / mediaChuva : 0;
            if (variacao >= VariacaoDaChuva && Reta(chuvas, auges) is var (a, b))
            {
                double[] sobra = [.. auges.Select((v, i) => v - (a + b * chuvas[i]))];
                if (Reta(anos, sobra) is not var (_, semChuva) || semChuva >= -QuedaMinimaPorAno) return null;
            }
        }
        return new(areaId, nome, invernos[0].Ano, invernos.Count, comChuva);
    }

    private static double Mediana(double[] v)
    {
        Array.Sort(v);
        return v.Length % 2 == 1 ? v[v.Length / 2] : (v[v.Length / 2 - 1] + v[v.Length / 2]) / 2;
    }

    /// <summary>A chuva da época, ou nula com menos de <see cref="CoberturaDaChuva"/> dos dias medidos.</summary>
    private static double? ChuvaDoInverno(IReadOnlyList<ChuvaDia> chuva, EpocaDasChuvas epoca, int ano)
    {
        var (de, ate) = (epoca.Inicio(ano), epoca.Fim(ano));
        var dias = chuva.Where(c => c.Data >= de && c.Data <= ate).ToList();
        return dias.Count >= (ate.DayNumber - de.DayNumber + 1) * CoberturaDaChuva ? dias.Sum(c => c.Mm) : null;
    }

    /// <summary>O ponto de atenção do pasto que perde força (o mais leve dos pastos: pede conferência, não é urgência).</summary>
    public PontoDeAtencao Ponto(PerdaDeForca p, DateOnly hoje) => new(RecursoAtencao.Pasto, 1, p.AreaId, p.Nome, T.PerdeForcaRotulo,
        Preencher(p.ComChuva ? T.PerdeForcaComChuva : T.PerdeForca, ("ano", p.DesdeAno), ("invernos", p.Invernos)),
        T.PerdeForcaPorQue, T.PerdeForcaConferir, null, OrigemDado.Satelite);

    public string SemCalibracao => T.SemCalibracao;
}
