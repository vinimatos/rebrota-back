using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Um lote ativo que come algo com ureia (o que o produtor informou: <see cref="Suplemento.ComUreia"/>).</summary>
/// <param name="Produtos">Como a tela chama o que ele come com ureia ("sal mineral", "Ureia pecuária").</param>
/// <param name="NomeDizUreia">O nome de algum já diz ureia ("Sal ureado"): a frase não repete "com ureia".</param>
public sealed record LoteComUreia(Guid Id, string Nome, IReadOnlyList<string> Produtos, bool NomeDizUreia);

/// <summary>O que dispara o aviso, do mais forte para o mais fraco.</summary>
public enum GatilhoUreia
{
    /// <summary>Um dia de chuva forte (<see cref="LinhaDoTempo.ChuvaForteMm"/> mm ou mais) nos últimos dias.</summary>
    ChuvaForte,
    /// <summary>A chuva pegou nesta época (<see cref="EstadoInverno.Pegou"/>).</summary>
    Pegou,
    /// <summary>Choveu forte e espera o mês seguinte para dizer que pegou (<see cref="EstadoInverno.Esperando"/>).</summary>
    Comecou,
    /// <summary>A previsão dá boa chance de chuva forte nos próximos dias.</summary>
    Previsao,
}

/// <summary>A chuva que dispara o aviso: o gatilho, o dia e os milímetros (só na chuva forte que já caiu).</summary>
public sealed record ChuvaParaUreia(GatilhoUreia Gatilho, DateOnly Data, double? Mm, DateOnly? EmitidaEm = null);

/// <summary>
/// Ureia na chegada das chuvas, sem banco e sem tela (é regra, não modelo). A ureia é para o pasto seco: quando as chuvas
/// chegam, o capim novo e a chuva no cocho tornam o uso arriscado, e a Embrapa orienta suspender (Comunicado Técnico 7,
/// CNPGC, 1981: suspender não faz mal ao animal). O aviso direto é só para o lote com ureia informada; quem não informou
/// vê só a nota discreta do Começo das chuvas (<see cref="ServicoInverno"/>).
/// <list type="bullet">
/// <item>Dispara com chuva forte de verdade nos últimos <see cref="DiasDaChuva"/> dias, com a chuva que pegou (ou que
/// começou e espera confirmar) na época das chuvas, ou com a previsão de chuva forte (<see cref="LinhaDoTempo.ChuvaForteMm"/>
/// mm ou mais num dia) com boa chance (<see cref="ChanceBoa"/>% ou mais) nos próximos <see cref="DiasDaPrevisao"/> dias.
/// O satélite do verde não dispara: a chuva chega antes do verde.</item>
/// <item>Um ponto de atenção por lote (leva ao lote) e uma notificação no sino por lote e por época.</item>
/// </list>
/// Os números e as frases são ponto de partida para o profissional da área que acompanha a fazenda aprovar ou ajustar.
/// </summary>
public sealed class ServicoUreiaNaChuva(Frases frases)
{
    public const int DiasDaChuva = 10;
    public const int DiasDaPrevisao = 7;
    public const int ChanceBoa = 60;
    /// <summary>A previsão vale até tantos dias depois de emitida (como no veranico).</summary>
    public const int DiasDaPrevisaoValer = 2;

    private FrasesUreiaNaChuva Textos => frases.UreiaNaChuva;

    /// <summary>
    /// Os lotes que comem algo com ureia agora: suplemento em uso com "Tem ureia" sim ou com o nome dizendo ("Sal ureado").
    /// "Não sei" e sem resposta ficam de fora.
    /// </summary>
    public static IReadOnlyList<LoteComUreia> ComUreia(IEnumerable<(Guid Id, string Nome)> lotes,
        IReadOnlyDictionary<Guid, IReadOnlyList<Suplemento>> suplementos) =>
        [.. lotes.Select(l => (l, Com: (suplementos.GetValueOrDefault(l.Id) ?? []).Where(s => s.EmUso && s.ComUreia).ToList()))
            .Where(x => x.Com.Count > 0)
            .Select(x => new LoteComUreia(x.l.Id, x.l.Nome, [.. x.Com.Select(s => s.NomeNaTela).Distinct()],
                x.Com.Any(s => Insumos.EUreia(s.Nome))))];

