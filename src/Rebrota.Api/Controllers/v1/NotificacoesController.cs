using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// O sino: as notificações das fazendas da pessoa (dono ou equipe) dos últimos 30 dias. Cada pessoa vê só as dela. No
/// protótipo era <c>/notificacoes</c>.
/// </summary>
[Route("api/v1/notificacoes")]
public sealed class NotificacoesController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>As notificações (novas e vistas) e o que espera a resposta da pessoa.</summary>
    [HttpGet]
    public Task<ActionResult<BaseResult<NotificacoesDto>>> Lista(CancellationToken cancelamento) =>
        Responder(new NotificacoesQuery(), cancelamento);

    /// <summary>Abre a notificação: marca como lida e devolve a tela para onde ir.</summary>
    [HttpPost("{notificacaoId:long}/abrir")]
    public Task<ActionResult<BaseResult<NotificacaoAbertaDto>>> Abrir(long notificacaoId, CancellationToken cancelamento) =>
        Responder(new AbrirNotificacaoCommand(notificacaoId), cancelamento);

    /// <summary>Marca todas como vistas.</summary>
    [HttpPost("vistas")]
    public Task<ActionResult<BaseResult<AvisoDto>>> MarcarTodas(CancellationToken cancelamento) =>
        Responder(new MarcarNotificacoesCommand(), cancelamento);
}
