using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>
/// Um lançamento do estoque. Compra: o tipo, o nome e o valor. Saída e contagem: o produto da lista ("tipo|nome"); na saída
/// também o motivo e a descrição. Os kg e o valor como digitados, o dia, o código do formulário ou a versão (correção).
/// </summary>
/// <c>Sacos</c> e <c>KgSaco</c>: a compra em sacos (no lugar de <c>Kg</c>; o total sai da conta). <c>VenceEm</c>: a validade (opcional).
public sealed record MovimentoEstoqueRequest(TipoSuplemento? TipoProduto, string? Nome, string? Produto, string? Kg, string? Valor, MotivoSaida? Motivo,
    string? Descricao, DateOnly? Data, Guid? Envio, DateTimeOffset? Versao, string? Sacos = null, string? KgSaco = null,
    DateOnly? VenceEm = null);

/// <summary>O estoque mínimo: o produto ("tipo|nome") e os kg (como digitados; sem kg, tira).</summary>
public sealed record MinimoRequest(string? Produto, string? Kg);

/// <summary>Uma reserva no campo: palma ou capineira, o nome, o pasto (opcional), as toneladas estimadas e o código do formulário.</summary>
public sealed record ReservaRequest(TipoReserva? Tipo, string? Nome, Guid? Area, string? Toneladas, Guid? Envio);

/// <summary>O corte da reserva: os kg cortados, o dia e o código do formulário.</summary>
public sealed record CorteRequest(string? Kg, DateOnly? Data, Guid? Envio);

/// <summary>A nova estimativa: as toneladas que ainda tem no campo.</summary>
public sealed record EstimativaRequest(string? Toneladas);
