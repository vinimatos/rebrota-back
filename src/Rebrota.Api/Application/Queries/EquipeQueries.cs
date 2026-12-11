using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>Quem mais usa a fazenda (gerente, vaqueiro).</summary>
public sealed record EquipeQuery : IRequest<BaseResult<EquipeDto>>;

/// <summary>Os dados da fazenda num arquivo (JSON), para o dono guardar ou levar para outro sistema (LGPD).</summary>
public sealed record DadosDaFazendaQuery : IRequest<BaseResult<string>>;

/// <summary>Os primeiros passos da fazenda.</summary>
public sealed record PrimeirosPassosQuery : IRequest<BaseResult<PrimeirosPassosCompletoDto>>;
