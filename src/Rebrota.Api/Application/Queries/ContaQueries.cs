using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>Quem está usando o app agora (com as preferências da conta).</summary>
public sealed record ObterEuQuery : IRequest<BaseResult<UsuarioDto>>;
