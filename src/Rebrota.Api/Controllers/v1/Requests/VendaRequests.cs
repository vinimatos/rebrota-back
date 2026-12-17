namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>
/// A venda: quantos, o peso médio, o preço pela arroba ou o total (como digitados), o comprador, o dia, o código do
/// formulário e a confirmação de que os animais não vão para o abate (quando há carência em aberto).
/// </summary>
public sealed record VendaRequest(string? Animais, string? Peso, string? PrecoArroba, string? Valor, string? Comprador, DateOnly? Data, Guid? Envio,
    bool SemAbate = false);

/// <summary>Um brinco na venda animal por animal, com o peso que vale nesta venda (como digitado; vazio na venda por cabeça sem peso).</summary>
public sealed record AnimalVendidoRequest(Guid Id, string? Peso);

/// <summary>
/// A venda combinada com o comprador, pela quantidade (<c>Quantidade</c> e o <c>Peso</c> médio, sem <c>Animais</c>) ou
/// pelo brinco (<c>Animais</c>): a forma do preço (<c>arroba_carcaca</c>, <c>arroba_viva</c>, <c>cabeca</c>, <c>quilo</c>,
/// <c>total</c>: o valor do lote), o preço, o rendimento de carcaça, os descontos, as parcelas, o comprador, o dia, o código
/// do formulário e a confirmação de que os animais não vão para o abate (quando há carência em aberto). Números como digitados.
/// </summary>
public sealed record VendaPorAnimalRequest(IReadOnlyList<AnimalVendidoRequest>? Animais, string? Forma, string? Preco, string? Rendimento, string? Funrural,
    string? Comissao, string? Frete, string? Parcelas, DateOnly? PrimeiraParcela, string? Comprador, DateOnly? Data, Guid? Envio, bool SemAbate = false,
    string? Quantidade = null, string? Peso = null);
