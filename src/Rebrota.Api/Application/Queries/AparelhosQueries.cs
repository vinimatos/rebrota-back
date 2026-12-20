using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A chave pública do aviso com o app fechado (nula sem as chaves no servidor).</summary>
public sealed record ChaveDoPushQuery : IRequest<BaseResult<ChaveDoPushDto>>;
