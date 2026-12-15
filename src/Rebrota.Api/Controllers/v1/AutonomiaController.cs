using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// Autonomia (até quando a fazenda aguenta sem chuva) e o ajuste de lotação (quanto gado a comida aguenta até uma data),
/// com a medida do capim de cada pasto. Dado do produtor; o vaqueiro também abre. No protótipo eram
/// <c>/fazenda/{id}/autonomia</c> e <c>/fazenda/{id}/lotacao</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}")]
public sealed class AutonomiaController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A tela Autonomia.</summary>
    [HttpGet("autonomia")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<AutonomiaDto>>> Autonomia(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new AutonomiaQuery(), cancelamento);

    /// <summary>Quanto gado a comida aguenta até <paramref name="ate"/> (sem data: o que dá hoje).</summary>
    [HttpGet("lotacao")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<LotacaoDto>>> Lotacao(Guid fazendaId, [FromQuery] DateOnly? ate, CancellationToken cancelamento) =>
        Responder(new LotacaoQuery(ate), cancelamento);

    /// <summary>Grava a medida do capim de um pasto (com <c>envio</c>: o reenvio responde <c>jaRegistrado</c>).</summary>
    [HttpPost("lotacao/medidas")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "mediu o capim de um pasto")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Medir(Guid fazendaId, [FromBody] MedidaDaLotacaoRequest corpo, CancellationToken cancelamento) =>
        Responder(new MedirCapimDaLotacaoCommand(corpo.Pasto, corpo.Kg, corpo.Data, corpo.Observacao, corpo.Envio, corpo.Ate, corpo.Altura,
            corpo.Cobertura, corpo.Estado), cancelamento);

    /// <summary>Tira da conta uma medida do capim lançada por engano (fica guardada).</summary>
    [HttpDelete("lotacao/medidas/{medidaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "tirou uma medida do capim da conta")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TirarMedida(Guid fazendaId, long medidaId, [FromQuery] DateOnly? ate, CancellationToken cancelamento) =>
        Responder(new TirarMedidaDaLotacaoCommand(medidaId, ate), cancelamento);
}
