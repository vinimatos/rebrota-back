using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A consulta por CAR, com "Minhas consultas" buscadas por município ou número (<paramref name="Busca"/>) e o filtro.</summary>
public sealed record ConsultasQuery(string? Busca, string? Filtro) : IRequest<BaseResult<ConsultasDto>>;

/// <summary>Um ponto marcado na consulta pela localização (de quem marcou; o administrador também abre).</summary>
public sealed record PontoDaConsultaQuery(Guid LocalId) : IRequest<BaseResult<PontoDaConsultaDto>>;
