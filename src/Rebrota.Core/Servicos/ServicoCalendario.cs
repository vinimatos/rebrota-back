using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>As etapas do ano, cada uma com a tela que a acompanha.</summary>
public enum EtapaCalendario { Palma, Plantio, Silagem, Vedar, Conta, Seca, Vacinas, Ureia }

/// <summary>Uma etapa do calendário: quando, o que fazer, como a fazenda está nela (se o app sabe) e se é agora.</summary>
/// <param name="Itens">Uma lista depois do texto (as vacinas, uma por linha); nula nas outras etapas.</param>
public sealed record EtapaNaTela(EtapaCalendario Etapa, string Titulo, string Quando, string Texto, string? Situacao, bool Agora,
    IReadOnlyList<string>? Itens = null);

/// <summary>O que o app sabe da fazenda para as etapas: palmais no campo, pastos vedados, lotes e lotes sem nota do corpo recente.</summary>
/// <param name="LotesSemVacina">Os lotes de gado (bovinos) sem vacina lançada nos últimos 12 meses; nulo: sem lote de gado.</param>
public sealed record SituacaoDaFazenda(int Palmais, int PastosVedados, int Lotes, int LotesSemNota, IReadOnlyList<string>? LotesSemVacina = null);

/// <summary>O calendário pronto: a frase de onde vêm as datas e as etapas, na ordem do ano (das chuvas para a seca).</summary>
public sealed record CalendarioSeca(string Origem, IReadOnlyList<EtapaNaTela> Etapas);

/// <summary>
/// Calendário da seca, sem banco e sem tela. As datas saem da chuva da própria fazenda quando há anos suficientes:
/// o mês em que a chuva mais vezes pegou (<see cref="ServicoInverno.MesMaisComum"/>) e o mês que mais chove em média
/// (<see cref="MesQueMaisChove"/>, com pelo menos <see cref="AnosMinimosNoPico"/> anos de cada mês). Sem isso, as
/// comuns do sertão. Vedar, a conta da seca e a seca seguem a época das chuvas da fazenda (<see cref="EpocaDasChuvas"/>); com a
/// chuva espalhada pelo ano, os meses mais secos. Nunca ordem: o que fazer em cada época.
/// </summary>
public sealed class ServicoCalendario(Frases frases)
{
    public const int AnosMinimosNoPico = 2;
    /// <summary>Mês com dado de chuva em pelo menos tantos dias para entrar na média do mês.</summary>
    public const int DiasMinimosNoMes = 25;

    private FrasesCalendario Textos => frases.Calendario;

    /// <summary>O mês com mais chuva em média nos meses com dado (de 1 a 12); nulo com menos de <see cref="AnosMinimosNoPico"/> anos de cada mês.</summary>
    public static int? MesQueMaisChove(IReadOnlyList<ChuvaDia> chuva)
    {
        var meses = chuva.GroupBy(c => (c.Data.Year, c.Data.Month)).Where(g => g.Count() >= DiasMinimosNoMes)
            .Select(g => (g.Key.Month, Mm: g.Sum(c => c.Mm))).GroupBy(m => m.Month).ToList();
        if (meses.Count < 12 || meses.Any(m => m.Count() < AnosMinimosNoPico)) return null;
        return meses.OrderByDescending(m => m.Average(x => x.Mm)).ThenBy(m => m.Key).First().Key;
    }

    /// <summary>Um lote de gado sem vacina lançada há mais que isso entra na situação das vacinas (a revacinação é anual).</summary>
    public const int DiasDaVacina = 365;

    /// <summary>Os lotes de gado (bovinos) sem nenhuma vacina lançada nos últimos <see cref="DiasDaVacina"/> dias, pelo nome.</summary>
    public static IReadOnlyList<string> LotesSemVacina(IEnumerable<(Guid Id, string Nome, CategoriaLote Categoria)> lotes,
        IEnumerable<EventoSaude> eventos, DateOnly hoje)
    {
        var vacinados = eventos.Where(e => e.Tipo == TipoSaude.Vacina && e.Data <= hoje && hoje.DayNumber - e.Data.DayNumber <= DiasDaVacina)
            .Select(e => e.LoteId).ToHashSet();
        return [.. lotes.Where(l => l.Categoria.Especie() == Especie.Bovino && !vacinados.Contains(l.Id)).Select(l => l.Nome)];
    }

