using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Autorização do produtor para o agente de crédito ver os dados da fazenda (fase 3 da consulta por CAR), sem banco e
/// sem tela. Vale do dia do aceite até <see cref="DiasDeValidade"/> dias depois (inclusive, no fuso da Bahia); aceitar
/// outra para o mesmo agente e fazenda (renovação) encerra a anterior. A mesma regra está no banco
/// (<c>autorizacao_dados_valendo</c>), que confere a leitura e o prazo.
/// </summary>
public sealed class ServicoAutorizacaoDados(Frases frases)
{
    public const int DiasDeValidade = 90;
    /// <summary>Com esses dias ou menos para vencer, o agente vê o aviso para pedir de novo.</summary>
    public const int DiasDeAviso = 15;

    /// <summary>O que vem marcado no aceite: tudo, menos os gastos (o produtor marca se quiser).</summary>
    public static readonly IReadOnlyList<ParteRetrato> PartesPadrao =
        [ParteRetrato.Identificacao, ParteRetrato.Chuva, ParteRetrato.Rebanho, ParteRetrato.Pasto];

    public FrasesAutorizacaoDados Textos => frases.AutorizacaoDados;
    public FrasesDadosDaFazenda TextosDoAgente => frases.ConsultaCar.Dados;

    /// <summary>O último dia em que o agente vê os dados, para o aceite feito em <paramref name="diaDoAceite"/>.</summary>
    public static DateOnly ValidaAte(DateOnly diaDoAceite) => diaDoAceite.AddDays(DiasDeValidade);

    public static SituacaoAutorizacao Situacao(AutorizacaoDados a, DateOnly hoje) =>
        a.RevogadoEm is not null ? SituacaoAutorizacao.Tirada
        : a.RecusadoEm is not null ? SituacaoAutorizacao.Recusada
        : a.SubstituidaPor is not null ? SituacaoAutorizacao.Renovada
        : a.AceitoEm is null ? SituacaoAutorizacao.Aguardando
        : a.ValidaAte >= hoje ? SituacaoAutorizacao.Valendo
        : SituacaoAutorizacao.Vencida;

    /// <summary>Aceita, não tirada, não renovada e até o último dia, inclusive.</summary>
    public static bool Valendo(AutorizacaoDados a, DateOnly hoje) => Situacao(a, hoje) == SituacaoAutorizacao.Valendo;

    /// <summary>Quantos dias faltam (0 no último dia); nulo quando não está valendo.</summary>
    public static int? DiasRestantes(AutorizacaoDados a, DateOnly hoje) =>
        Valendo(a, hoje) ? a.ValidaAte!.Value.DayNumber - hoje.DayNumber : null;

    public static bool PertoDeVencer(AutorizacaoDados a, DateOnly hoje) => DiasRestantes(a, hoje) is <= DiasDeAviso;

    /// <summary>
    /// O agente pode pedir de novo pela mesma fazenda (renovação): perto de vencer, vencida, tirada ou recusada. A
    /// fazenda precisa ser conhecida (o pedido pelo celular recusado volta a ser pedido pelo relatório do CAR).
    /// </summary>
    public static bool PodePedirDeNovo(AutorizacaoDados a, DateOnly hoje) =>
        a.FazendaId is not null && Situacao(a, hoje) switch
        {
            SituacaoAutorizacao.Valendo => PertoDeVencer(a, hoje),
            SituacaoAutorizacao.Vencida or SituacaoAutorizacao.Tirada or SituacaoAutorizacao.Recusada => true,
            _ => false,
        };

    /// <summary>O agente pode desistir do pedido esperando ou da autorização ainda viva.</summary>
    public static bool PodeDesistir(AutorizacaoDados a, DateOnly hoje) =>
        Situacao(a, hoje) is SituacaoAutorizacao.Aguardando or SituacaoAutorizacao.Valendo or SituacaoAutorizacao.Vencida;

    /// <summary>O produtor pode tirar a autorização que ainda vale ou venceu (não tirada nem trocada).</summary>
    public static bool PodeTirar(AutorizacaoDados a, DateOnly hoje) =>
        Situacao(a, hoje) is SituacaoAutorizacao.Valendo or SituacaoAutorizacao.Vencida;

