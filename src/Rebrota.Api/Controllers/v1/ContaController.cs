using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>Minha conta (porta de <c>Conta/Index</c> e <c>Conta/Termo</c>): as preferências e o termo de uso. A troca de senha fica em <c>auth/senha</c>.</summary>
[Route("api/v1/conta")]
public sealed class ContaController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>As preferências de quem entrou: tema escuro, avisos do app e o que cria.</summary>
    [HttpGet]
    public Task<ActionResult<BaseResult<PreferenciasDto>>> Preferencias(CancellationToken cancelamento) => Responder(new PreferenciasQuery(), cancelamento);

    /// <summary>Salvar as preferências (valem em todos os aparelhos).</summary>
    [HttpPut("preferencias")]
    public Task<ActionResult<BaseResult<AvisoDto>>> SalvarPreferencias([FromBody] SalvarPreferenciasRequest corpo, CancellationToken cancelamento) =>
        Responder(new SalvarPreferenciasCommand(corpo.TemaEscuro, corpo.Notificacoes, corpo.Cria), cancelamento);

    /// <summary>O termo de uso em vigor (versão e link) e se já aceitou. Sem termo configurado: 404.</summary>
    [HttpGet("termo")]
    [LiberadoSemTermo]
    public Task<ActionResult<BaseResult<TermoDto>>> Termo(CancellationToken cancelamento) => Responder(new TermoQuery(), cancelamento);

    /// <summary>"Li e aceito", com a versão lida. O termo mudou: 409. Até aceitar, as outras rotas respondem 403.</summary>
    [HttpPost("termo")]
    [LiberadoSemTermo]
    public Task<ActionResult<BaseResult<AvisoDto>>> AceitarTermo([FromBody] AceitarTermoRequest corpo, CancellationToken cancelamento) =>
        Responder(new AceitarTermoCommand(corpo.Versao), cancelamento);
}
