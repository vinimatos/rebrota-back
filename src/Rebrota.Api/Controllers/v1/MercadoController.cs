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
/// Mercado do boi: a arroba na praça mais perto, a bolsa, os lotes de corte pelo preço de hoje e os avisos do mercado de
/// cada pessoa. Tela de dinheiro (o vaqueiro não abre). No protótipo era <c>/fazenda/{id}/mercado</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/mercado")]
public sealed class MercadoController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A tela Mercado do boi.</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<MercadoDto>>> Tela(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new MercadoQuery(), cancelamento);

    /// <summary>"Quero receber avisos do mercado" (a pessoa, para si; o suporte não pede por ninguém).</summary>
    [HttpPost("avisos")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "pediu os avisos do mercado")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Pedir(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new PedirAvisosDoMercadoCommand(), cancelamento);

    /// <summary>"Parar os avisos".</summary>
    [HttpDelete("avisos")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "parou os avisos do mercado")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Parar(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new PararAvisosDoMercadoCommand(), cancelamento);
}
