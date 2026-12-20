using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// O rebanho e o lote: a lista, cadastrar, a ficha, editar, encerrar, mudar de área, a pesagem e o que se apaga na
/// ficha. Dado do produtor (o administrador comum não vê); o que é dinheiro na ficha só vem para quem vê dinheiro. No
/// protótipo o lote era <c>/lote/{id}</c>; aqui fica sob a fazenda.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}")]
public sealed class GadoController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>"Rebanho": os lotes, os encerrados, o gráfico do peso e, para quem vê dinheiro, quanto o gado vai dar.</summary>
    [HttpGet("gado")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<RebanhoDto>>> Rebanho(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new RebanhoQuery(), cancelamento);

    /// <summary>
    /// As perguntas de um toque sobre a comida dos lotes (uma por lote no máximo): "O que o lote come no cocho hoje?", a
    /// troca para quando a comida de agora acabar e "Já passou?". <c>loteId</c>: só as do lote. Só leitura: nenhuma.
    /// </summary>
    [HttpGet("comida-dos-lotes/perguntas")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<PerguntasDaComidaDto>>> PerguntasDaComida(Guid fazendaId, [FromQuery] Guid? loteId,
        CancellationToken cancelamento) =>
        Responder(new PerguntasDaComidaQuery(loteId), cancelamento);

    /// <summary>
    /// "Cadastrar lote", uma pergunta por vez: manda as respostas que já tem (<c>nome</c>, <c>categoria</c>,
    /// <c>quantidade</c>) e recebe a próxima pergunta, ou a mesma com o erro. <c>para</c>: reabre uma pergunta já respondida.
    /// </summary>
    [HttpGet("gado/novo")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<NovoLoteDto>>> Novo(Guid fazendaId, [FromQuery] string? nome, [FromQuery] string? categoria,
        [FromQuery] string? quantidade, [FromQuery] int? para, CancellationToken cancelamento) =>
        Responder(new NovoLoteQuery(nome, categoria, quantidade, Request.Query.ContainsKey("nome"), Request.Query.ContainsKey("quantidade"), para),
            cancelamento);

    /// <summary>Cadastra o lote.</summary>
    [HttpPost("lotes")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "cadastrou um lote")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Cadastrar(Guid fazendaId, [FromBody] NovoLoteRequest corpo, CancellationToken cancelamento) =>
        Responder(new CadastrarLoteCommand(corpo.Nome, corpo.Categoria, corpo.Quantidade, corpo.Local, corpo.Peso, corpo.Finalidade, corpo.DaCalculadora),
            cancelamento);

    /// <summary>A ficha do lote (o encerrado também abre, só para consulta).</summary>
    [HttpGet("lotes/{loteId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<LoteDetalheDto>>> Lote(Guid fazendaId, Guid loteId, CancellationToken cancelamento) =>
        Responder(new LoteDetalheQuery(loteId), cancelamento);

    /// <summary>O que vem preenchido em "Editar lote".</summary>
    [HttpGet("lotes/{loteId:guid}/editar")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<EditarLoteDto>>> ParaEditar(Guid fazendaId, Guid loteId, CancellationToken cancelamento) =>
        Responder(new EditarLoteQuery(loteId), cancelamento);

    /// <summary>Edita o lote (cada mudança fica no histórico).</summary>
    [HttpPut("lotes/{loteId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "editou um lote")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Editar(Guid fazendaId, Guid loteId, [FromBody] EditarLoteRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new EditarLoteCommand(loteId, corpo.Nome, corpo.Categoria, corpo.Quantidade, corpo.Finalidade, corpo.MotivoQuantidade,
            corpo.QuantidadeMudouEm), cancelamento);

    /// <summary>Encerra o lote (sai da lista e das contas; nada é apagado).</summary>
    [HttpPost("lotes/{loteId:guid}/encerrar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "encerrou um lote")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Encerrar(Guid fazendaId, Guid loteId, [FromBody] EncerrarLoteRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new EncerrarLoteCommand(loteId, corpo.Motivo, corpo.Data), cancelamento);

    /// <summary>"Mudar de área": onde está, as áreas e os currais.</summary>
    [HttpGet("lotes/{loteId:guid}/mudar")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<MudarLoteDto>>> ParaMudar(Guid fazendaId, Guid loteId, CancellationToken cancelamento) =>
        Responder(new MudarLoteQuery(loteId), cancelamento);

    /// <summary>Muda o lote de área ou para um curral (o reenvio do celular não muda de novo).</summary>
    [HttpPost("lotes/{loteId:guid}/mudar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "mudou um lote de área")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Mudar(Guid fazendaId, Guid loteId, [FromBody] MudarLoteRequest corpo, CancellationToken cancelamento) =>
        Responder(new MudarLoteCommand(loteId, corpo.Local, corpo.Data, corpo.Envio), cancelamento);

    /// <summary>O que vem preenchido na pesagem (<c>corrigir</c>: a pesagem que vai ser corrigida).</summary>
    [HttpGet("lotes/{loteId:guid}/pesagem")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<PesagemDto>>> ParaPesar(Guid fazendaId, Guid loteId, [FromQuery] long? corrigir, CancellationToken cancelamento) =>
        Responder(new PesagemQuery(loteId, corrigir), cancelamento);

    /// <summary>Registra ou corrige uma pesagem.</summary>
    [HttpPost("lotes/{loteId:guid}/pesagens")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "registrou uma pesagem")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Pesar(Guid fazendaId, Guid loteId, [FromBody] PesagemRequest corpo, CancellationToken cancelamento) =>
        Responder(new RegistrarPesagemCommand(loteId, corpo.Data, corpo.Peso, corpo.Animais, corpo.Envio, corpo.Corrigir), cancelamento);

    /// <summary>Apaga a pesagem lançada por engano (fica guardada como anulada).</summary>
    [HttpDelete("lotes/{loteId:guid}/pesagens/{pesagemId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "apagou uma pesagem")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ApagarPesagem(Guid fazendaId, Guid loteId, long pesagemId, CancellationToken cancelamento) =>
        Responder(new ApagarPesagemCommand(loteId, pesagemId), cancelamento);

    /// <summary>Apaga a nota do corpo lançada por engano.</summary>
    [HttpDelete("lotes/{loteId:guid}/escores/{escoreId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "apagou uma nota do corpo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ApagarEscore(Guid fazendaId, Guid loteId, long escoreId, CancellationToken cancelamento) =>
        Responder(new ApagarEscoreCommand(loteId, escoreId), cancelamento);

    /// <summary>Apaga o que o lote come, lançado por engano.</summary>
    [HttpDelete("lotes/{loteId:guid}/comida/{suplementoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "apagou um registro do que o lote come")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ApagarComida(Guid fazendaId, Guid loteId, long suplementoId, CancellationToken cancelamento) =>
        Responder(new ApagarComidaCommand(loteId, suplementoId), cancelamento);

    /// <summary>"Parou de dar": encerra o registro do que o lote come no dia em que parou (sem corpo ou sem data, hoje).</summary>
    [HttpPost("lotes/{loteId:guid}/comida/{suplementoId:long}/parar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "parou um suplemento")]
    public Task<ActionResult<BaseResult<AvisoDto>>> PararComida(Guid fazendaId, Guid loteId, long suplementoId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] PararComidaRequest? corpo, CancellationToken cancelamento) =>
        Responder(new PararComidaCommand(loteId, suplementoId, corpo?.Data), cancelamento);
}
