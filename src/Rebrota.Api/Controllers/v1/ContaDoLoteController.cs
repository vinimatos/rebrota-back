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
/// O dinheiro do gado de corte: a compra e as metas do lote (para "Quanto o lote vai dar") e a calculadora "É uma boa
/// compra?". Telas de dinheiro: o vaqueiro não abre (404).
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}")]
public sealed class ContaDoLoteController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>
    /// A compra e as metas do lote. Na primeira vez, os números da calculadora vêm no endereço com ponto decimal
    /// (<c>valor</c>, <c>animais</c>, <c>peso</c>, <c>recria</c>, <c>venda</c>, <c>ganho</c>, <c>ganhoEngorda</c>, <c>suplemento</c>, <c>custo</c>).
    /// </summary>
    [HttpGet("lotes/{loteId:guid}/conta")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<ContaDoLoteFormDto>>> ParaConta(Guid fazendaId, Guid loteId, [FromQuery] string? valor, [FromQuery] string? animais,
        [FromQuery] string? peso, [FromQuery] string? recria, [FromQuery] string? venda, [FromQuery] string? ganho, [FromQuery] string? ganhoEngorda,
        [FromQuery] string? suplemento, [FromQuery] string? custo, CancellationToken cancelamento) =>
        Responder(new ContaDoLoteQuery(loteId, valor, animais, peso, recria, Request.Query.ContainsKey("recria"), venda, ganho, ganhoEngorda, suplemento,
            custo), cancelamento);

    /// <summary>Grava ou corrige a compra e as metas do lote.</summary>
    [HttpPost("lotes/{loteId:guid}/conta")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "lançou a compra e as metas de um lote")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Conta(Guid fazendaId, Guid loteId, [FromBody] ContaDoLoteRequest corpo, CancellationToken cancelamento) =>
        Responder(new SalvarContaDoLoteCommand(loteId, corpo.Valor, corpo.Animais, corpo.Peso, corpo.Data, corpo.MetaRecria, corpo.MetaVenda,
            corpo.GanhoRecria, corpo.GanhoEngorda, corpo.Suplemento, corpo.CustoMes, corpo.Envio, corpo.Versao), cancelamento);

    /// <summary>"É uma boa compra?": a conta antes de comprar o gado (não grava nada; os números como digitados).</summary>
    [HttpGet("gado/compra")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<CompraDto>>> Compra(Guid fazendaId, [FromQuery] string? categoria, [FromQuery] string? animais,
        [FromQuery] string? preco, [FromQuery] string? peso, [FromQuery] string? ganho, [FromQuery] string? venda, [FromQuery] string? recria,
        [FromQuery] string? ganhoEngorda, [FromQuery] string? suplemento, [FromQuery] string? custo, [FromQuery] string? arroba,
        CancellationToken cancelamento) =>
        Responder(new CompraQuery(categoria, animais, preco, peso, ganho, venda, recria, ganhoEngorda, suplemento, custo, arroba), cancelamento);
}
