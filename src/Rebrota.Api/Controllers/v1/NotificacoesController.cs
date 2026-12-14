using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// O sino: as notificações das fazendas da pessoa (dono ou equipe) dos últimos 30 dias e o que espera a resposta dela
/// (relatório do CAR, pedido de dados de um agente de crédito). Cada pessoa vê só as dela. No protótipo era <c>/notificacoes</c>.
/// </summary>
[Route("api/v1/notificacoes")]
public sealed class NotificacoesController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>As notificações (novas e vistas) e o que espera a resposta da pessoa.</summary>
    [HttpGet]
    public Task<ActionResult<BaseResult<NotificacoesDto>>> Lista(CancellationToken cancelamento) =>
        Responder(new NotificacoesQuery(), cancelamento);

    /// <summary>
    /// O número do sino (as não abertas e o que espera a resposta da pessoa) e o id da notificação mais nova que ela vê.
    /// Leve, para o app perguntar a cada poucos minutos; a lista só quando a mais nova mudar.
    /// </summary>
    [HttpGet("nao-lidas")]
    public Task<ActionResult<BaseResult<SinoDto>>> NaoLidas(CancellationToken cancelamento) =>
        Responder(new SinoQuery(), cancelamento);

    /// <summary>Abre a notificação: marca como lida e devolve a tela para onde ir.</summary>
    [HttpPost("{notificacaoId:long}/abrir")]
    public Task<ActionResult<BaseResult<NotificacaoAbertaDto>>> Abrir(long notificacaoId, CancellationToken cancelamento) =>
        Responder(new AbrirNotificacaoCommand(notificacaoId), cancelamento);

    /// <summary>Marca todas como vistas.</summary>
    [HttpPost("vistas")]
    public Task<ActionResult<BaseResult<AvisoDto>>> MarcarTodas(CancellationToken cancelamento) =>
        Responder(new MarcarNotificacoesCommand(), cancelamento);

    /// <summary>Um relatório do CAR mandado à pessoa, esperando a resposta dela (de outra pessoa ou já respondido: 404).</summary>
    [HttpGet("car/{envioId:long}")]
    public Task<ActionResult<BaseResult<RelatorioCarParaResponderDto>>> RelatorioCar(long envioId, CancellationToken cancelamento) =>
        Responder(new RelatorioCarParaResponderQuery(envioId), cancelamento);

    /// <summary>Aceita o relatório do CAR, guardando na fazenda escolhida (já respondido: 409).</summary>
    [HttpPost("car/{envioId:long}/aceitar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> AceitarRelatorioCar(long envioId, [FromBody] AceitarRelatorioCarRequest corpo, CancellationToken cancelamento) =>
        Responder(new AceitarRelatorioCarCommand(envioId, corpo.FazendaId), cancelamento);

    /// <summary>Recusa o relatório do CAR (já respondido: 409).</summary>
    [HttpPost("car/{envioId:long}/recusar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> RecusarRelatorioCar(long envioId, CancellationToken cancelamento) =>
        Responder(new RecusarRelatorioCarCommand(envioId), cancelamento);

    /// <summary>Um pedido de dados de um agente de crédito, esperando a resposta da pessoa.</summary>
    [HttpGet("dados/{pedidoId:long}")]
    public Task<ActionResult<BaseResult<PedidoDeDadosParaResponderDto>>> PedidoDeDados(long pedidoId, CancellationToken cancelamento) =>
        Responder(new PedidoDeDadosParaResponderQuery(pedidoId), cancelamento);

    /// <summary>Aceita o pedido de dados: a fazenda e as partes que o agente pode ver, por 90 dias (já respondido: 409).</summary>
    [HttpPost("dados/{pedidoId:long}/aceitar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> AceitarPedidoDeDados(long pedidoId, [FromBody] AceitarPedidoDeDadosRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new AceitarPedidoDeDadosCommand(pedidoId, corpo.FazendaId, corpo.Partes), cancelamento);

    /// <summary>Recusa o pedido de dados (já respondido: 409).</summary>
    [HttpPost("dados/{pedidoId:long}/recusar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> RecusarPedidoDeDados(long pedidoId, CancellationToken cancelamento) =>
        Responder(new RecusarPedidoDeDadosCommand(pedidoId), cancelamento);
}
