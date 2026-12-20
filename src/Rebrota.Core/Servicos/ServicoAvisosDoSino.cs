using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Um aviso de situação que existe hoje (pasto seco, represa baixa): o item e a notificação, se for nova.</summary>
public sealed record AvisoDeSituacao(string Item, NovaNotificacao Aviso);

/// <summary>
/// O que a fazenda tem hoje: as situações que pedem aviso (<see cref="Ativas"/>) e os itens que passaram (o pasto voltou
/// ao normal, a represa ficou boa, ou a área saiu da fazenda), para o próximo aviso do mesmo item ser novo.
/// </summary>
public sealed record SituacoesDoSino(IReadOnlyList<AvisoDeSituacao> Ativas, IReadOnlySet<string> Conhecidos, IReadOnlySet<string> Passaram);

/// <summary>
/// Avisos do sino do que pede ação e só aparecia ao abrir a tela, sem banco: a dose atrasada (da ficha do lote), o lote de
/// gado sem vacina há mais de um ano (o "Falta lançar vacina" do calendário da seca) e, de "O que merece sua atenção?", só o
/// que o sino ainda não avisava: pasto muito mais seco que o normal e represa baixa. Estoque, chuva forte e pasto que não
/// respondeu já têm aviso próprio e não se repetem aqui.
/// <para>
/// Uma vez por item. A dose e a vacina têm a chave no próprio item (a dose; o lote com a última vacina), e o aviso volta
/// só com outra dose atrasada ou outra vacina vencida. O pasto e a represa mudam com a foto: a situação avisada fica em
/// aberto (no banco) até passar de verdade (o pasto volta ao normal, a represa fica boa; sem foto, continua em aberto), e a
/// próxima vez que voltar é um aviso novo. Avisar todo dia a mesma coisa faz a pessoa parar de olhar o sino.
/// </para>
/// </summary>
public sealed class ServicoAvisosDoSino(Frases frases)
{
    public ServicoAvisosDoSino() : this(Frases.Padrao) { }

    private FrasesAvisosDoSino Textos => frases.AvisosDoSino;

    /// <summary>Uma por dose marcada que passou do dia e ainda não foi dada (só dos lotes ativos).</summary>
    public IReadOnlyList<NovaNotificacao> Doses(IReadOnlyList<EventoSaude> eventos, DateOnly hoje) =>
        [.. ServicoSaude.Doses(eventos, hoje).Where(d => d.Situacao == SituacaoDose.Atrasada).Select(d => new NovaNotificacao(
            TipoNotificacao.DoseAtrasada, $"dose-atrasada:{d.Evento.Id}", hoje, Preencher(Textos.DoseTitulo, ("lote", d.Evento.LoteNome)),
            $"{Preencher(frases.Saude.DoseAtrasada, ("dose", d.Evento.NaTela()), ("data", Datas.PorExtenso(d.Quando, hoje)))} {frases.Saude.ConferirDose}",
            $"/lote/{d.Evento.LoteId}#saude"))];

    /// <summary>
    /// Uma por lote de gado (bovinos) sem vacina lançada nos últimos <see cref="ServicoCalendario.DiasDaVacina"/> dias, a mesma
    /// regra do calendário da seca. A chave leva a última vacina: lançar uma nova e deixar passar mais um ano avisa de novo.
    /// </summary>
    public IReadOnlyList<NovaNotificacao> SemVacina(IEnumerable<(Guid Id, string Nome, CategoriaLote Categoria)> lotes,
        IReadOnlyList<EventoSaude> eventos, DateOnly hoje)
    {
        var avisos = new List<NovaNotificacao>();
        foreach (var lote in lotes.Where(l => l.Categoria.Especie() == Especie.Bovino))
        {
            var ultima = eventos.Where(e => e.LoteId == lote.Id && e.Tipo == TipoSaude.Vacina && e.Data <= hoje)
                .Select(e => (DateOnly?)e.Data).Max();
            if (ultima is { } dia && hoje.DayNumber - dia.DayNumber <= ServicoCalendario.DiasDaVacina) continue;
            var situacao = ultima is { } d
                ? Preencher(Textos.SemVacinaDesde, ("lote", lote.Nome), ("data", Datas.PorExtenso(d, hoje)))
                : Preencher(Textos.SemVacinaNunca, ("lote", lote.Nome));
            avisos.Add(new(TipoNotificacao.SemVacina, $"sem-vacina:{lote.Id}:{ultima?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "nunca"}",
                hoje, Preencher(Textos.SemVacinaTitulo, ("lote", lote.Nome)), $"{situacao} {Textos.SemVacinaConferir}", $"/lote/{lote.Id}#saude"));
        }
        return avisos;
    }

