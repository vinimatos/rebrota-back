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
/// Crédito rural no banco: o guia (linhas, documentos, passo a passo), a lista "Já tenho" / "Não preciso", os relatórios
/// do CAR aceitos e quem vê os dados da fazenda (agentes de crédito). Tela de dinheiro; só o dono (ou o suporte por ele)
/// autoriza e tira. No protótipo era <c>/fazenda/{id}/credito</c> (com <c>/documentos</c> e <c>/no-banco</c>).
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/credito")]
public sealed class CreditoController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>As três partes da tela, com a escolha do produtor (<c>perfil</c>: familiar, medio, demais; <c>objetivo</c>: custeio, investir...).</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<CreditoDto>>> Tela(Guid fazendaId, [FromQuery] string? perfil, [FromQuery] string? objetivo,
        CancellationToken cancelamento) =>
        Responder(new CreditoQuery(perfil, objetivo), cancelamento);

    /// <summary>"Já tenho" ou "Não preciso" num documento.</summary>
    [HttpPut("documentos/{documento}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "marcou um documento do crédito")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Marcar(Guid fazendaId, string documento, [FromBody] MarcarDocumentoRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new MarcarDocumentoCommand(documento, corpo.Situacao), cancelamento);

    /// <summary>Desfaz a marca do documento.</summary>
    [HttpDelete("documentos/{documento}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "desmarcou um documento do crédito")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Desmarcar(Guid fazendaId, string documento, CancellationToken cancelamento) =>
        Responder(new DesmarcarDocumentoCommand(documento), cancelamento);

    /// <summary>O dono deixa um agente de crédito ver os dados direto, pelo celular dele (com <c>envio</c>).</summary>
    [HttpPost("autorizacoes")]
    [AcessoFazenda(UsoDaFazenda.SoDono, Dinheiro = true, Trilha = "deixou um agente de crédito ver os dados da fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Autorizar(Guid fazendaId, [FromBody] AutorizarAgenteRequest corpo, CancellationToken cancelamento) =>
        Responder(new AutorizarAgenteCommand(corpo.CelularAgente, corpo.Partes, corpo.Envio), cancelamento);

    /// <summary>O dono tira a autorização (o agente deixa de ver na hora; já tirada ou vencida: 409).</summary>
    [HttpDelete("autorizacoes/{autorizacaoId:long}")]
    [AcessoFazenda(UsoDaFazenda.SoDono, Dinheiro = true, Trilha = "tirou a autorização de um agente de crédito")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TirarAutorizacao(Guid fazendaId, long autorizacaoId, CancellationToken cancelamento) =>
        Responder(new TirarAutorizacaoCommand(autorizacaoId), cancelamento);

    /// <summary>O que o agente abriu dos dados da fazenda.</summary>
    [HttpGet("dados/{autorizacaoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<AberturasDosDadosDto>>> Aberturas(Guid fazendaId, long autorizacaoId, CancellationToken cancelamento) =>
        Responder(new AberturasDosDadosQuery(autorizacaoId), cancelamento);

    /// <summary>Um relatório do CAR aceito na fazenda, em linguagem de campo.</summary>
    [HttpGet("car/{envioId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<RelatorioCarDaFazendaDto>>> RelatorioCar(Guid fazendaId, long envioId, CancellationToken cancelamento) =>
        Responder(new RelatorioCarDaFazendaQuery(envioId), cancelamento);

    /// <summary>O dono tira o relatório do CAR da fazenda (só grava a data).</summary>
    [HttpDelete("car/{envioId:long}")]
    [AcessoFazenda(UsoDaFazenda.SoDono, Dinheiro = true, Trilha = "tirou o relatório do CAR da fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TirarRelatorioCar(Guid fazendaId, long envioId, CancellationToken cancelamento) =>
        Responder(new TirarRelatorioCarCommand(envioId), cancelamento);
}
