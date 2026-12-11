using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>A chuva de um mês contra o normal daquele mês.</summary>
public enum NivelChuva { SemDado, EstacaoSeca, MuitoAbaixo, Abaixo, Normal, Acima }

/// <summary>O pasto de uma área num mês contra a faixa normal daquele mês nos anos anteriores.</summary>
public enum PastoNoMes { SemDado, MuitoMaisSeco, MaisSeco, Normal, MaisVerde }

/// <summary>Uma área no relatório: o nome e as leituras válidas do satélite (de onde sai o pasto mês a mês).</summary>
public sealed record AreaDoRelatorio(string Nome, IReadOnlyList<LeituraPonto> Leituras);

/// <summary>Um mês do relatório: a chuva, o normal dela, o nível e o pasto de cada área.</summary>
/// <param name="Pastos">Na ordem das áreas recebidas.</param>
public sealed record MesDoRelatorio(int Ano, int Mes, double? ChuvaMm, double? ChuvaNormalMm, NivelChuva Chuva, IReadOnlyList<PastoNoMes> Pastos);

/// <summary>O relatório de seca de 12 meses completos: os meses, as áreas e o resumo em frases.</summary>
public sealed record RelatorioSeca(int AnoInicio, int MesInicio, int AnoFim, int MesFim, IReadOnlyList<string> Areas,
    IReadOnlyList<MesDoRelatorio> Meses, IReadOnlyList<string> Resumo);

/// <summary>
/// Relatório de seca para crédito e seguro (entrega 7), sem banco e sem tela. Mês a mês, nos últimos 12 meses completos:
/// <list type="bullet">
/// <item><b>Chuva</b> (CHIRPS ou pluviômetro, como a tela Chuva): o total do mês contra a mediana do mesmo mês nos anos
/// anteriores com o mês completo (pelo menos <see cref="MinimoAnos"/>). Menos da metade do normal: muito abaixo; até 80%:
/// abaixo; até 120%: normal; mais: acima. Mês cujo normal é menor que <see cref="NormalDaEstacaoSeca"/> mm é estação seca
/// (qualquer chuva muda muito a porcentagem).</item>
/// <item><b>Pasto</b> (Sentinel-2 e, quando enviado, Landsat 8 e 9 já na escala do Sentinel-2): a mediana do verde no mês contra a faixa normal daquele mês só com os anos anteriores
/// (o próprio ano não entra): abaixo do menor valor já visto, muito mais seco; abaixo do p25, mais seco; até o p75, normal;
/// acima, mais verde.</item>
/// </list>
/// É um registro do que foi medido, não laudo: o profissional da área confere e assina.
/// </summary>
public sealed class ServicoRelatorioSeca(Frases frases)
{
    public const int Meses = 12;
    public const int MinimoAnos = 3;
    public const double NormalDaEstacaoSeca = 10;
    /// <summary>O mês conta com dado de chuva quando tem pelo menos 90% dos dias.</summary>
    public const double CoberturaMinima = 0.9;

    private FrasesRelatorioSeca Textos => frases.RelatorioSeca;

    public RelatorioSeca Montar(IReadOnlyList<ChuvaDia> chuva, IReadOnlyList<AreaDoRelatorio> areas, DateOnly hoje)
    {
        var fim = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-1);
        var inicio = fim.AddMonths(-(Meses - 1));
        var totais = TotaisMensais(chuva);
        // Faixa de cada área calculada uma vez por ano do relatório (só com os anos anteriores a ele)
        var faixas = areas.Select(a => Enumerable.Range(inicio.Year, fim.Year - inicio.Year + 1).ToDictionary(ano => ano,
            ano => CalculoFaixaNormal.Calcular(a.Leituras.Where(l => l.Valida).Select(l => new LeituraDoDia(l.Data, l.Ndvi, l.Ndti)), ano))).ToList();