    public CalendarioSeca Montar(IReadOnlyList<ChuvaDia> chuva, SituacaoDaFazenda fazenda, DateOnly hoje)
    {
        var epoca = EpocaDasChuvas.Da(chuva, hoje);
        var espalhada = epoca.Origem == OrigemDaEpoca.Espalhada;
        var comeco = ServicoInverno.MesMaisComum(ServicoInverno.AnoAAno(chuva, epoca, hoje), epoca, hoje);
        var pico = MesQueMaisChove(chuva);
        var origem = comeco is { } c
            ? pico is { } p ? Preencher(Textos.PelaChuva, ("mes", Datas.NomeDoMes(c)), ("pico", Datas.NomeDoMes(p)))
                : Preencher(Textos.PelaChuvaSoComeco, ("mes", Datas.NomeDoMes(c)))
            : Textos.SemChuva;
        // A época que não é a comum do sertão aparece junto: as datas de baixo mudam por causa dela
        if (epoca.Origem is OrigemDaEpoca.DaFazenda or OrigemDaEpoca.Espalhada)
            origem = comeco is null ? epoca.Resumo(frases.Inverno) : $"{origem} {epoca.Resumo(frases.Inverno)}";
        // Poucos anos em que a chuva pegou, mas com época clara: as datas gerais do sertão estariam erradas aqui
        if (epoca.Origem == OrigemDaEpoca.DaFazenda) comeco ??= epoca.MesInicio;

        var mesPalma = comeco is { } m ? (m + 10) % 12 + 1 : (int?)null;
        string Periodo(string modelo, int de, int ate) =>
            Preencher(modelo, ("de", Datas.Maiuscula(Datas.NomeDoMes(de))), ("ate", Datas.NomeDoMes(ate)));
        bool Em(params int[] meses) => meses.Contains(hoje.Month);
        int[] DeAte(int de, int ate) => [.. Enumerable.Range(0, (ate - de + 12) % 12 + 1).Select(i => (de - 1 + i) % 12 + 1)];

        var mesDaConta = espalhada ? epoca.VedarInicio : epoca.SecaInicio;
        EtapaNaTela[] etapas =
        [
            new(EtapaCalendario.Palma, Textos.PalmaTitulo,
                mesPalma is { } mp ? Preencher(Textos.PalmaQuando, ("mes", Datas.Maiuscula(Datas.NomeDoMes(mp)))) : Textos.PalmaQuandoGeral,
                Textos.PalmaTexto, fazenda.Palmais > 0 ? Preencher(Textos.PalmaSituacao, ("n", Numeros.Inteiro(fazenda.Palmais))) : Textos.PalmaNenhum,
                mesPalma is { } mpa ? Em(mpa) : Em(9, 10)),
            new(EtapaCalendario.Plantio, Textos.PlantioTitulo,
                comeco is { } mc ? Preencher(Textos.PlantioQuando, ("mes", Datas.Maiuscula(Datas.NomeDoMes(mc)))) : Textos.PlantioQuandoGeral,
                Textos.PlantioTexto, null, comeco is { } mca ? Em(mca) : Em(10, 11, 12)),
            // Ureia só na seca: a hora de rever é a chegada das chuvas, a mesma do plantio
            new(EtapaCalendario.Ureia, Textos.UreiaTitulo,
                comeco is { } mu ? Preencher(Textos.UreiaQuando, ("mes", Datas.NomeDoMes(mu))) : Textos.UreiaQuandoGeral,
                Textos.UreiaTexto, null, comeco is { } mua ? Em(mua) : Em(10, 11, 12)),
            new(EtapaCalendario.Silagem, Textos.SilagemTitulo,
                pico is { } pp ? Preencher(Textos.SilagemQuando, ("mes", Datas.Maiuscula(Datas.NomeDoMes(pp)))) : Textos.SilagemQuandoGeral,
                Textos.SilagemTexto, null, pico is { } ppa ? Em(ppa) : Em(1, 2, 3)),
            new(EtapaCalendario.Vedar, Textos.VedarTitulo,
                Periodo(espalhada ? Textos.VedarQuandoEspalhada : Textos.VedarQuando, epoca.VedarInicio, epoca.VedarFim), Textos.VedarTexto,
                fazenda.PastosVedados > 0 ? Preencher(Textos.VedarSituacao, ("n", Numeros.Inteiro(fazenda.PastosVedados))) : Textos.VedarNenhum,
                Em(DeAte(epoca.VedarInicio, epoca.VedarFim))),
            // Com a chuva espalhada, a conta vem meses antes dos mais secos: dá tempo de comprar
            new(EtapaCalendario.Conta, Textos.ContaTitulo,
                Preencher(espalhada ? Textos.ContaQuandoEspalhada : Textos.ContaQuando, ("mes", Datas.Maiuscula(Datas.NomeDoMes(mesDaConta)))),
                Textos.ContaTexto, null, Em(mesDaConta)),
            new(EtapaCalendario.Seca, Textos.SecaTitulo,
                Periodo(espalhada ? Textos.SecaQuandoEspalhada : Textos.SecaQuando, epoca.SecaInicio, epoca.SecaFim), Textos.SecaTexto,
                fazenda.Lotes == 0 ? null : fazenda.LotesSemNota > 0 ? Preencher(Textos.SecaSituacao, ("n", Numeros.Inteiro(fazenda.LotesSemNota))) : Textos.SecaEmDia,
                Em(DeAte(epoca.SecaInicio, epoca.SecaFim))),
            // Vacinas: o ano todo; "é agora" quando algum lote de gado está sem vacina lançada há mais de um ano
            new(EtapaCalendario.Vacinas, Textos.VacinasTitulo, Textos.VacinasQuando, Textos.VacinasTexto,
                fazenda.LotesSemVacina is not { } semVacina ? null
                    : semVacina.Count > 0 ? Preencher(Textos.VacinasSituacao, ("nomes", string.Join(", ", semVacina))) : Textos.VacinasEmDia,
                fazenda.LotesSemVacina is { Count: > 0 }, Textos.VacinasItens),
        ];
        return new(origem, etapas);
    }
}
