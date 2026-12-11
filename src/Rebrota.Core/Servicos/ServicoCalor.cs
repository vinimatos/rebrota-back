using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Um dia de calor forte na previsão: o índice de temperatura e umidade (ITU) e a temperatura máxima.</summary>
public sealed record DiaDeCalor(DateOnly Data, double Itu, double TemperaturaMax);

/// <summary>
/// Calor no gado, sem banco e sem tela (entrega 4; é regra, não modelo). Usa o índice de temperatura e umidade
/// (ITU) com a temperatura máxima e a umidade mínima previstas do dia, o pico de calor:
/// ITU = (1,8·T + 32) − (0,55 − 0,0055·UR)·(1,8·T − 26).
/// Faixas usadas para gado de corte: abaixo de 79 sem aviso; de <see cref="ItuPerigo"/> a 83, perigo; de
/// <see cref="ItuEmergencia"/> para cima, emergência. Cabras e ovelhas aguentam mais calor, e o zebu mais que o
/// europeu; os números ficam aqui para o profissional da área ajustar.
/// Com lote de leite na fazenda, valem as faixas da vaca de leite, que sente o calor antes (Armstrong, 1994): de
/// <see cref="ItuPerigoLeite"/> o leite começa a cair; de <see cref="ItuEmergenciaLeite"/> para cima, emergência.
/// </summary>
public sealed class ServicoCalor(Frases frases)
{
    public const double ItuPerigo = 79, ItuEmergencia = 84;
    public const double ItuPerigoLeite = 72, ItuEmergenciaLeite = 79;
    /// <summary>Dias à frente olhados na previsão.</summary>
    public const int DiasOlhados = 7;

    private FrasesCalor Textos => frases.Calor;

    public static double Itu(double temperatura, double umidade) =>
        1.8 * temperatura + 32 - (0.55 - 0.0055 * umidade) * (1.8 * temperatura - 26);

    /// <summary>
    /// Os dias de calor forte (ITU de <see cref="ItuPerigo"/> para cima; com leite, de <see cref="ItuPerigoLeite"/>) nos
    /// próximos 7 dias da previsão de até 2 dias atrás.
    /// </summary>
    public static IReadOnlyList<DiaDeCalor> DiasQuentes(Previsao? previsao, DateOnly hoje, bool comLeite = false)
    {
        var perigo = comLeite ? ItuPerigoLeite : ItuPerigo;
        if (previsao is null || hoje.DayNumber - previsao.EmitidaEm.DayNumber > 2) return [];
        return [.. previsao.Dias
            .Where(d => d.Data >= hoje && d.Data.DayNumber - hoje.DayNumber < DiasOlhados && d.TemperaturaMax is not null && d.UmidadeMin is not null)
            .Select(d => new DiaDeCalor(d.Data, Itu(d.TemperaturaMax!.Value, d.UmidadeMin!.Value), d.TemperaturaMax.Value))
            .Where(d => d.Itu >= perigo)
            .OrderBy(d => d.Data)];
    }

    /// <summary>Ponto de atenção do calor (só para fazenda com rebanho): os dias quentes e o mais quente.</summary>
    /// <param name="comLeite">A fazenda tem lote de leite: faixas e o porquê da vaca de leite.</param>
    public IReadOnlyList<PontoDeAtencao> Pontos(IReadOnlyList<DiaDeCalor> quentes, DateOnly emitidaEm, DateOnly hoje, bool comLeite = false)
    {
        if (quentes.Count == 0) return [];
        var pior = quentes.OrderByDescending(d => d.Itu).ThenBy(d => d.Data).First();
        var emergencia = pior.Itu >= (comLeite ? ItuEmergenciaLeite : ItuEmergencia);
        var vimos = Preencher(quentes.Count == 1 ? Textos.UmDia : Textos.Dias, ("dias", quentes.Count), ("total", DiasOlhados),
            ("data", Datas.PorExtenso(pior.Data, hoje)), ("temperatura", Math.Round(pior.TemperaturaMax).ToString("0", System.Globalization.CultureInfo.InvariantCulture)));
        return [new(RecursoAtencao.Calor, emergencia ? 3 : 2, Guid.Empty, Textos.Onde, emergencia ? Textos.RotuloEmergencia : Textos.Rotulo,
            vimos, comLeite ? Textos.PorQueLeite : Textos.PorQue, Textos.Conferir, emitidaEm, OrigemDado.Previsao)];
    }
}
