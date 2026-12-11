namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>O leite do dia: o dia, os litros e os animais ordenhados (como digitados), o código do formulário ou a versão que abriu (correção).</summary>
public sealed record LeiteRequest(DateOnly? Data, string? Litros, string? Animais, Guid? Envio, DateTimeOffset? Versao);

/// <summary>A venda do leite: o dia, os litros entregues e o valor recebido (como digitados), o comprador, o código do formulário ou a versão (correção).</summary>
public sealed record VendaLeiteRequest(DateOnly? Data, string? Litros, string? Valor, string? Comprador, Guid? Envio, DateTimeOffset? Versao);