    /// <summary>
    /// O que dispara o aviso hoje, do mais forte para o mais fraco; nulo sem chuva que dispare.
    /// </summary>
    /// <param name="inverno">O começo das chuvas da época de hoje (<see cref="ServicoInverno.Analisar"/>); fora da época não conta.</param>
    /// <param name="chuva">A chuva dos últimos dias (pluviômetro ou satélite).</param>
    public static ChuvaParaUreia? Gatilho(InvernoDoAno? inverno, IEnumerable<ChuvaDia> chuva, Previsao? previsao, EpocaDasChuvas epoca,
        DateOnly hoje)
    {
        if (chuva.Where(c => c.Mm >= LinhaDoTempo.ChuvaForteMm && c.Data <= hoje && hoje.DayNumber - c.Data.DayNumber < DiasDaChuva)
                .MaxBy(c => c.Data) is { } forte)
            return new(GatilhoUreia.ChuvaForte, forte.Data, forte.Mm);
        if (epoca.Contem(hoje) && inverno is { Data: { } comeco } && inverno.Ano == epoca.AnoDe(hoje)
            && inverno.Estado is EstadoInverno.Pegou or EstadoInverno.Esperando)
            return new(inverno.Estado == EstadoInverno.Pegou ? GatilhoUreia.Pegou : GatilhoUreia.Comecou, comeco, null);
        if (previsao is not null && hoje.DayNumber - previsao.EmitidaEm.DayNumber <= DiasDaPrevisaoValer
            && previsao.Dias.Where(d => d.Data >= hoje && d.Data.DayNumber - hoje.DayNumber < DiasDaPrevisao
                    && d.Mm >= LinhaDoTempo.ChuvaForteMm && d.Chance >= ChanceBoa)
                .MinBy(d => d.Data) is { } prevista)
            return new(GatilhoUreia.Previsao, prevista.Data, null, previsao.EmitidaEm);
        return null;
    }

    /// <summary>Um ponto de atenção por lote com ureia (leva ao lote): mais alto quando a chuva já veio.</summary>
    public IReadOnlyList<PontoDeAtencao> Pontos(IReadOnlyList<LoteComUreia> lotes, ChuvaParaUreia? chuva, DateOnly hoje)
    {
        if (chuva is null) return [];
        var previsao = chuva.Gatilho == GatilhoUreia.Previsao;
        return [.. lotes.Select(l => new PontoDeAtencao(RecursoAtencao.Rebanho, previsao ? 3 : 4, l.Id, l.Nome, Textos.Rotulo,
            $"{Evento(chuva, hoje)} {DoLote(l)}", Textos.PorQue, previsao ? Textos.ConferirPrevisao : Textos.Conferir,
            chuva.EmitidaEm ?? chuva.Data, previsao ? OrigemDado.Previsao : OrigemDado.Estimativa,
            previsao ? null : frases.Inverno.MaisCertezaPluviometro))];
    }

    /// <summary>
    /// Uma notificação por lote e por época (<see cref="Chave"/>): avisar de novo a cada chuva viraria barulho; o ponto de
    /// atenção continua no Início enquanto a chuva dispara.
    /// </summary>
    public IReadOnlyList<NovaNotificacao> Notificacoes(IReadOnlyList<LoteComUreia> lotes, ChuvaParaUreia? chuva, EpocaDasChuvas epoca, DateOnly hoje)
    {
        if (chuva is null) return [];
        var conferir = chuva.Gatilho == GatilhoUreia.Previsao ? Textos.ConferirPrevisao : Textos.Conferir;
        return [.. lotes.Select(l => new NovaNotificacao(TipoNotificacao.Ureia, Chave(l.Id, epoca, hoje), hoje,
            Preencher(Textos.NotificacaoTitulo, ("lote", l.Nome)), $"{Evento(chuva, hoje)} {DoLote(l)} {conferir}", $"/lote/{l.Id}"))];
    }

    /// <summary>
    /// "ureia:2026:{lote}" na época das chuvas (pelo ano em que começa); fora dela, chuva forte
    /// isolada, "ureia:2027-seca:{lote}".
    /// </summary>
    public static string Chave(Guid loteId, EpocaDasChuvas epoca, DateOnly hoje) =>
        epoca.Contem(hoje) ? $"ureia:{epoca.AnoDe(hoje)}:{loteId}" : $"ureia:{epoca.AnoQueVem(hoje)}-seca:{loteId}";

    private string Evento(ChuvaParaUreia chuva, DateOnly hoje)
    {
        var data = ("data", (object)Datas.PorExtenso(chuva.Data, hoje));
        return chuva.Gatilho switch
        {
            GatilhoUreia.ChuvaForte => Preencher(Textos.ChuvaForte, data, ("mm", Numeros.UmaCasa((decimal)Math.Round(chuva.Mm!.Value, 0)))),
            GatilhoUreia.Pegou => Preencher(Textos.Pegou, data),
            GatilhoUreia.Comecou => Preencher(Textos.Comecou, data),
            _ => Preencher(Textos.Previsao, data),
        };
    }

    private string DoLote(LoteComUreia lote) =>
        Preencher(lote.NomeDizUreia ? Textos.LoteNomeDiz : Textos.Lote, ("lote", lote.Nome), ("produto", ServicoAvisosDoMercado.Lista(lote.Produtos)));
}
