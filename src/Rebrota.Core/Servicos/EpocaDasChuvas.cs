using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>De onde saiu a época das chuvas da fazenda.</summary>
public enum OrigemDaEpoca
{
    /// <summary>Faltam anos de chuva da fazenda: vale a comum do sertão.</summary>
    PoucosAnos,
    /// <summary>A chuva da fazenda bate com a comum do sertão.</summary>
    Comum,
    /// <summary>A chuva da fazenda tem uma época clara, diferente da comum (o leste do Nordeste, o Ceará).</summary>
    DaFazenda,
    /// <summary>A chuva se espalha pelo ano, sem época que se possa marcar: a chuva é procurada na comum e a seca são os meses mais secos.</summary>
    Espalhada,
}

/// <summary>
/// A época das chuvas de uma fazenda, sem banco e sem tela: começa no dia 1 de <see cref="MesInicio"/> e dura
/// <see cref="Meses"/> meses (pode virar o ano). No Nordeste ela muda de lugar para lugar: outubro a abril no oeste e no
/// centro, março a agosto em boa parte do agreste e do litoral. Ver docs/estudo-epoca-das-chuvas.md.
/// <list type="bullet">
/// <item>A média de cada mês sai dos anos completos de chuva (setembro a agosto, pelo menos <see cref="AnosMinimos"/>), alisada
/// com os meses vizinhos. A época é a sequência de meses que mais acumula chuva acima da média do ano (a ideia de Liebmann,
/// usada nos estudos do Nordeste), mais um mês de cada lado que chegue a <see cref="ParteDaMedia"/> da média.</item>
/// <item>Só vale com até <see cref="MesesMaximos"/> meses, com <see cref="ParteDaChuva"/> da chuva do ano dentro dela e saindo
/// igual (um mês a mais ou a menos) sem qualquer um dos anos. Fora disso a chuva é espalhada, e o app não crava data.</item>
/// <item>Os anos fecham em agosto e só entram em outubro: a época não muda no meio dela.</item>
/// </list>
/// </summary>
/// <param name="SecaInicio">O primeiro mês da seca: o que vem depois da época ou, com a chuva espalhada, o primeiro dos mais secos.</param>
/// <param name="Desde">O ano em que começa a chuva usada na conta; nulo com poucos anos.</param>
/// <param name="Ate">O ano em que ela acaba.</param>
public sealed record EpocaDasChuvas(int MesInicio, int Meses, OrigemDaEpoca Origem, int SecaInicio, int SecaMeses, int? Desde = null, int? Ate = null)
{
    public const int AnosMinimos = 6;
    public const int MesesMinimos = 3;
    public const int MesesMaximos = 7;
    public const double ParteDaMedia = 0.9;
    public const double ParteDaChuva = 0.65;
    /// <summary>Mês com dado de chuva em pelo menos tantos dias para entrar na conta.</summary>
    public const int DiasMinimosNoMes = 25;
    /// <summary>Quantos meses mais secos seguidos são a seca de quem tem a chuva espalhada.</summary>
    public const int MesesMaisSecos = 3;
    /// <summary>Quando se costuma vedar: os últimos meses antes da seca.</summary>
    public const int MesesDeVedar = 3;

    /// <summary>A época mais comum do sertão, de outubro a abril: vale sem anos de chuva da fazenda.</summary>
    public static readonly EpocaDasChuvas DoSertao = new(10, 7, OrigemDaEpoca.PoucosAnos, 5, 5);

    public int MesFim => Mes(MesInicio + Meses - 1);
    public int SecaFim => Mes(SecaInicio + SecaMeses - 1);
    public int VedarInicio => Mes(SecaInicio - MesesDeVedar + 12);
    public int VedarFim => Mes(SecaInicio + 11);

    /// <summary>O dia está dentro da época?</summary>
    public bool Contem(DateOnly dia) => Distancia(MesInicio, dia.Month) < Meses;

    /// <summary>O ano em que começou a época do dia; fora dela, a que passou.</summary>
    public int AnoDe(DateOnly dia) => dia.Month >= MesInicio ? dia.Year : dia.Year - 1;

    /// <summary>A época de agora; fora dela, a que vem.</summary>
    public int AnoQueVem(DateOnly dia) => Contem(dia) ? AnoDe(dia) : AnoDe(dia) + 1;

    public DateOnly Inicio(int ano) => new(ano, MesInicio, 1);
    public DateOnly Fim(int ano) => Inicio(ano).AddMonths(Meses).AddDays(-1);

    /// <summary>O dia está nos últimos meses antes da seca, quando se costuma vedar?</summary>
    public bool HoraDeVedar(DateOnly dia) => Distancia(VedarInicio, dia.Month) < MesesDeVedar;

    /// <summary>"2025/26", ou "2025" quando a época não vira o ano.</summary>
    public string Rotulo(int ano) => ViraOAno ? $"{ano}/{(ano + 1) % 100:00}" : $"{ano}";

    /// <summary>"2025/2026", ou "2025" quando a época não vira o ano.</summary>
    public string RotuloLongo(int ano) => ViraOAno ? $"{ano}/{ano + 1}" : $"{ano}";

    private bool ViraOAno => MesInicio + Meses - 1 > 12;

    /// <summary>Quantos meses de <paramref name="de"/> até <paramref name="mes"/>, andando para a frente (0 a 11).</summary>
    public static int Distancia(int de, int mes) => (mes - de + 12) % 12;

    /// <summary>A linha curta da tela: a época daqui ou, com a chuva espalhada, os meses mais secos.</summary>
    public string Resumo(FrasesInverno t) => Origem == OrigemDaEpoca.Espalhada
        ? Preencher(t.EpocaEspalhada, ("de", Datas.NomeDoMes(SecaInicio)), ("ate", Datas.NomeDoMes(SecaFim)))
        : Preencher(t.Epoca, ("de", Datas.NomeDoMes(MesInicio)), ("ate", Datas.NomeDoMes(MesFim)));

