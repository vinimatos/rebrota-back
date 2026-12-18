using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// Convidar fazendeiros (Minha conta): o dono de fazenda, o administrador e o suporte mandam convites por e-mail para
/// outras pessoas criarem o acesso. O convite vai preso ao e-mail, vale 30 dias e cria uma conta só. O suporte decide
/// quantos cada um pode ter ao mesmo tempo (<c>suporte/convites/limites</c>).
/// </summary>
[Route("api/v1/convites")]
public sealed class ConvitesController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>Se pode convidar agora (e, se não, por quê), o limite, as fazendas para escolher e os convites mandados.</summary>
    [HttpGet]
    public Task<ActionResult<BaseResult<ConvitesDto>>> Convites(CancellationToken cancelamento) => Responder(new ConvitesQuery(), cancelamento);

    /// <summary>
    /// Mandar um convite. O código vem só nesta resposta (com o endereço, para o WhatsApp). Erros nos campos <c>email</c>
    /// (inválido, já tem conta, já convidado), <c>nome</c> e <c>fazendaId</c>; sem direito, limite ou freio do dia: 409.
    /// O e-mail que não sai não desfaz o convite (<c>emailEnviado</c> falso).
    /// </summary>
    [HttpPost]
    public Task<ActionResult<BaseResult<ConviteEnviadoDto>>> Convidar([FromBody] ConvidarRequest corpo, CancellationToken cancelamento) =>
        Responder(new ConvidarCommand(corpo.Email, corpo.Nome, corpo.FazendaId), cancelamento);

    /// <summary>Reenviar (o que ainda vale ou venceu): código novo, o antigo deixa de valer. Já usado ou cancelado: 409; de outra pessoa: 404.</summary>
    [HttpPost("{id:long}/reenviar")]
    public Task<ActionResult<BaseResult<ConviteEnviadoDto>>> Reenviar(long id, CancellationToken cancelamento) =>
        Responder(new ReenviarConviteCommand(id), cancelamento);

    /// <summary>Cancelar o convite que ainda não foi usado. Já cancelado: <c>jaRegistrado</c>; já usado: 409; de outra pessoa: 404.</summary>
    [HttpPost("{id:long}/cancelar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Cancelar(long id, CancellationToken cancelamento) =>
        Responder(new CancelarConviteCommand(id), cancelamento);
}
