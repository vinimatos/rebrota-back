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
/// O dinheiro do rebanho: "Vender, segurar ou confinar?", "O suplemento se paga?", vender animais e as vendas com a
/// margem. Telas de dinheiro: o vaqueiro não abre (404).
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}")]
public sealed class DinheiroDoGadoController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>"Vender, segurar ou confinar?" do lote (<c>plano</c>: a engorda planejada; <c>plano=</c> vazio: sem confinar).</summary>
    [HttpGet("lotes/{loteId:guid}/comparar")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<CompararDto>>> Comparar(Guid fazendaId, Guid loteId, [FromQuery] string? plano, CancellationToken cancelamento) =>
        Responder(new CompararQuery(loteId, Guid.TryParse(plano, out var p) ? p : null, Request.Query.ContainsKey("plano")), cancelamento);

    /// <summary>"O suplemento se paga?" (não grava nada; <c>lote</c> e <c>item</c>: aberta de um lote e do suplemento dele).</summary>
    [HttpGet("gado/suplemento")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<SuplementoQuePagaDto>>> Suplemento(Guid fazendaId, [FromQuery] Guid? lote, [FromQuery] long? item,
        [FromQuery] string? preco, [FromQuery] string? peso, [FromQuery] string? pct, [FromQuery] string? outra, [FromQuery] string? arroba,
        [FromQuery] string? com, [FromQuery] string? sal, CancellationToken cancelamento) =>
        Responder(new SuplementoQuePagaQuery(lote, item, preco, peso, pct, outra, arroba, com, sal), cancelamento);

    /// <summary>Vender animais do lote: o que vem preenchido (<c>animais</c> e <c>arroba</c>: do simulador).</summary>
    [HttpGet("lotes/{loteId:guid}/venda")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<VendaDto>>> ParaVender(Guid fazendaId, Guid loteId, [FromQuery] string? animais, [FromQuery] string? arroba,
        CancellationToken cancelamento) =>
        Responder(new VendaQuery(loteId, animais, arroba), cancelamento);

    /// <summary>Registra a venda (funciona sem sinal: o reenvio não grava de novo).</summary>
    [HttpPost("lotes/{loteId:guid}/vendas")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "registrou uma venda de gado")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Vender(Guid fazendaId, Guid loteId, [FromBody] VendaRequest corpo, CancellationToken cancelamento) =>
        Responder(new VendaCommand(loteId, corpo.Animais, corpo.Peso, corpo.PrecoArroba, corpo.Valor, corpo.Comprador, corpo.Data, corpo.Envio,
            corpo.SemAbate), cancelamento);

    /// <summary>Vender pelo brinco: os animais do lote com o último peso, os números de partida e o preço da região.</summary>
    [HttpGet("lotes/{loteId:guid}/venda/animais")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<VendaPorAnimalDto>>> ParaVenderPorAnimal(Guid fazendaId, Guid loteId, CancellationToken cancelamento) =>
        Responder(new VendaPorAnimalQuery(loteId), cancelamento);

    /// <summary>
    /// A conta da venda pelo brinco, sem gravar: um <c>peso</c> por animal marcado (repetido; vazio: sem peso) e o
    /// combinado como digitado. Os erros vêm dentro de <c>data.erros</c>.
    /// </summary>
    [HttpGet("lotes/{loteId:guid}/venda/animais/conta")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<ContaDaVendaDto>>> ContaDaVenda(Guid fazendaId, Guid loteId, [FromQuery(Name = "peso")] string[]? pesos,
        [FromQuery] string? forma, [FromQuery] string? preco, [FromQuery] string? rendimento, [FromQuery] string? funrural, [FromQuery] string? comissao,
        [FromQuery] string? frete, [FromQuery] string? parcelas, [FromQuery] DateOnly? primeira, [FromQuery] DateOnly? data,
        CancellationToken cancelamento) =>
        Responder(new ContaDaVendaQuery(loteId, pesos ?? [], forma, preco, rendimento, funrural, comissao, frete, parcelas, primeira, data), cancelamento);

    /// <summary>Fecha a venda pelo brinco: grava a venda, os brincos e a saída de cada um (o reenvio não grava de novo).</summary>
    [HttpPost("lotes/{loteId:guid}/vendas/animais")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "registrou uma venda de gado pelo brinco")]
    public Task<ActionResult<BaseResult<AvisoDto>>> VenderPorAnimal(Guid fazendaId, Guid loteId, [FromBody] VendaPorAnimalRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new VendaPorAnimalCommand(loteId, [.. (corpo.Animais ?? []).Select(a => new AnimalVendido(a.Id, a.Peso))], corpo.Forma, corpo.Preco,
            corpo.Rendimento, corpo.Funrural, corpo.Comissao, corpo.Frete, corpo.Parcelas, corpo.PrimeiraParcela, corpo.Comprador, corpo.Data, corpo.Envio,
            corpo.SemAbate), cancelamento);

    /// <summary>Vendas e margem: os preços recebidos e quanto cada lote rendeu.</summary>
    [HttpGet("gado/vendas")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<VendasDto>>> Vendas(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new VendasQuery(), cancelamento);
}
