using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A ficha do animal (<c>Corrigir</c>: a pesagem que vai ser corrigida).</summary>
public sealed record FichaDoAnimalQuery(Guid AnimalId, long? Corrigir) : IRequest<BaseResult<FichaDoAnimalDto>>;
