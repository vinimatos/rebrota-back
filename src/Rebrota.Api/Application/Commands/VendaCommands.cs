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
