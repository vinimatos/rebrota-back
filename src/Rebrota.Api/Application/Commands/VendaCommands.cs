using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Registra a venda: quantos, o peso médio, o preço pela arroba ou o total (como digitados), o comprador e o dia.
/// <c>SemAbate</c>: confirma que os animais não vão para o abate (carência em aberto). <c>Envio</c>: o reenvio não grava de novo.
/// </summary>
public sealed record VendaCommand(Guid LoteId, string? Animais, string? Peso, string? PrecoArroba, string? Valor, string? Comprador, DateOnly? Data,
    Guid? Envio, bool SemAbate) : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// Registra a venda combinada: pelo brinco (os brincos com o peso, como digitado) ou pela quantidade (<c>Animais</c> vazio:
/// <c>Quantidade</c> e o <c>Peso</c> médio), o combinado com o comprador e o dia.
/// <c>SemAbate</c>: confirma que os animais não vão para o abate (carência em aberto). <c>Envio</c>: o reenvio não grava de novo.
/// </summary>
public sealed record VendaPorAnimalCommand(Guid LoteId, IReadOnlyList<AnimalVendido> Animais, string? Forma,
    string? Preco, string? Rendimento, string? Funrural, string? Comissao, string? Frete, string? Parcelas, DateOnly? PrimeiraParcela,
    string? Comprador, DateOnly? Data, Guid? Envio, bool SemAbate, string? Quantidade = null, string? Peso = null) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Um brinco vendido, com o peso como digitado.</summary>
public sealed record AnimalVendido(Guid Id, string? Peso);
