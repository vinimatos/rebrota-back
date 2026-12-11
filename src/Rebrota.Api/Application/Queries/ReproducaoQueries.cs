using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A reprodução da fazenda.</summary>
public sealed record ReproducaoQuery : IRequest<BaseResult<ReproducaoDto>>;

/// <summary>A estação de monta nova ou a que vai ser corrigida (<c>Estacao</c>).</summary>
public sealed record EstacaoQuery(long? Estacao) : IRequest<BaseResult<EstacaoDto>>;

/// <summary>O diagnóstico de prenhez (<c>Lote</c>: o lote já escolhido).</summary>
public sealed record DiagnosticoQuery(Guid? Lote) : IRequest<BaseResult<DiagnosticoDto>>;
