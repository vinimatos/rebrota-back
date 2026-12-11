namespace Rebrota.Core.Dominio;

/// <summary>
/// As partes do retrato da fazenda que o produtor autoriza o agente de crédito a ver. Gravadas em minúsculas
/// (<c>identificacao</c>, <c>dinheiro</c>), na ordem em que aparecem no retrato.
/// </summary>
public enum ParteRetrato { Identificacao, Chuva, Rebanho, Pasto, Dinheiro }

/// <summary>Quem começou: o agente pediu (pelo celular do produtor ou por uma fazenda) ou o produtor autorizou direto.</summary>
public enum PedidoPor { Profissional, Produtor }

/// <summary>Em que pé está a autorização, para as listas do agente e do produtor.</summary>
public enum SituacaoAutorizacao { Aguardando, Valendo, Vencida, Recusada, Tirada, Renovada }

/// <summary>
/// A autorização do produtor para o agente de crédito ver os dados da fazenda (fase 3 da consulta por CAR), só para
/// leitura e por um prazo. Nada se apaga: aceitar, recusar, tirar e renovar só gravam a data.
/// </summary>
public sealed class AutorizacaoDados
{
    public long Id { get; init; }
    public Guid ProfissionalId { get; init; }
    public string ProfissionalNome { get; init; } = "";
    /// <summary>O celular (login) do agente: é o que o produtor digitou na autorização direta.</summary>
    public string ProfissionalLogin { get; init; } = "";
    public Guid ProdutorId { get; init; }
    public string ProdutorNome { get; init; } = "";
    /// <summary>O celular (login) do produtor: é o que o agente digitou no pedido.</summary>
    public string ProdutorLogin { get; init; } = "";
    /// <summary>Nula até o aceite quando o pedido veio pelo celular do produtor.</summary>
    public Guid? FazendaId { get; init; }
    public string? FazendaNome { get; init; }
    public string? FazendaMunicipio { get; init; }
    public Guid? ConsultaId { get; init; }
    public PedidoPor PedidoPor { get; init; }
    public IReadOnlyList<ParteRetrato> Partes { get; init; } = [];
    public DateTimeOffset PedidoEm { get; init; }
    public DateTimeOffset? AceitoEm { get; init; }
    public DateTimeOffset? RecusadoEm { get; init; }
    /// <summary>Último dia (fuso da Bahia) em que o agente vê os dados.</summary>
    public DateOnly? ValidaAte { get; init; }
    public DateTimeOffset? RevogadoEm { get; init; }
    public Guid? RevogadoPor { get; init; }
    /// <summary>A autorização aceita depois para o mesmo agente e fazenda (renovação).</summary>
    public long? SubstituidaPor { get; init; }
    /// <summary>A última vez que o agente abriu o retrato (nula se nunca abriu).</summary>
    public DateTimeOffset? UltimaLeitura { get; init; }

    /// <summary>Esperando a resposta do produtor (o pedido do agente).</summary>
    public bool Aguardando => AceitoEm is null && RecusadoEm is null && RevogadoEm is null;

    /// <summary>
    /// O pedido veio por uma fazenda já escolhida (da equipe do agente ou renovação): o produtor não escolhe outra. Só se
    /// sabe antes do aceite: aceito, o pedido pelo celular também ganha a fazenda.
    /// </summary>
    public bool PelaFazenda => PedidoPor == PedidoPor.Profissional && FazendaId is not null && AceitoEm is null;
}

/// <summary>Uma parte do retrato aberta pelo agente, quando.</summary>
public sealed record LeituraDados(DateTimeOffset LidoEm, ParteRetrato Parte);

/// <summary>Uma abertura do retrato: quando e as partes mostradas.</summary>
public sealed record AberturaDados(DateTimeOffset Quando, IReadOnlyList<ParteRetrato> Partes);

/// <summary>Resultado de pedir para ver os dados.</summary>
public enum ResultadoPedidoDados { Pedido, JaPediu }

/// <summary>Uma resposta recente de produtor ao que o profissional mandou (relatório do CAR ou pedido para ver os dados).</summary>
/// <param name="Aceito">Falso: recusado.</param>
/// <param name="Link">A tela do profissional onde está o envio ou o pedido.</param>
public sealed record RespostaDoProdutor(DateTimeOffset Quando, bool Aceito, bool PedidoDeDados, string? Municipio, string ProdutorLogin,
    string? FazendaNome, string Link);