    /// <summary>
    /// Pasto e piquete muito mais secos que o normal do mês (a caatinga seca na época dela e fica de fora) e represa com pouca
    /// água pela estimativa (atenção ou acabando). O texto é o de "O que merece sua atenção?".
    /// </summary>
    public SituacoesDoSino Situacoes(Guid fazendaId, IReadOnlyList<SituacaoArea> areas, IReadOnlyList<SituacaoRepresa> represas, DateOnly hoje)
    {
        var ativas = new List<AvisoDeSituacao>();
        var conhecidos = new HashSet<string>(StringComparer.Ordinal);
        var passaram = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in areas.Where(a => a.Tipo is TipoArea.Pasto or TipoArea.Piquete))
        {
            var item = $"pasto-seco:{a.AreaId}";
            conhecidos.Add(item);
            if (a.Situacao == Situacao.MuitoAbaixo)
                ativas.Add(new(item, new(TipoNotificacao.PastoSeco, Chave(item, hoje), hoje, Preencher(Textos.PastoSecoTitulo, ("area", a.Nome)),
                    $"{a.FrasePrincipal} {a.Acao ?? frases.Atencao.ConferirPasto}", $"/area/{a.AreaId}")));
            else if (a.Situacao is Situacao.Normal or Situacao.Acima or Situacao.MuitoAcima)
                passaram.Add(item);
        }
        foreach (var r in represas)
        {
            var item = $"represa-baixa:{r.AreaId}";
            conhecidos.Add(item);
            if (r.Nivel is NivelAgua.Atencao or NivelAgua.Acabando)
                ativas.Add(new(item, new(TipoNotificacao.RepresaBaixa, Chave(item, hoje), hoje, Preencher(Textos.RepresaBaixaTitulo, ("represa", r.Nome)),
                    $"{r.FrasePrincipal} {(r.Nivel == NivelAgua.Acabando ? frases.Atencao.ConferirAguaAcabando : frases.Atencao.ConferirAguaAtencao)}",
                    $"/fazenda/{fazendaId}/agua?aberta={r.AreaId}#represa-{r.AreaId}")));
            else if (r.Nivel == NivelAgua.Boa)
                passaram.Add(item);
        }
        return new(ativas, conhecidos, passaram);
    }

    /// <summary>
    /// O que fazer com as situações em aberto: as ativas que ainda não estavam abertas viram aviso (e abrem); as abertas que
    /// passaram, ou cujo item não existe mais na fazenda, fecham. A aberta que segue ativa (ou sem foto) não avisa de novo.
    /// </summary>
    public static (IReadOnlyList<AvisoDeSituacao> Abrir, IReadOnlyList<string> Fechar) Episodios(IReadOnlyCollection<string> abertos,
        SituacoesDoSino hoje)
    {
        var jaAbertos = abertos.ToHashSet(StringComparer.Ordinal);
        return ([.. hoje.Ativas.Where(a => !jaAbertos.Contains(a.Item))],
            [.. abertos.Where(i => hoje.Passaram.Contains(i) || !hoje.Conhecidos.Contains(i))]);
    }

    /// <summary>A chave da notificação leva o dia em que a situação começou: a próxima vez que ela voltar é outra.</summary>
    public static string Chave(string item, DateOnly desde) =>
        $"{item}:{desde.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}";
}
