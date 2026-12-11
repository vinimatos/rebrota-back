using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>O leite do dia do lote (<c>Lancamento</c>: o lançamento que vai ser corrigido ou excluído).</summary>
public sealed record LeiteDoLoteQuery(Guid LoteId, long? Lancamento) : IRequest<BaseResult<LeiteDoLoteDto>>;

/// <summary>Uma venda do leite: nova (<c>Venda</c> nula) ou a que vai ser corrigida.</summary>
public sealed record VendaLeiteQuery(long? Venda) : IRequest<BaseResult<VendaLeiteDto>>;

/// <summary>O leite da fazenda e as vendas do leite.</summary>
public sealed record VendasLeiteQuery : IRequest<BaseResult<VendasLeiteDto>>;
