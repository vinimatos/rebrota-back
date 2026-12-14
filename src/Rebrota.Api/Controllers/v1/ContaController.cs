using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>Minha conta (porta de <c>Conta/Index</c>, <c>Conta/Criacao</c> e <c>Conta/Termo</c>): as preferências e o termo de uso. A troca de senha fica em <c>auth/senha</c>.</summary>
[Route("api/v1/conta")]
public sealed class ContaController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>As preferências de quem entrou: avisos do app e o que cria. O tema escuro fica no aparelho (front).</summary>
    [HttpGet]
    public Task<ActionResult<BaseResult<PreferenciasDto>>> Preferencias(CancellationToken cancelamento) => Responder(new PreferenciasQuery(), cancelamento);

    /// <summary>Salvar as preferências (valem em todos os aparelhos).</summary>
    [HttpPut("preferencias")]
    public Task<ActionResult<BaseResult<AvisoDto>>> SalvarPreferencias([FromBody] SalvarPreferenciasRequest corpo, CancellationToken cancelamento) =>
        Responder(new SalvarPreferenciasCommand(corpo.Notificacoes, corpo.Cria), cancelamento);

    /// <summary>
    /// Trocar o e-mail da conta (vazio: tirar), com a senha atual. O novo recebe o código no próximo acesso e o antigo,
    /// um aviso. Erros nos campos <c>email</c> (inválido ou de outra conta) e <c>senha</c>.
    /// </summary>
    [HttpPut("email")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TrocarEmail([FromBody] TrocarEmailRequest corpo, CancellationToken cancelamento) =>
        Responder(new TrocarEmailCommand(corpo.Email, corpo.Senha), cancelamento);

    /// <summary>
    /// "O que você cria?", para o produtor que entrou com <c>perguntarCria</c> (conta de antes da pergunta): as frases da
    /// tela e as criações para marcar.
    /// </summary>
    [HttpGet("criacao")]
    public Task<ActionResult<BaseResult<PerguntaCriaDto>>> PerguntaCria(CancellationToken cancelamento) => Responder(new PerguntaCriaQuery(), cancelamento);

    /// <summary>A resposta (pelo menos uma criação: senão, erro no campo <c>cria</c>). "Responder depois" não chama nada.</summary>
    [HttpPost("criacao")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ResponderCria([FromBody] ResponderCriaRequest corpo, CancellationToken cancelamento) =>
        Responder(new ResponderCriaCommand(corpo.Cria), cancelamento);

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
