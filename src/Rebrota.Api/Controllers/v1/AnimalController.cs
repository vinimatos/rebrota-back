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
/// A ficha do animal pelo brinco: o cadastro, as pesagens (balança, fita, a olho), pesar (funciona sem sinal), corrigir o
/// cadastro e tirar do cadastro. Dado do produtor. No protótipo era <c>/animal/{id}</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/animais/{animalId:guid}")]
public sealed class AnimalController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A ficha do animal (<c>corrigir</c>: abre uma pesagem para corrigir).</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<FichaDoAnimalDto>>> Ficha(Guid fazendaId, Guid animalId, [FromQuery] long? corrigir, CancellationToken cancelamento) =>
        Responder(new FichaDoAnimalQuery(animalId, corrigir), cancelamento);

    /// <summary>Pesa o animal, ou corrige uma pesagem (<c>corrige</c>): a antiga fica guardada e sai das contas.</summary>
    [HttpPost("pesagens")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "pesou um animal")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Pesar(Guid fazendaId, Guid animalId, [FromBody] PesarAnimalRequest corpo, CancellationToken cancelamento) =>
        Responder(new PesarAnimalCommand(animalId, corpo.Peso, corpo.Data, corpo.Metodo, corpo.Corrige, corpo.Envio), cancelamento);

    /// <summary>Corrige o cadastro do animal (também o lote).</summary>
    [HttpPut]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "corrigiu o cadastro de um animal")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Editar(Guid fazendaId, Guid animalId, [FromBody] EditarAnimalRequest corpo, CancellationToken cancelamento) =>
        Responder(new EditarAnimalCommand(animalId, corpo.Brinco, corpo.Sexo, corpo.Raca, corpo.Nascimento, corpo.LoteId), cancelamento);

    /// <summary>Tira o animal do cadastro (vendido, morreu, outro). Não apaga: as pesagens ficam guardadas.</summary>
    [HttpPost("saida")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "tirou um animal do cadastro")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Tirar(Guid fazendaId, Guid animalId, [FromBody] TirarAnimalRequest corpo, CancellationToken cancelamento) =>
        Responder(new TirarAnimalCommand(animalId, corpo.Saida, corpo.SaiuEm), cancelamento);
}
