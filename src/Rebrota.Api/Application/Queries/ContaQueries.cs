using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>Quem está usando o app agora (com as preferências da conta).</summary>
public sealed record ObterEuQuery : IRequest<BaseResult<UsuarioDto>>;

/// <summary>As preferências de quem entrou.</summary>
public sealed record PreferenciasQuery : IRequest<BaseResult<PreferenciasDto>>;

/// <summary>O termo de uso em vigor e se quem entrou já aceitou.</summary>
public sealed record TermoQuery : IRequest<BaseResult<TermoDto>>;
