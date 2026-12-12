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
/// Saúde do rebanho: o calendário sanitário, os registros (vacina, vermífugo, tratamento, doença, veterinário, morte),
/// os remédios guardados com a validade. Funciona sem sinal (<c>envio</c>). Dado do produtor. No protótipo eram
/// <c>/fazenda/{id}/saude</c>, <c>.../saude/evento</c> e <c>.../saude/remedio</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/saude")]
public sealed class SaudeController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>As próximas doses, os remédios e os últimos registros.</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<SaudeDto>>> Tela(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new SaudeQuery(), cancelamento);

    /// <summary>Lançar na saúde (<c>lote</c>: veio do lote; <c>tipo</c> e <c>produto</c>: veio de uma dose marcada).</summary>
    [HttpGet("registro")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<RegistroSaudeDto>>> ParaRegistrar(Guid fazendaId, [FromQuery] Guid? lote, [FromQuery] TipoSaude? tipo,
        [FromQuery] string? produto, CancellationToken cancelamento) =>
        Responder(new RegistroSaudeQuery(lote, tipo, produto), cancelamento);

    /// <summary>Lança um registro de saúde (o reenvio do celular não grava de novo).</summary>
    [HttpPost("registros")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "lançou um registro de saúde")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Registrar(Guid fazendaId, [FromBody] RegistroSaudeRequest corpo, CancellationToken cancelamento) =>
        Responder(new RegistrarSaudeCommand(corpo.Lote, corpo.Tipo, corpo.Produto, corpo.Dose, corpo.Animais, corpo.Custo, corpo.Data, corpo.ProximaDose,
            corpo.Carencia, corpo.Observacao, corpo.Envio), cancelamento);

    /// <summary>Exclui um registro lançado por engano (fica guardado; a morte não se exclui).</summary>
    [HttpDelete("registros/{eventoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "excluiu um registro de saúde")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Excluir(Guid fazendaId, long eventoId, CancellationToken cancelamento) =>
        Responder(new ExcluirSaudeCommand(eventoId), cancelamento);

    /// <summary>Guardar um remédio: o que o formulário precisa.</summary>
    [HttpGet("remedio")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<RemedioFormDto>>> ParaGuardar(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new RemedioQuery(), cancelamento);

    /// <summary>Guarda um remédio na lista (o reenvio do celular não grava de novo).</summary>
    [HttpPost("remedios")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "guardou um remédio na lista")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Guardar(Guid fazendaId, [FromBody] RemedioRequest corpo, CancellationToken cancelamento) =>
        Responder(new GuardarRemedioCommand(corpo.Nome, corpo.Quantidade, corpo.Validade, corpo.Envio), cancelamento);

    /// <summary>"Acabou" ou "joguei fora": o remédio sai da lista.</summary>
    [HttpPost("remedios/{remedioId:long}/acabou")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "tirou um remédio da lista")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Acabou(Guid fazendaId, long remedioId, CancellationToken cancelamento) =>
        Responder(new RemedioAcabouCommand(remedioId), cancelamento);
}
