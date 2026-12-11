using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>Vender animais do lote (<c>Animais</c> e <c>Arroba</c>: do simulador, com ponto decimal).</summary>
public sealed record VendaQuery(Guid LoteId, string? Animais, string? Arroba) : IRequest<BaseResult<VendaDto>>;

/// <summary>Vendas e margem da fazenda.</summary>
public sealed record VendasQuery : IRequest<BaseResult<VendasDto>>;