    /// <summary>
    /// As partes marcadas no formulário, na ordem do retrato. Nulo quando nenhuma foi marcada ou veio uma desconhecida
    /// (o formulário só manda as chaves gravadas no banco).
    /// </summary>
    public static IReadOnlyList<ParteRetrato>? LerPartes(IEnumerable<string>? marcadas)
    {
        var lista = (marcadas ?? []).Where(m => !string.IsNullOrWhiteSpace(m)).ToList();
        if (lista.Count == 0) return null;
        var partes = new HashSet<ParteRetrato>();
        foreach (var chave in lista)
        {
            var parte = Enum.GetValues<ParteRetrato>().FirstOrDefault(p => p.Banco() == chave.Trim(), (ParteRetrato)(-1));
            if (!Enum.IsDefined(parte)) return null;
            partes.Add(parte);
        }
        return [.. partes.Order()];
    }

    /// <summary>A chave de cada parte no banco e no formulário (<c>identificacao</c>).</summary>
    public static string Chave(ParteRetrato parte) => parte.Banco();

    public FrasesParteRetrato Parte(ParteRetrato parte) => Textos.Partes[Chave(parte)];

    /// <summary>"a fazenda, chuva e seca, rebanho e pasto", em minúsculas e na ordem do retrato.</summary>
    public string NomeDasPartes(IEnumerable<ParteRetrato> partes)
    {
        var nomes = partes.Order().Select(p => Parte(p).Nome.ToLowerInvariant()).ToList();
        return nomes.Count <= 1 ? string.Concat(nomes) : $"{string.Join(", ", nomes[..^1])} e {nomes[^1]}";
    }

    /// <summary>As aberturas do retrato (as partes gravadas juntas numa abertura), as mais novas primeiro.</summary>
    public static IReadOnlyList<AberturaDados> Aberturas(IEnumerable<LeituraDados> leituras) =>
        [.. leituras.GroupBy(l => l.LidoEm).OrderByDescending(g => g.Key)
            .Select(g => new AberturaDados(g.Key, [.. g.Select(l => l.Parte).Distinct().Order()]))];

    /// <summary>A situação, com a data, na lista do agente ("Pode ver até 3 de março", "Venceu em 2 de dezembro").</summary>
    public string AndamentoDoAgente(AutorizacaoDados a, DateOnly hoje)
    {
        var t = TextosDoAgente;
        var (modelo, dia) = Situacao(a, hoje) switch
        {
            SituacaoAutorizacao.Valendo => (t.Valendo, a.ValidaAte!.Value),
            SituacaoAutorizacao.Vencida => (t.Vencida, a.ValidaAte!.Value.AddDays(1)),
            SituacaoAutorizacao.Recusada => (t.Recusada, HorarioOficial.Dia(a.RecusadoEm!.Value)),
            SituacaoAutorizacao.Tirada => (a.RevogadoPor == a.ProfissionalId ? t.Desistiu : t.Tirada, HorarioOficial.Dia(a.RevogadoEm!.Value)),
            SituacaoAutorizacao.Renovada => (t.Renovada, HorarioOficial.Dia(a.AceitoEm!.Value)),
            _ => (t.Aguardando, HorarioOficial.Dia(a.PedidoEm)),
        };
        return Frases.Preencher(modelo, ("data", Datas.PorExtenso(dia, hoje)));
    }

    /// <summary>O aviso de prazo para o agente: nulo fora dos últimos <see cref="DiasDeAviso"/> dias.</summary>
    public string? AvisoDePrazo(AutorizacaoDados a, DateOnly hoje) => DiasRestantes(a, hoje) switch
    {
        null or > DiasDeAviso => null,
        0 => TextosDoAgente.VenceHoje,
        1 => TextosDoAgente.FaltaUm,
        var dias => Frases.Preencher(TextosDoAgente.Faltam, ("dias", dias!.Value)),
    };

    /// <summary>A situação, com a data, na fazenda do produtor ("Pode ver até 3 de março").</summary>
    public string AndamentoDoProdutor(AutorizacaoDados a, DateOnly hoje)
    {
        var t = Textos;
        var (modelo, dia) = Situacao(a, hoje) switch
        {
            SituacaoAutorizacao.Valendo => (t.Ate, a.ValidaAte!.Value),
            SituacaoAutorizacao.Vencida => (t.Venceu, a.ValidaAte!.Value.AddDays(1)),
            SituacaoAutorizacao.Tirada => (t.Tirada, HorarioOficial.Dia(a.RevogadoEm!.Value)),
            SituacaoAutorizacao.Renovada => (t.Renovada, HorarioOficial.Dia(a.AceitoEm!.Value)),
            _ => (t.Esperando, HorarioOficial.Dia(a.PedidoEm)),
        };
        return Frases.Preencher(modelo, ("data", Datas.PorExtenso(dia, hoje)));
    }
}
