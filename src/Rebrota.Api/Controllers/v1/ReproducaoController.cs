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
/// A reprodução da fazenda: a estação de monta, o diagnóstico de prenhez dos lotes de vacas e novilhas, as vazias, os
/// partos previstos e o que vale emprenhar cedo. Dado do produtor; o vaqueiro abre e lança o exame, sem os valores.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/gado/reproducao")]
public sealed class ReproducaoController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A reprodução da fazenda, com as frases prontas.</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<ReproducaoDto>>> Reproducao(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new ReproducaoQuery(), cancelamento);

    /// <summary>Marcar a estação (<c>estacao</c>: a que vai ser corrigida).</summary>
    [HttpGet("estacao")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<EstacaoDto>>> ParaEstacao(Guid fazendaId, [FromQuery] long? estacao, CancellationToken cancelamento) =>
        Responder(new EstacaoQuery(estacao), cancelamento);

    /// <summary>Marca a estação de monta.</summary>
    [HttpPost("estacoes")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "marcou a estação de monta")]
    public Task<ActionResult<BaseResult<AvisoDto>>> MarcarEstacao(Guid fazendaId, [FromBody] EstacaoRequest corpo, CancellationToken cancelamento) =>
        Responder(new EstacaoCommand(corpo.Inicio, corpo.Fim, corpo.Envio, null), cancelamento);

    /// <summary>Corrige as datas da estação.</summary>
    [HttpPut("estacoes/{estacaoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "corrigiu a estação de monta")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirEstacao(Guid fazendaId, long estacaoId, [FromBody] EstacaoRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new EstacaoCommand(corpo.Inicio, corpo.Fim, null, estacaoId), cancelamento);

    /// <summary>Lançar o diagnóstico de prenhez (<c>lote</c>: o lote já escolhido).</summary>
    [HttpGet("diagnostico")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<DiagnosticoDto>>> ParaDiagnostico(Guid fazendaId, [FromQuery] Guid? lote, CancellationToken cancelamento) =>
        Responder(new DiagnosticoQuery(lote), cancelamento);

    /// <summary>Lança o diagnóstico de prenhez de um lote (formulário de campo: o reenvio não grava de novo).</summary>
    [HttpPost("exames")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "lançou o diagnóstico de prenhez de um lote")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Diagnostico(Guid fazendaId, [FromBody] DiagnosticoRequest corpo, CancellationToken cancelamento) =>
        Responder(new DiagnosticoCommand(corpo.Lote, corpo.Data, corpo.Examinadas, corpo.Prenhes, corpo.Cedo, corpo.Meio, corpo.Tarde, corpo.Envio),
            cancelamento);

    /// <summary>Anula o exame lançado por engano (fica guardado).</summary>
    [HttpDelete("exames/{exameId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "anulou um diagnóstico de prenhez")]
    public Task<ActionResult<BaseResult<AvisoDto>>> AnularExame(Guid fazendaId, long exameId, CancellationToken cancelamento) =>
        Responder(new AnularExameCommand(exameId), cancelamento);
}
