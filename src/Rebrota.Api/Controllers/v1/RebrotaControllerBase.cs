using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// Base dos controllers: login obrigatório, JSON, e a resposta padrão. Sucesso → 200; falha → 400, que o
/// <see cref="Infrastructure.Http.TipoErroResultFilter"/> troca por 401/403/404/409 conforme o handler classificou.
/// O controller só monta o comando e devolve <see cref="Responder{T}"/>: regra no Core, orquestração no handler.
/// </summary>
[ApiController]
[Authorize]
[Produces("application/json")]
public abstract class RebrotaControllerBase(IMediator mediator) : ControllerBase
{
    protected IMediator Mediator { get; } = mediator;

    protected async Task<ActionResult<BaseResult<T>>> Responder<T>(IRequest<BaseResult<T>> pedido, CancellationToken cancelamento)
    {
        var resultado = await Mediator.Send(pedido, cancelamento);
        return resultado.Success ? Ok(resultado) : BadRequest(resultado);
    }
}
