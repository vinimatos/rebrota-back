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
/// O leite: o do dia de cada lote de leite (o vaqueiro lança; sem dinheiro) e o da fazenda, com as vendas (tela de
/// dinheiro). Lançamento corrige no lugar com a versão e exclui de forma lógica, com o rastro. No protótipo eram
/// <c>/lote/{id}/leite</c> e <c>/fazenda/{id}/leite</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}")]
public sealed class LeiteController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>O leite do dia do lote: o que vem preenchido e os últimos (<c>lancamento</c>: abre um para corrigir ou excluir). Só lote de leite.</summary>
    [HttpGet("lotes/{loteLeiteId:guid}/leite")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<LeiteDoLoteDto>>> DoLote(Guid fazendaId, Guid loteLeiteId, [FromQuery] long? lancamento, CancellationToken cancelamento) =>
        Responder(new LeiteDoLoteQuery(loteLeiteId, lancamento), cancelamento);

    /// <summary>Lança o leite do dia (um por lote e por dia; o reenvio do celular não grava de novo).</summary>
    [HttpPost("lotes/{loteLeiteId:guid}/leite")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "lançou o leite do dia")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Lancar(Guid fazendaId, Guid loteLeiteId, [FromBody] LeiteRequest corpo, CancellationToken cancelamento) =>
        Responder(new LeiteCommand(loteLeiteId, null, corpo.Data, corpo.Litros, corpo.Animais, corpo.Envio, null), cancelamento);

    /// <summary>Corrige o leite lançado (recusa com 409 se outra pessoa corrigiu depois da versão que abriu).</summary>
    [HttpPut("lotes/{loteLeiteId:guid}/leite/{lancamentoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "corrigiu um lançamento de leite")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Corrigir(Guid fazendaId, Guid loteLeiteId, long lancamentoId, [FromBody] LeiteRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new LeiteCommand(loteLeiteId, lancamentoId, corpo.Data, corpo.Litros, corpo.Animais, null, corpo.Versao), cancelamento);

    /// <summary>Exclui o leite lançado (sai das contas, fica guardado).</summary>
    [HttpDelete("lotes/{loteLeiteId:guid}/leite/{lancamentoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "excluiu um lançamento de leite")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Excluir(Guid fazendaId, Guid loteLeiteId, long lancamentoId, CancellationToken cancelamento) =>
        Responder(new ExcluirLeiteCommand(loteLeiteId, lancamentoId), cancelamento);

    /// <summary>O leite da fazenda: os lotes, o litro por dia, o preço do litro, o mês a mês, as vendas e as correções.</summary>
    [HttpGet("leite")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<VendasLeiteDto>>> DaFazenda(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new VendasLeiteQuery(), cancelamento);

    /// <summary>Nova venda do leite: hoje e o comprador da última.</summary>
    [HttpGet("leite/vendas/nova")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<VendaLeiteDto>>> ParaVender(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new VendaLeiteQuery(null), cancelamento);

    /// <summary>Uma venda do leite, preenchida para corrigir (excluída: só consulta), com o rastro.</summary>
    [HttpGet("leite/vendas/{vendaLeiteId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<VendaLeiteDto>>> Venda(Guid fazendaId, long vendaLeiteId, CancellationToken cancelamento) =>
        Responder(new VendaLeiteQuery(vendaLeiteId), cancelamento);

    /// <summary>Lança uma venda do leite (o reenvio do celular não grava de novo).</summary>
    [HttpPost("leite/vendas")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "lançou uma venda do leite")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Vender(Guid fazendaId, [FromBody] VendaLeiteRequest corpo, CancellationToken cancelamento) =>
        Responder(new VendaLeiteCommand(null, corpo.Data, corpo.Litros, corpo.Valor, corpo.Comprador, corpo.Envio, null), cancelamento);

    /// <summary>Corrige a venda do leite (409 se outra pessoa corrigiu antes).</summary>
    [HttpPut("leite/vendas/{vendaLeiteId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "corrigiu uma venda do leite")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirVenda(Guid fazendaId, long vendaLeiteId, [FromBody] VendaLeiteRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new VendaLeiteCommand(vendaLeiteId, corpo.Data, corpo.Litros, corpo.Valor, corpo.Comprador, null, corpo.Versao), cancelamento);

    /// <summary>Exclui a venda do leite (sai das contas, fica guardada).</summary>
    [HttpDelete("leite/vendas/{vendaLeiteId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "excluiu uma venda do leite")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirVenda(Guid fazendaId, long vendaLeiteId, CancellationToken cancelamento) =>
        Responder(new ExcluirVendaLeiteCommand(vendaLeiteId), cancelamento);
}
