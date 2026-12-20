using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// O aviso com o app fechado, na web (Web Push, sem Firebase): cada aviso novo do sino também chega ao celular de quem
/// marcou "Receber avisos do app no celular". O navegador pede a chave pública, inscreve-se no serviço de push dele e manda
/// a inscrição para cá. No Android com Chrome chega com o app fechado; no iPhone, só com o Rebrota na tela de início. O app
/// instalado (Firebase) fica para a fase do app. Não existia no protótipo.
/// </summary>
[Route("api/v1/aparelhos")]
public sealed class AparelhosController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A chave pública VAPID para <c>pushManager.subscribe</c>. Nula: o servidor está sem as chaves (não inscreva).</summary>
    [HttpGet("chave")]
    public Task<ActionResult<BaseResult<ChaveDoPushDto>>> Chave(CancellationToken cancelamento) =>
        Responder(new ChaveDoPushQuery(), cancelamento);

    /// <summary>
    /// Inscreve este navegador (o que <c>PushSubscription.toJSON()</c> dá, sem o <c>keys</c> em volta). O mesmo navegador
    /// numa conta nova passa a ser dela. Erros nos campos <c>endpoint</c> (só os serviços de push dos navegadores),
    /// <c>p256dh</c> e <c>auth</c>.
    /// </summary>
    [HttpPost]
    public Task<ActionResult<BaseResult<AvisoDto>>> Registrar([FromBody] RegistrarAparelhoRequest corpo, CancellationToken cancelamento) =>
        Responder(new RegistrarAparelhoCommand(corpo.Endpoint, corpo.P256dh, corpo.Auth), cancelamento);

    /// <summary>Tira este navegador (desmarcou a preferência ou vai sair da conta). Liberado com o termo ou a senha para trocar.</summary>
    [HttpDelete]
    [LiberadoSemTermo]
    [LiberadoComSenhaTemporaria]
    public Task<ActionResult<BaseResult<AvisoDto>>> Remover([FromQuery] string? endpoint, CancellationToken cancelamento) =>
        Responder(new RemoverAparelhoCommand(endpoint), cancelamento);
}
