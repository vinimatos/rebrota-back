using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>"Separar pastos": a escolha da área, as divisões que dá para desfazer e as cercas começadas.</summary>
public sealed record DividirQuery : IRequest<BaseResult<DividirDto>>;

/// <summary>"Separar pastos", a marcação de uma área (<c>Refazer</c>: a divisão que a nova troca, "mudar a linha").</summary>
public sealed record MarcarDivisaoQuery(Guid AreaId, Guid? Refazer) : IRequest<BaseResult<MarcarDivisaoDto>>;

/// <summary>"Tirar cerca" ou "Mudar cerca de lugar", a escolha dos dois pastos (já escolhidos: <c>Areas</c> ou <c>Cerca</c>).</summary>
public sealed record EscolherCercaQuery(IReadOnlyList<Guid> Areas, string? Cerca) : IRequest<BaseResult<EscolherCercaDto>>;
