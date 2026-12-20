using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// De que fazenda é uma área, um lote ou um animal. As telas do protótipo têm o endereço sem a fazenda
/// (<c>/area/{id}</c>, <c>/lote/{id}</c>, <c>/animal/{id}</c>) e as rotas da API pedem <c>fazendaId</c>: o app pergunta
/// aqui antes. Quem não abriria a tela recebe 404.
/// </summary>
[Route("api/v1")]
public sealed class OndeFicaController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A fazenda da área; <c>represa</c> quando é uma represa (ela fica no cartão da tela Água).</summary>
    [HttpGet("areas/{areaId:guid}/fazenda")]
    public Task<ActionResult<BaseResult<OndeFicaDto>>> DaArea(Guid areaId, CancellationToken cancelamento) =>
        Responder(new FazendaDaAreaQuery(areaId), cancelamento);

    /// <summary>A fazenda do lote (também o encerrado).</summary>
    [HttpGet("lotes/{loteId:guid}/fazenda")]
    public Task<ActionResult<BaseResult<OndeFicaDto>>> DoLote(Guid loteId, CancellationToken cancelamento) =>
        Responder(new FazendaDoLoteQuery(loteId), cancelamento);

    /// <summary>A fazenda do animal (também o já tirado do cadastro).</summary>
    [HttpGet("animais/{animalId:guid}/fazenda")]
    public Task<ActionResult<BaseResult<OndeFicaDto>>> DoAnimal(Guid animalId, CancellationToken cancelamento) =>
        Responder(new FazendaDoAnimalQuery(animalId), cancelamento);
}