    /// <summary>De onde saiu a época.</summary>
    public string Explicacao(FrasesInverno t) => Preencher(Origem switch
        {
            OrigemDaEpoca.PoucosAnos => t.EpocaPoucosAnos,
            OrigemDaEpoca.Comum => t.EpocaComum,
            OrigemDaEpoca.Espalhada => t.EpocaEspalhadaExplica,
            _ => t.EpocaDaFazenda,
        }, ("de", Datas.NomeDoMes(MesInicio)), ("ate", Datas.NomeDoMes(MesFim)), ("desde", Desde ?? 0), ("ano", Ate ?? 0));

    // ------------------------------------------------------------------ a conta

    /// <summary>A época pela chuva da fazenda (a série inteira, com um valor por dia).</summary>
    public static EpocaDasChuvas Da(IEnumerable<ChuvaDia> chuva, DateOnly hoje)
    {
        var anos = AnosCompletos(chuva, hoje);
        if (anos.Count < AnosMinimos) return DoSertao;
        var (desde, ate) = (anos.Keys.Min(), anos.Keys.Max() + 1);
        var todos = anos.Values.ToList();
        var medias = Medias(todos);
        var (inicio, meses) = Janela(medias);
        var dentro = Enumerable.Range(0, meses).Sum(i => medias[(inicio + i) % 12]) / medias.Sum();
        var firme = meses is >= MesesMinimos and <= MesesMaximos && dentro >= ParteDaChuva
            && todos.All(fora => Perto(Janela(Medias([.. todos.Where(a => a != fora)])), (inicio, meses)));
        if (!firme)
        {
            var secos = Alisar(medias);
            var primeiro = Enumerable.Range(0, 12).MinBy(i => Enumerable.Range(0, MesesMaisSecos).Sum(j => secos[(i + j) % 12]));
            return new(DoSertao.MesInicio, DoSertao.Meses, OrigemDaEpoca.Espalhada, primeiro + 1, MesesMaisSecos, desde, ate);
        }
        // Começa de setembro a dezembro e acaba de março a maio: é a comum, sem trocar a data por um mês de diferença
        if (inicio + 1 is >= 9 && (inicio + meses - 1) % 12 + 1 is >= 3 and <= 5)
            return DoSertao with { Origem = OrigemDaEpoca.Comum, Desde = desde, Ate = ate };
        return new(inicio + 1, meses, OrigemDaEpoca.DaFazenda, Mes(inicio + 1 + meses), 12 - meses, desde, ate);
    }

    /// <summary>A chuva de cada mês (0 = janeiro) dos anos de setembro a agosto com os 12 meses medidos.</summary>
    private static Dictionary<int, double[]> AnosCompletos(IEnumerable<ChuvaDia> chuva, DateOnly hoje)
    {
        var fim = new DateOnly(hoje.Month >= 10 ? hoje.Year : hoje.Year - 1, 8, 31);
        return chuva.Where(c => c.Data <= fim).GroupBy(c => (c.Data.Year, c.Data.Month)).Where(m => m.Count() >= DiasMinimosNoMes)
            .Select(m => (Ano: m.Key.Month >= 9 ? m.Key.Year : m.Key.Year - 1, m.Key.Month, Mm: m.Sum(c => c.Mm)))
            .GroupBy(m => m.Ano).Where(a => a.Count() == 12 && a.Sum(m => m.Mm) > 0)
            .ToDictionary(a => a.Key, a => a.OrderBy(m => m.Month).Select(m => m.Mm).ToArray());
    }

    private static double[] Medias(List<double[]> anos) => [.. Enumerable.Range(0, 12).Select(m => anos.Average(a => a[m]))];

    /// <summary>Cada mês com metade do peso, e os dois vizinhos com um quarto cada: poucos anos deixam a média de um mês só muito solta.</summary>
    private static double[] Alisar(double[] m) => [.. Enumerable.Range(0, 12).Select(i => (m[(i + 11) % 12] + 2 * m[i] + m[(i + 1) % 12]) / 4)];

    /// <summary>A sequência de meses (o primeiro, a partir de 0, e quantos) que mais acumula chuva acima da média, com as beiradas.</summary>
    private static (int Inicio, int Meses) Janela(double[] medias)
    {
        const double folga = 1e-9;
        var m = Alisar(medias);
        var media = m.Average();
        var (melhor, inicio, meses) = (double.MinValue, 0, 1);
        for (var i = 0; i < 12; i++)
        {
            var soma = 0.0;
            for (var n = 1; n < 12; n++)
            {
                soma += m[(i + n - 1) % 12] - media;
                if (soma > melhor + folga) (melhor, inicio, meses) = (soma, i, n);
            }
        }
        var (antes, depois) = (m[(inicio + 11) % 12] >= ParteDaMedia * media, m[(inicio + meses) % 12] >= ParteDaMedia * media);
        if (antes && meses < 11) (inicio, meses) = ((inicio + 11) % 12, meses + 1);
        if (depois && meses < 11) meses++;
        return (inicio, meses);
    }

    /// <summary>As duas começam e acabam no mesmo mês, com um a mais ou a menos.</summary>
    private static bool Perto((int Inicio, int Meses) a, (int Inicio, int Meses) b)
    {
        static bool Vizinhos(int x, int y) => (x - y + 24) % 12 is 0 or 1 or 11;
        return Vizinhos(a.Inicio, b.Inicio) && Vizinhos(a.Inicio + a.Meses, b.Inicio + b.Meses);
    }

    private static int Mes(int mes) => (mes - 1) % 12 + 1;
}
