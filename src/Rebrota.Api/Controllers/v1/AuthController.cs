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
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// Entrar, renovar a sessão, sair e trocar a senha. O token de renovação vai no corpo (app nativo) e também no cookie
/// HttpOnly (<see cref="CookieRenovacao"/>, front web); renovar e sair aceitam qualquer um dos dois.
/// </summary>
[Route("api/v1/auth")]
public sealed class AuthController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>Entrar com login (celular ou e-mail) e senha. 401: não confere ou bloqueado; 403: acesso em análise ou recusado.</summary>
    [HttpPost("entrar")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<SessaoDto>>> Entrar([FromBody] EntrarRequest corpo, CancellationToken cancelamento) =>
        ResponderSessao(new EntrarCommand(corpo.Login, corpo.Senha), corpo.Lembrar ?? true, apagarSeRecusar: false, cancelamento);

    /// <summary>Troca o token de renovação por uma sessão nova (o de renovação também muda). 401: entre de novo.</summary>
    [HttpPost("renovar")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<SessaoDto>>> Renovar([FromBody] TokenRenovacaoRequest corpo, CancellationToken cancelamento)
    {
        var (doCookie, lembrar) = CookieRenovacao.Ler(Request);
        var token = string.IsNullOrWhiteSpace(corpo.TokenRenovacao) ? doCookie : corpo.TokenRenovacao;
        return ResponderSessao(new RenovarSessaoCommand(token), lembrar, apagarSeRecusar: token == doCookie, cancelamento);
    }

    /// <summary>Sair neste aparelho.</summary>
    [HttpPost("sair")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<bool>>> Sair([FromBody] TokenRenovacaoRequest corpo, CancellationToken cancelamento)
    {
        var token = string.IsNullOrWhiteSpace(corpo.TokenRenovacao) ? CookieRenovacao.Ler(Request).Token : corpo.TokenRenovacao;
        CookieRenovacao.Apagar(Response);
        return Responder(new SairCommand(token), cancelamento);
    }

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
        ResponderSessao(new TrocarSenhaCommand(corpo.Atual, corpo.Nova, corpo.Confirmacao), CookieRenovacao.Ler(Request).Lembrar,
            apagarSeRecusar: false, cancelamento);

    /// <summary>
    /// Responde a sessão e grava o token de renovação novo no cookie. Renovação recusada com o token do cookie: o cookie
    /// sai (não adianta mandar de novo).
    /// </summary>
    private async Task<ActionResult<BaseResult<SessaoDto>>> ResponderSessao(IRequest<BaseResult<SessaoDto>> pedido, bool lembrar,
        bool apagarSeRecusar, CancellationToken cancelamento)
    {
        var resposta = await Responder(pedido, cancelamento);
        if (resposta.Result is OkObjectResult { Value: BaseResult<SessaoDto> { Data: { } sessao } })
            CookieRenovacao.Gravar(Response, sessao.TokenRenovacao, sessao.RenovacaoExpiraEm, lembrar);
        else if (apagarSeRecusar)
            CookieRenovacao.Apagar(Response);
        return resposta;
    }
}
