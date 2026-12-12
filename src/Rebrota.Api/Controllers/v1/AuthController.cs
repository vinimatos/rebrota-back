using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Configurations;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>Entrar, renovar a sessão, sair e trocar a senha.</summary>
[Route("api/v1/auth")]
public sealed class AuthController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>Entrar com login (celular ou e-mail) e senha. 401: não confere ou bloqueado; 403: acesso em análise ou recusado.</summary>
    [HttpPost("entrar")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<SessaoDto>>> Entrar([FromBody] EntrarRequest corpo, CancellationToken cancelamento) =>
        Responder(new EntrarCommand(corpo.Login, corpo.Senha), cancelamento);

    /// <summary>Troca o token de renovação por uma sessão nova (o de renovação também muda). 401: entre de novo.</summary>
    [HttpPost("renovar")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<SessaoDto>>> Renovar([FromBody] TokenRenovacaoRequest corpo, CancellationToken cancelamento) =>
        Responder(new RenovarSessaoCommand(corpo.TokenRenovacao), cancelamento);

    /// <summary>Sair neste aparelho.</summary>
    [HttpPost("sair")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<bool>>> Sair([FromBody] TokenRenovacaoRequest corpo, CancellationToken cancelamento) =>
        Responder(new SairCommand(corpo.TokenRenovacao), cancelamento);

    /// <summary>Quem entrou.</summary>
    [HttpGet("eu")]
    [LiberadoComSenhaTemporaria]
    [LiberadoSemTermo]
    public Task<ActionResult<BaseResult<UsuarioDto>>> Eu(CancellationToken cancelamento) => Responder(new ObterEuQuery(), cancelamento);

    /// <summary>Trocar a própria senha. Devolve uma sessão nova (os outros aparelhos saem).</summary>
    [HttpPut("senha")]
    [LiberadoComSenhaTemporaria]
    [LiberadoSemTermo]
    public Task<ActionResult<BaseResult<SessaoDto>>> TrocarSenha([FromBody] TrocarSenhaRequest corpo, CancellationToken cancelamento) =>
        Responder(new TrocarSenhaCommand(corpo.Atual, corpo.Nova, corpo.Confirmacao), cancelamento);
}
