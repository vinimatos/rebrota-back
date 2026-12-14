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
/// Alimentação e estoque: a situação de cada produto, os lançamentos (compra, saída, contagem) com correção e exclusão
/// lógica, o estoque mínimo, a palma e a capineira no campo e as calculadoras (tela de dinheiro). Dado do produtor. No
/// protótipo eram <c>/fazenda/{id}/estoque</c> (+ <c>/compra</c>, <c>/saida</c>, <c>/contagem</c>, <c>/minimo</c>,
/// <c>/campo</c>, <c>/calculadoras</c>). O <c>{tipo}</c> é <c>compra</c>, <c>saida</c> ou <c>contagem</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/estoque")]
public sealed class EstoqueController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A situação e os lançamentos (<c>produto</c> "tipo|nome", <c>tipo</c>, <c>excluidos</c>, <c>ordem</c>=antigos, <c>pagina</c>).</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<EstoqueDto>>> Tela(Guid fazendaId, [FromQuery] string? produto, [FromQuery] string? tipo, [FromQuery] bool excluidos,
        [FromQuery] string? ordem, [FromQuery] int? pagina, CancellationToken cancelamento) =>
        Responder(new EstoqueQuery(produto, tipo, excluidos, ordem, pagina), cancelamento);

    /// <summary>"Receber também por e-mail" os avisos do estoque (a pessoa, para si).</summary>
    [HttpPost("avisos/email")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "pediu os avisos do estoque por e-mail")]
    public Task<ActionResult<BaseResult<AvisoDto>>> PedirAvisosPorEmail(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new PedirAvisosDoEstoqueCommand(), cancelamento);

    /// <summary>"Parar os e-mails" (no sino, os avisos continuam).</summary>
    [HttpDelete("avisos/email")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "parou os avisos do estoque por e-mail")]
    public Task<ActionResult<BaseResult<AvisoDto>>> PararAvisosPorEmail(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new PararAvisosDoEstoqueCommand(), cancelamento);

    /// <summary>Um lançamento novo (<c>produto</c>; compra do simulador: <c>tipoProduto</c>, <c>nome</c>, <c>kg</c>, <c>valor</c> com ponto).</summary>
    [HttpGet("movimentos/{tipo}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<MovimentoEstoqueDto>>> Novo(Guid fazendaId, TipoMovimento tipo, [FromQuery] string? produto,
        [FromQuery] TipoSuplemento? tipoProduto, [FromQuery] string? nome, [FromQuery] string? kg, [FromQuery] string? valor, CancellationToken cancelamento) =>
        Responder(new MovimentoEstoqueQuery(tipo, null, produto, tipoProduto, nome, kg, valor), cancelamento);

    /// <summary>Um lançamento aberto para corrigir (excluído: só consulta), com o rastro.</summary>
    [HttpGet("movimentos/{tipo}/{movimentoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<MovimentoEstoqueDto>>> Movimento(Guid fazendaId, TipoMovimento tipo, long movimentoId, CancellationToken cancelamento) =>
        Responder(new MovimentoEstoqueQuery(tipo, movimentoId, null, null, null, null, null), cancelamento);

    /// <summary>Lança uma compra, saída ou contagem (o reenvio do celular não grava de novo).</summary>
    [HttpPost("movimentos/{tipo}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "lançou ou corrigiu um lançamento do estoque de ração")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Lancar(Guid fazendaId, TipoMovimento tipo, [FromBody] MovimentoEstoqueRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new MovimentoEstoqueCommand(tipo, null, corpo.TipoProduto, corpo.Nome, corpo.Produto, corpo.Kg, corpo.Valor, corpo.Motivo, corpo.Descricao,
            corpo.Data, corpo.Envio, null, corpo.Sacos, corpo.KgSaco, corpo.VenceEm), cancelamento);

    /// <summary>Corrige o lançamento no lugar (409 se outra pessoa corrigiu antes).</summary>
    [HttpPut("movimentos/{tipo}/{movimentoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "lançou ou corrigiu um lançamento do estoque de ração")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Corrigir(Guid fazendaId, TipoMovimento tipo, long movimentoId, [FromBody] MovimentoEstoqueRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new MovimentoEstoqueCommand(tipo, movimentoId, corpo.TipoProduto, corpo.Nome, corpo.Produto, corpo.Kg, corpo.Valor, corpo.Motivo,
            corpo.Descricao, corpo.Data, null, corpo.Versao, corpo.Sacos, corpo.KgSaco, corpo.VenceEm), cancelamento);

    /// <summary>Exclui o lançamento (sai da conta, fica guardado).</summary>
    [HttpDelete("movimentos/{tipo}/{movimentoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "excluiu um lançamento do estoque de ração")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Excluir(Guid fazendaId, TipoMovimento tipo, long movimentoId, CancellationToken cancelamento) =>
        Responder(new ExcluirMovimentoEstoqueCommand(tipo, movimentoId), cancelamento);

    /// <summary>O estoque mínimo de cada produto (<c>produto</c>: o que vem primeiro).</summary>
    [HttpGet("minimo")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<MinimoEstoqueDto>>> Minimo(Guid fazendaId, [FromQuery] string? produto, CancellationToken cancelamento) =>
        Responder(new MinimoEstoqueQuery(produto), cancelamento);

    /// <summary>Define ou muda o estoque mínimo de um produto.</summary>
    [HttpPut("minimo")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "definiu um estoque mínimo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> DefinirMinimo(Guid fazendaId, [FromBody] MinimoRequest corpo, CancellationToken cancelamento) =>
        Responder(new DefinirMinimoCommand(corpo.Produto, corpo.Kg), cancelamento);

    /// <summary>Tira o estoque mínimo de um produto.</summary>
    [HttpPost("minimo/tirar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "tirou um estoque mínimo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TirarMinimo(Guid fazendaId, [FromBody] MinimoRequest corpo, CancellationToken cancelamento) =>
        Responder(new TirarMinimoCommand(corpo.Produto), cancelamento);

    /// <summary>Palma e capineira no campo.</summary>
    [HttpGet("campo")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<CampoDto>>> Campo(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new CampoQuery(), cancelamento);

    /// <summary>Guarda uma reserva no campo (já conta na autonomia).</summary>
    [HttpPost("campo")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "guardou uma reserva de palma ou capineira no campo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> NovaReserva(Guid fazendaId, [FromBody] ReservaRequest corpo, CancellationToken cancelamento) =>
        Responder(new NovaReservaCommand(corpo.Tipo, corpo.Nome, corpo.Area, corpo.Toneladas, corpo.Envio), cancelamento);

    /// <summary>Registra um corte: sai do campo e entra no estoque (o reenvio do celular não lança de novo).</summary>
    [HttpPost("campo/{reservaId:long}/corte")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "registrou um corte de palma ou capineira")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Cortar(Guid fazendaId, long reservaId, [FromBody] CorteRequest corpo, CancellationToken cancelamento) =>
        Responder(new CortarReservaCommand(reservaId, corpo.Kg, corpo.Data, corpo.Envio), cancelamento);

    /// <summary>Nova estimativa do que tem no campo.</summary>
    [HttpPut("campo/{reservaId:long}/estimativa")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "atualizou a estimativa de uma reserva no campo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Estimar(Guid fazendaId, long reservaId, [FromBody] EstimativaRequest corpo, CancellationToken cancelamento) =>
        Responder(new EstimarReservaCommand(reservaId, corpo.Toneladas), cancelamento);

    /// <summary>Tira a reserva da lista (o já cortado continua no estoque).</summary>
    [HttpPost("campo/{reservaId:long}/tirar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "tirou uma reserva no campo da lista")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TirarReserva(Guid fazendaId, long reservaId, CancellationToken cancelamento) =>
        Responder(new TirarReservaCommand(reservaId), cancelamento);

    /// <summary>As calculadoras de comida (nada é gravado; os números como digitados).</summary>
    [HttpGet("calculadoras")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<CalculadorasDto>>> Calculadoras(Guid fazendaId, [FromQuery] CalculadorasQuery numeros, CancellationToken cancelamento) =>
        Responder(numeros, cancelamento);
}
