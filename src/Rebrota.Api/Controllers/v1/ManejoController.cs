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
/// Manejo e protocolos de adaptação: os da fazenda (cadastrar, corrigir com a versão, excluir se nenhum lote usou), o
/// catálogo da área técnica para usar com um toque e as orientações. Dado do produtor. No protótipo eram
/// <c>/fazenda/{id}/protocolos</c>, <c>.../novo</c> e <c>.../{número}</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/protocolos")]
public sealed class ManejoController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>Os protocolos, os modelos, as orientações e as correções.</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<ProtocolosDto>>> Lista(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new ProtocolosQuery(), cancelamento);

    /// <summary>"Usar este modelo": copia o modelo para a fazenda (o toque duplo não copia duas vezes).</summary>
    [HttpPost("modelos/{modeloId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "cadastrou um protocolo a partir de um modelo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> UsarModelo(Guid fazendaId, long modeloId, CancellationToken cancelamento) =>
        Responder(new UsarModeloCommand(modeloId), cancelamento);

    /// <summary>Um protocolo novo: o que o formulário precisa.</summary>
    [HttpGet("novo")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<ProtocoloFormDto>>> Novo(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new ProtocoloQuery(null), cancelamento);

    /// <summary>Um protocolo aberto para corrigir ou excluir, com os lotes que seguem e o rastro.</summary>
    [HttpGet("{protocoloId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<ProtocoloFormDto>>> Protocolo(Guid fazendaId, long protocoloId, CancellationToken cancelamento) =>
        Responder(new ProtocoloQuery(protocoloId), cancelamento);

    /// <summary>Cadastra um protocolo (o reenvio do celular não grava outro).</summary>
    [HttpPost]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "cadastrou ou corrigiu um protocolo de adaptação")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Cadastrar(Guid fazendaId, [FromBody] ProtocoloRequest corpo, CancellationToken cancelamento) =>
        Responder(new ProtocoloCommand(null, corpo.Nome, corpo.Fase, corpo.Minimo, corpo.Maximo, corpo.Envio, null), cancelamento);

    /// <summary>Corrige o protocolo (409 se outra pessoa corrigiu antes).</summary>
    [HttpPut("{protocoloId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "cadastrou ou corrigiu um protocolo de adaptação")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Corrigir(Guid fazendaId, long protocoloId, [FromBody] ProtocoloRequest corpo, CancellationToken cancelamento) =>
        Responder(new ProtocoloCommand(protocoloId, corpo.Nome, corpo.Fase, corpo.Minimo, corpo.Maximo, null, corpo.Versao), cancelamento);

    /// <summary>Exclui o protocolo (409 se algum lote já usou).</summary>
    [HttpDelete("{protocoloId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "excluiu um protocolo de adaptação")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Excluir(Guid fazendaId, long protocoloId, CancellationToken cancelamento) =>
        Responder(new ExcluirProtocoloCommand(protocoloId), cancelamento);
}
