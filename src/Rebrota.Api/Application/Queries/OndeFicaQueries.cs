using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>De que fazenda é a área (pasto, caatinga, piquete ou represa).</summary>
public sealed record FazendaDaAreaQuery(Guid AreaId) : IRequest<BaseResult<OndeFicaDto>>;

/// <summary>De que fazenda é o lote (ativo ou encerrado).</summary>
public sealed record FazendaDoLoteQuery(Guid LoteId) : IRequest<BaseResult<OndeFicaDto>>;

/// <summary>De que fazenda é o animal (ativo ou já tirado do cadastro).</summary>
public sealed record FazendaDoAnimalQuery(Guid AnimalId) : IRequest<BaseResult<OndeFicaDto>>;
