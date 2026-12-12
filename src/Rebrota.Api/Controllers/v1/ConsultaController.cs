using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Configurations;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// A consulta por CAR e pela localização (porta de <c>Pages/Consulta</c>): técnico de campo, agente de crédito,
/// administrador e suporte (política <see cref="AutenticacaoConfig.PoliticaConsulta"/>; o produtor recebe 403).
/// </summary>
[Route("api/v1/consulta")]
[Authorize(Policy = AutenticacaoConfig.PoliticaConsulta)]
public sealed class ConsultaController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A tela: o que o relatório traz, os pontos à espera, as respostas dos produtores e "Minhas consultas" (<c>?busca&amp;filtro</c>).</summary>
    [HttpGet]
    public Task<ActionResult<BaseResult<ConsultasDto>>> Consultas([FromQuery] string? busca, [FromQuery] string? filtro, CancellationToken cancelamento) =>
        Responder(new ConsultasQuery(busca, filtro), cancelamento);

    /// <summary>Consultar pelo número do CAR: o aviso com o link do relatório (reaproveitada: <c>jaRegistrado</c>). Erro no campo <c>numero</c>.</summary>
    [HttpPost]
    public Task<ActionResult<BaseResult<AvisoDto>>> Consultar([FromBody] ConsultarCarRequest corpo, CancellationToken cancelamento) =>
        Responder(new ConsultarCarCommand(corpo.Numero, corpo.DeNovo), cancelamento);

    /// <summary>O ponto marcado na fazenda: grava e busca o CAR. O aviso leva ao relatório ou ao ponto; o mesmo <c>envio</c> volta com <c>jaRegistrado</c>.</summary>
    [HttpPost("local")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Marcar([FromBody] MarcarPontoRequest corpo, CancellationToken cancelamento) =>
        Responder(new MarcarPontoCommand(corpo.Lat, corpo.Lon, corpo.Precisao, corpo.MarcadoEm, corpo.Nota, corpo.Envio), cancelamento);

    /// <summary>Um ponto marcado: esperando a busca, os CARs para escolher, nenhum ou já consultado (com o link).</summary>
    [HttpGet("local/{localId:guid}")]
    public Task<ActionResult<BaseResult<PontoDaConsultaDto>>> Ponto(Guid localId, CancellationToken cancelamento) =>
        Responder(new PontoDaConsultaQuery(localId), cancelamento);

    /// <summary>Buscar de novo o CAR do ponto (o SICAR estava fora do ar ou passou do limite por hora). Só quem marcou.</summary>
    [HttpPost("local/{localId:guid}/buscar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> BuscarDeNovo(Guid localId, CancellationToken cancelamento) =>
        Responder(new BuscarPontoDeNovoCommand(localId), cancelamento);

    /// <summary>Escolher um dos CARs achados em volta do ponto: faz a consulta dele. Fora da lista: campo <c>codigo</c>.</summary>
    [HttpPost("local/{localId:guid}/escolher")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Escolher(Guid localId, [FromBody] EscolherCarRequest corpo, CancellationToken cancelamento) =>
        Responder(new EscolherCarDoPontoCommand(localId, corpo.Codigo), cancelamento);
}
