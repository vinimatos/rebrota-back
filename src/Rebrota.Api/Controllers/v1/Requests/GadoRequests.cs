namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>
/// O lote novo: nome, categoria (como o banco grava: garrote, vaca...), quantos (como digitado), onde está (id da área ou
/// <c>nao-sei</c>), peso médio em kg (opcional, como digitado) e <c>leite</c> ou <c>corte</c>.
/// </summary>
public sealed record NovoLoteRequest(string? Nome, string? Categoria, string? Quantidade, string? Local, string? Peso, string? Finalidade,
    bool DaCalculadora = false);

/// <summary>
/// A edição do lote. Quando a quantidade muda, <c>motivoQuantidade</c> diz por quê: <c>mudou</c> (entrou ou saiu gado, no
/// dia <c>quantidadeMudouEm</c>) ou <c>corrigiu</c> (o número estava errado).
/// </summary>
public sealed record EditarLoteRequest(string? Nome, string? Categoria, string? Quantidade, string? Finalidade, string? MotivoQuantidade = null,
    DateOnly? QuantidadeMudouEm = null);

/// <summary>Por que o lote saiu (vendido, abatido, morreram, transferido, engano) e quando.</summary>
public sealed record EncerrarLoteRequest(string? Motivo, DateOnly? Data);

/// <summary>Para onde o lote foi (id da área, <c>curral:{id}</c> ou <c>nao-sei</c>) e quando.</summary>
public sealed record MudarLoteRequest(string? Local, DateOnly? Data, Guid? Envio);

/// <summary>A pesagem: dia, peso médio e quantos animais (como digitados). <c>corrigir</c>: a pesagem que esta substitui.</summary>
public sealed record PesagemRequest(DateOnly? Data, string? Peso, string? Animais, Guid? Envio, long? Corrigir);

/// <summary>"Parou de dar": o dia em que o lote parou de comer (sem data, hoje).</summary>
public sealed record PararComidaRequest(DateOnly? Data);
