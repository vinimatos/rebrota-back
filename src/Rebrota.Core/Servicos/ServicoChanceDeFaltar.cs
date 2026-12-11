using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>A chance de uma fonte acabar antes de a chuva pegar: em quantos dos invernos conhecidos isso teria acontecido.</summary>
/// <param name="Acaba">O dia em que a fonte acaba, no meio da faixa da Autonomia.</param>
/// <param name="Faltou">Invernos em que a chuva só pegou depois desse dia (ou não pegou).</param>
/// <param name="Anos">Invernos que contam (completos e, no meio da época, só os em que a chuva ainda não tinha pegado até hoje).</param>
public sealed record ChanceDeFaltar(string Fonte, DateOnly Acaba, int Faltou, int Anos, int PrimeiroAno);

/// <summary>
/// Chance de faltar comida e água antes da chuva (entrega 8), sem banco e sem tela. Os cenários de chuva são os invernos
/// que o app conhece (desde 2018), com o dia em que a chuva pegou em cada um (<see cref="ServicoInverno"/>):
/// <list type="bullet">
/// <item>O dia em que a fonte acaba (meio da faixa da Autonomia, que conta sem chuva) é posto no calendário do inverno
/// (dias desde 1º de outubro). Faltou num ano quando a chuva daquele ano pegou depois desse dia, ou não pegou.</item>
/// <item>No meio da época, com a chuva ainda sem pegar, só contam os anos em que ela também não tinha pegado até a data
/// de hoje: é a chance sabendo que ainda não choveu.</item>
/// <item>Precisa de pelo menos <see cref="MinimoAnos"/> invernos. Com a chuva deste ano já pegando, não há o que contar.</item>
/// </list>
/// Com poucos anos, a frase diz o número de anos ("em 5 dos 8 invernos"), não uma porcentagem.
/// </summary>
public sealed class ServicoChanceDeFaltar(Frases frases)
{
    public const int MinimoAnos = 3;

    private FrasesChanceDeFaltar Textos => frases.ChanceDeFaltar;

    /// <summary>Dias desde 1º de outubro do inverno em que a data cai (o inverno de maio a setembro é o que vem).</summary>
    private static int DiaDoInverno(DateOnly data, int anoDoInverno) => data.DayNumber - new DateOnly(anoDoInverno, ServicoInverno.MesInicio, 1).DayNumber;

    public static IReadOnlyList<ChanceDeFaltar> Calcular(AutonomiaDaFazenda autonomia, IReadOnlyList<ChuvaDia> chuva, DateOnly hoje)
    {
        var naEpoca = ServicoInverno.NaEpoca(hoje);
        // Na seca (maio a setembro), o inverno que importa é o que começa em outubro
        var anoAtual = naEpoca ? ServicoInverno.AnoDoInverno(hoje) : hoje.Year;
        if (naEpoca && ServicoInverno.Analisar(chuva, anoAtual) is { Estado: EstadoInverno.Pegou or EstadoInverno.Esperando }) return [];

        var hojeNoInverno = Math.Max(0, DiaDoInverno(hoje, anoAtual));
        var passados = ServicoInverno.AnoAAno(chuva, hoje)
            .Where(i => i.Ano < anoAtual && i.Estado is EstadoInverno.Pegou or EstadoInverno.NaoPegou)
            .Select(i => (i.Ano, Pegou: i.Estado == EstadoInverno.Pegou ? DiaDoInverno(i.Data!.Value, i.Ano) : int.MaxValue))
            // Sabendo que a chuva ainda não pegou até hoje: só os anos em que ela também não tinha pegado
            .Where(i => i.Pegou >= hojeNoInverno)
            .ToList();
        if (passados.Count < MinimoAnos) return [];

        var lista = new List<ChanceDeFaltar>();
        foreach (var fonte in new[] { autonomia.Comida, autonomia.Agua })
        {
            if (fonte is not { De: { } de } || fonte.NaoAcaba) continue;
            var ate = fonte.Ate ?? de;
            var acaba = DateOnly.FromDayNumber((de.DayNumber + ate.DayNumber) / 2);
            if (acaba < hoje) continue;
            var dia = DiaDoInverno(acaba, anoAtual);
            lista.Add(new(fonte.Nome, acaba, passados.Count(p => p.Pegou > dia), passados.Count, passados.Min(p => p.Ano)));
        }
        return lista;
    }

    public string Frase(ChanceDeFaltar c, DateOnly hoje) =>
        Preencher(c.Faltou == 0 ? Textos.Nenhum : c.Faltou == c.Anos ? Textos.Todos : Textos.Alguns,
            ("fonte", c.Fonte), ("data", Datas.PorExtenso(c.Acaba, hoje)), ("faltou", c.Faltou), ("anos", c.Anos), ("desde", c.PrimeiroAno));

    public string Titulo => Textos.Titulo;
    public string Explicacao => Textos.Explicacao;
}
