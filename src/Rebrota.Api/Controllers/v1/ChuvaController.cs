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
/// Chuva e clima: quanto choveu, a previsão, o começo do inverno, o pluviômetro e o relatório de seca. Dado do produtor
/// (o relatório é tela de dinheiro). No protótipo eram <c>/fazenda/{id}/chuva</c> e <c>.../chuva/relatorio-seca</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/chuva")]
public sealed class ChuvaController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A tela Chuva e clima.</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<ChuvaDto>>> Tela(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new ChuvaQuery(), cancelamento);

    /// <summary>Lança a chuva do pluviômetro (o mesmo dia de novo corrige o valor).</summary>
    [HttpPost("pluviometro")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "lançou uma chuva")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Lancar(Guid fazendaId, [FromBody] ChuvaRequest corpo, CancellationToken cancelamento) =>
        Responder(new LancarChuvaCommand(corpo.Mm, corpo.Data), cancelamento);

    /// <summary>Apaga o lançamento do pluviômetro de um dia (no dia volta a valer o satélite).</summary>
    [HttpDelete("pluviometro/{data}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "apagou uma chuva")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Apagar(Guid fazendaId, DateOnly data, CancellationToken cancelamento) =>
        Responder(new ApagarChuvaCommand(data), cancelamento);

    /// <summary>O relatório de seca para crédito e seguro, pronto para imprimir.</summary>
    [HttpGet("relatorio-seca")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<RelatorioSecaDto>>> RelatorioSeca(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new RelatorioSecaQuery(), cancelamento);
}