        var meses = new List<MesDoRelatorio>();
        for (var m = inicio; m <= fim; m = m.AddMonths(1))
        {
            var (ano, mes) = (m.Year, m.Month);
            double? mm = totais.TryGetValue((ano, mes), out var t) ? t : null;
            var anteriores = totais.Where(x => x.Key.Mes == mes && x.Key.Ano < ano).Select(x => x.Value).ToList();
            double? normal = anteriores.Count >= MinimoAnos ? LeituraDoPastoService.Mediana(anteriores) : null;
            var pastos = areas.Select((a, i) =>
            {
                var noMes = a.Leituras.Where(l => l.Valida && l.Data.Year == ano && l.Data.Month == mes).Select(l => l.Ndvi).ToList();
                var faixa = faixas[i][ano].FirstOrDefault(f => f.Indice == Indice.Ndvi && f.Mes == mes);
                return noMes.Count == 0 || faixa is not { AnosUsados: >= MinimoAnos } ? PastoNoMes.SemDado : Pasto(LeituraDoPastoService.Mediana(noMes), faixa);
            }).ToList();
            meses.Add(new(ano, mes, mm, normal, Nivel(mm, normal), pastos));
        }
        return new(inicio.Year, inicio.Month, fim.Year, fim.Month, [.. areas.Select(a => a.Nome)], meses, Resumo(meses, areas, hoje));
    }

    /// <summary>Total de chuva de cada mês com pelo menos 90% dos dias com dado.</summary>
    public static Dictionary<(int Ano, int Mes), double> TotaisMensais(IEnumerable<ChuvaDia> chuva) =>
        chuva.GroupBy(c => (c.Data.Year, c.Data.Month))
            .Where(g => g.Count() >= CoberturaMinima * DateTime.DaysInMonth(g.Key.Year, g.Key.Month))
            .ToDictionary(g => (g.Key.Year, g.Key.Month), g => Math.Round(g.Sum(c => c.Mm), 1));

    public static NivelChuva Nivel(double? mm, double? normal)
    {
        if (mm is null || normal is null) return NivelChuva.SemDado;
        if (normal < NormalDaEstacaoSeca) return NivelChuva.EstacaoSeca;
        var razao = mm.Value / normal.Value;
        return razao < 0.5 ? NivelChuva.MuitoAbaixo : razao < 0.8 ? NivelChuva.Abaixo : razao <= 1.2 ? NivelChuva.Normal : NivelChuva.Acima;
    }

    public static PastoNoMes Pasto(double ndvi, FaixaMes faixa) =>
        ndvi < faixa.Menor ? PastoNoMes.MuitoMaisSeco : ndvi < faixa.P25 ? PastoNoMes.MaisSeco : ndvi <= faixa.P75 ? PastoNoMes.Normal : PastoNoMes.MaisVerde;

    private List<string> Resumo(List<MesDoRelatorio> meses, IReadOnlyList<AreaDoRelatorio> areas, DateOnly hoje)
    {
        var lista = new List<string>();
        var comparaveis = meses.Count(m => m.Chuva is NivelChuva.MuitoAbaixo or NivelChuva.Abaixo or NivelChuva.Normal or NivelChuva.Acima);
        var abaixo = meses.Count(m => m.Chuva is NivelChuva.MuitoAbaixo or NivelChuva.Abaixo);
        var metade = meses.Count(m => m.Chuva == NivelChuva.MuitoAbaixo);
        if (comparaveis > 0)
            lista.Add(Preencher(Textos.ResumoChuva, ("abaixo", abaixo), ("total", comparaveis), ("metade", metade)));
        for (var i = 0; i < areas.Count; i++)
        {
            var secos = meses.Count(m => m.Pastos[i] is PastoNoMes.MaisSeco or PastoNoMes.MuitoMaisSeco);
            var comDado = meses.Count(m => m.Pastos[i] != PastoNoMes.SemDado);
            if (comDado > 0)
                lista.Add(Preencher(Textos.ResumoPasto, ("area", areas[i].Nome), ("secos", secos), ("total", comDado),
                    ("muito", meses.Count(m => m.Pastos[i] == PastoNoMes.MuitoMaisSeco))));
        }
        if (lista.Count == 0) lista.Add(Textos.SemDado);
        return lista;
    }

    public string NomeDo(NivelChuva nivel) => nivel switch
    {
        NivelChuva.EstacaoSeca => Textos.EstacaoSeca,
        NivelChuva.MuitoAbaixo => Textos.MuitoAbaixo,
        NivelChuva.Abaixo => Textos.Abaixo,
        NivelChuva.Normal => Textos.Normal,
        NivelChuva.Acima => Textos.Acima,
        _ => Textos.SemDadoCurto,
    };

    public string NomeDo(PastoNoMes pasto) => pasto switch
    {
        PastoNoMes.MuitoMaisSeco => Textos.PastoMuitoSeco,
        PastoNoMes.MaisSeco => Textos.PastoSeco,
        PastoNoMes.Normal => Textos.Normal,
        PastoNoMes.MaisVerde => Textos.PastoVerde,
        _ => Textos.SemDadoCurto,
    };
}
