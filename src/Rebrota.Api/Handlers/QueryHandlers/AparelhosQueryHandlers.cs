using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Infrastructure.Push;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>A chave pública VAPID (a privada nunca sai do servidor).</summary>
public sealed class ChaveDoPushQueryHandler(IEnvioDePush push) : IRequestHandler<ChaveDoPushQuery, BaseResult<ChaveDoPushDto>>
{
    public Task<BaseResult<ChaveDoPushDto>> Handle(ChaveDoPushQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(BaseResult<ChaveDoPushDto>.CreateSuccess(new ChaveDoPushDto(push.ChavePublica)));
}
