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

/// <summary>A equipe, os dados da fazenda (LGPD) e os primeiros passos.</summary>
[Route("api/v1/fazendas/{fazendaId:guid}")]
public sealed class EquipeController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>Quem mais usa a fazenda. Só o dono e o suporte (os outros recebem 404).</summary>
    [HttpGet("equipe")]
    [AcessoFazenda(UsoDaFazenda.SoDono)]
    public Task<ActionResult<BaseResult<EquipeDto>>> Equipe(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new EquipeQuery(), cancelamento);

    /// <summary>Põe uma pessoa na equipe (gerente ou vaqueiro). Sem acesso ao Rebrota, a resposta traz a senha temporária uma vez.</summary>
    [HttpPost("equipe")]
    [AcessoFazenda(UsoDaFazenda.SoDono, Trilha = "pôs uma pessoa na equipe")]
    public Task<ActionResult<BaseResult<MembroNovoDto>>> Adicionar(Guid fazendaId, [FromBody] MembroRequest corpo, CancellationToken cancelamento) =>
        Responder(new AdicionarNaEquipeCommand(corpo.Nome, corpo.Login, corpo.Papel), cancelamento);

    /// <summary>Tira a pessoa da equipe.</summary>
    [HttpDelete("equipe/{membroId:long}")]
    [AcessoFazenda(UsoDaFazenda.SoDono, Trilha = "tirou uma pessoa da equipe")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Remover(Guid fazendaId, long membroId, CancellationToken cancelamento) =>
        Responder(new RemoverDaEquipeCommand(membroId), cancelamento);

    /// <summary>Os dados da fazenda num arquivo JSON (o dono guarda ou leva para outro sistema).</summary>
    [HttpGet("dados")]
    [AcessoFazenda(UsoDaFazenda.SoDono)]
    public async Task<IActionResult> Dados(Guid fazendaId, [FromServices] Infrastructure.Relogio relogio, CancellationToken cancelamento)
    {
        var resultado = await Mediator.Send(new DadosDaFazendaQuery(), cancelamento);
        return File(System.Text.Encoding.UTF8.GetBytes(resultado.Data ?? "{}"), "application/json", $"rebrota-dados-{relogio.Hoje:yyyy-MM-dd}.json");
    }

    /// <summary>Os primeiros passos: o dono, o gerente e o suporte (o vaqueiro e o administrador comum, 404).</summary>
    [HttpGet("primeiros-passos")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, SemVaqueiro = true)]
    public Task<ActionResult<BaseResult<PrimeirosPassosCompletoDto>>> PrimeirosPassos(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new PrimeirosPassosQuery(), cancelamento);

    /// <summary>Confirma que os pastos do mapa estão certos.</summary>
    [HttpPost("primeiros-passos/pastos/confirmar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "confirmou os pastos nos primeiros passos")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ConfirmarPastos(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new ConfirmarPastosCommand(), cancelamento);

    /// <summary>"Não uso isso" num passo (o código do passo: "pesagem", "leite"...).</summary>
    [HttpPost("primeiros-passos/{passo}/nao-uso")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "marcou \"não uso isso\" num primeiro passo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> NaoUso(Guid fazendaId, string passo, CancellationToken cancelamento) =>
        Responder(new MarcarPassoCommand(passo, MarcaDoPasso.NaoUso), cancelamento);

    /// <summary>"Fazer depois" no passo que falta.</summary>
    [HttpPost("primeiros-passos/{passo}/depois")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "deixou um primeiro passo para depois")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Depois(Guid fazendaId, string passo, CancellationToken cancelamento) =>
        Responder(new MarcarPassoCommand(passo, MarcaDoPasso.Depois), cancelamento);

    /// <summary>Volta a mostrar um passo marcado como "não uso" ou "depois".</summary>
    [HttpPost("primeiros-passos/{passo}/voltar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "voltou a mostrar um primeiro passo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Voltar(Guid fazendaId, string passo, CancellationToken cancelamento) =>
        Responder(new MarcarPassoCommand(passo, MarcaDoPasso.Voltar), cancelamento);
}
