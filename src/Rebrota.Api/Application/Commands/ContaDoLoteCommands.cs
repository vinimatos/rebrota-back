using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Grava (a primeira vez, com <c>Envio</c>) ou corrige no lugar (com a <c>Versao</c> que abriu) a compra e as metas do
/// lote, números como digitados.
/// </summary>
public sealed record SalvarContaDoLoteCommand(Guid LoteId, string? Valor, string? Animais, string? Peso, DateOnly? Data, string? MetaRecria,
    string? MetaVenda, string? GanhoRecria, string? GanhoEngorda, string? Suplemento, string? CustoMes, Guid? Envio, DateTimeOffset? Versao)
    : IRequest<BaseResult<AvisoDto>>;
