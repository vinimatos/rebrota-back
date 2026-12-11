namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>
/// A venda: quantos, o peso médio, o preço pela arroba ou o total (como digitados), o comprador, o dia, o código do
/// formulário e a confirmação de que os animais não vão para o abate (quando há carência em aberto).
/// </summary>
public sealed record VendaRequest(string? Animais, string? Peso, string? PrecoArroba, string? Valor, string? Comprador, DateOnly? Data, Guid? Envio,
    bool SemAbate = false);
