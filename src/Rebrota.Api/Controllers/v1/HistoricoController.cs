using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// O calendário da seca e o histórico da fazenda (o clima e as atividades). Só leitura; dado do produtor. No protótipo
/// eram <c>/fazenda/{id}/calendario</c>, <c>.../historico</c> e <c>.../historico/atividades</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}")]
public sealed class HistoricoController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>O calendário da seca.</summary>
    [HttpGet("calendario")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<CalendarioDto>>> Calendario(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new CalendarioQuery(), cancelamento);

    /// <summary>O histórico do clima (<c>ano</c>; <c>mes</c> de 1 a 12, que já chegou).</summary>
    [HttpGet("historico")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<HistoricoClimaDto>>> Clima(Guid fazendaId, [FromQuery] int? ano, [FromQuery] int? mes, CancellationToken cancelamento) =>
        Responder(new HistoricoClimaQuery(ano, mes), cancelamento);

    /// <summary>As atividades (<c>periodo</c>: tudo, 30d, 3m, 12m ou um ano; <c>categoria</c> e <c>tipo</c> no código do banco; <c>pagina</c>).</summary>
    [HttpGet("historico/atividades")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<AtividadesDto>>> Atividades(Guid fazendaId, [FromQuery] string? periodo, [FromQuery] string? categoria,
        [FromQuery] string? tipo, [FromQuery] int? pagina, CancellationToken cancelamento) =>
        Responder(new AtividadesQuery(periodo, categoria, tipo, pagina), cancelamento);
}
