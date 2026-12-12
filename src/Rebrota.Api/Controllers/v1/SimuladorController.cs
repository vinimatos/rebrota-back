using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// Simulador "E se...": a seca e as mudanças (vender, comprar, mudar o trato, segurar, carro-pipa), sem gravar nada na
/// fazenda, e os cenários guardados. Tela de dinheiro (o vaqueiro não abre). No protótipo era <c>/fazenda/{id}/simulador</c>,
/// com as premissas no endereço (os mesmos nomes aqui: <c>h</c>, <c>vLote</c>, <c>cTipo</c>...).
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/simulador")]
public sealed class SimuladorController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>Simula o cenário das premissas (sem nenhuma: uma seca de 90 dias, como está).</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<SimuladorDto>>> Simular(Guid fazendaId, [FromQuery] PremissasDoSimulador premissas, CancellationToken cancelamento) =>
        Responder(new SimuladorQuery(premissas), cancelamento);

    /// <summary>Guarda o cenário destas premissas, com o resumo do que a conta disse hoje.</summary>
    [HttpPost("cenarios")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "guardou um cenário do simulador")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Guardar(Guid fazendaId, [FromBody] PremissasDoSimulador corpo, CancellationToken cancelamento) =>
        Responder(new GuardarCenarioCommand(corpo), cancelamento);

    /// <summary>Tira um cenário guardado da lista.</summary>
    [HttpDelete("cenarios/{cenarioId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "tirou um cenário guardado do simulador")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Tirar(Guid fazendaId, long cenarioId, CancellationToken cancelamento) =>
        Responder(new TirarCenarioCommand(cenarioId), cancelamento);
}
