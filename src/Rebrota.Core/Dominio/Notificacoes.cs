namespace Rebrota.Core.Dominio;

/// <summary>
/// Notificações da fazenda (sino do topo): o que aconteceu com o pasto e a chuva que vale o produtor saber. Não são
/// pontos de atenção (problemas): são novidades, cada uma com o caminho para a tela que explica.
/// <see cref="DoisSatelites"/>: uma vez por fazenda, quando chega a primeira foto boa do Landsat (mais fotos no tempo nublado).
/// <see cref="Mercado"/>: aviso do mercado do boi, só para a pessoa que pediu (<see cref="NovaNotificacao.UsuarioId"/>).
/// <see cref="Estoque"/>: o estoque de ração vai acabar (ou acabou, ou chegou ao mínimo) e a compra que vai vencer.
/// <see cref="Ureia"/>: a chuva chegou (ou vem forte) e o lote come ureia; uma vez por lote e por época (<c>ServicoUreiaNaChuva</c>).
/// <see cref="DoseAtrasada"/>, <see cref="SemVacina"/>, <see cref="PastoSeco"/> e <see cref="RepresaBaixa"/>: o que pede ação e
/// também está em "O que merece sua atenção?" ou no calendário da seca, uma vez por item (<c>ServicoAvisosDoSino</c>).
/// </summary>
public enum TipoNotificacao { FotoNova, DescansoRespondeu, NaoRespondeu, ChuvaForte, DoisSatelites, Mercado, Estoque, Ureia, DoseAtrasada, SemVacina, PastoSeco, RepresaBaixa }

/// <summary>
/// Uma notificação para gravar. A <see cref="Chave"/> é única por fazenda: gerar de novo não duplica. Com
/// <see cref="UsuarioId"/>, só essa pessoa vê (o aviso do mercado); sem, o dono e a equipe.
/// </summary>
public sealed record NovaNotificacao(TipoNotificacao Tipo, string Chave, DateOnly Data, string Titulo, string Texto, string? Link,
    Guid? UsuarioId = null);

/// <summary>
/// O número do sino: quantas notificações a pessoa ainda não abriu, mais o que espera a resposta dela (relatório do CAR,
/// pedido de dados), e a mais nova que ela vê (nula: nenhuma), para o app saber se chegou alguma sem trazer a lista.
/// </summary>
public sealed record SinoDaPessoa(int NaoLidas, long? Ultima);

/// <summary>Uma notificação gravada, como a pessoa vê (com a fazenda e se ela já abriu).</summary>
public sealed class Notificacao
{
    public long Id { get; init; }
    public Guid FazendaId { get; init; }
    public string FazendaNome { get; init; } = "";
    public TipoNotificacao Tipo { get; init; }
    public DateOnly Data { get; init; }
    public string Titulo { get; init; } = "";
    public string Texto { get; init; } = "";
    public string? Link { get; init; }
    public DateTimeOffset CriadaEm { get; init; }
    public bool Lida { get; init; }
}

/// <summary>
/// Um navegador inscrito para o aviso com o app fechado (Web Push): o endereço do serviço de push e as chaves que o
/// navegador deu para cifrar a mensagem.
/// </summary>
public sealed record AparelhoPush(long Id, Guid UsuarioId, string Endpoint, string P256dh, string Auth);

/// <summary>Um aviso do sino que ainda não foi mandado aos aparelhos (com o nome da fazenda, para quem tem mais de uma).</summary>
public sealed record AvisoParaMandar(long Id, Guid FazendaId, string Fazenda, string Titulo, string Texto, string? Link, Guid? UsuarioId);
