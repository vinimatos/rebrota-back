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
/// Entrar (com a etapa do código por e-mail), renovar a sessão, sair e trocar a senha. O token de renovação vai no corpo
/// (app nativo) e também no cookie HttpOnly (<see cref="CookieRenovacao"/>, front web); renovar e sair aceitam qualquer
/// um dos dois. O do aparelho lembrado também (<see cref="CookieAparelho"/>).
/// </summary>
[Route("api/v1/auth")]
public sealed class AuthController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>
    /// Entrar com login (celular ou e-mail) e senha. Devolve a sessão ou, para quem tem e-mail (fora de um aparelho
    /// lembrado), a etapa do código (<c>verificacao</c>): o código foi para o e-mail e a entrada termina em
    /// <c>/auth/verificar</c>. 401: não confere ou bloqueado; 403: acesso em análise ou recusado.
    /// </summary>
    [HttpPost("entrar")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<EntradaDto>>> Entrar([FromBody] EntrarRequest corpo, CancellationToken cancelamento) =>
        ResponderEntrada(new EntrarCommand(corpo.Login, corpo.Senha, string.IsNullOrWhiteSpace(corpo.TokenAparelho)
            ? CookieAparelho.Ler(Request) : corpo.TokenAparelho), corpo.Lembrar ?? true, cancelamento);

    /// <summary>
    /// A etapa do código: confere o código e abre a sessão (com <c>lembrarAparelho</c>, o aparelho fica lembrado). 400:
    /// código errado, vencido ou esgotado (erro no campo <c>codigo</c>); 401: a etapa venceu ou a conta bloqueou (volte
    /// para a senha).
    /// </summary>
    [HttpPost("verificar")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<EntradaDto>>> Verificar([FromBody] VerificarRequest corpo, CancellationToken cancelamento) =>
        ResponderEntrada(new VerificarEntradaCommand(corpo.TokenVerificacao, corpo.Codigo, corpo.SemCodigo ?? false, corpo.LembrarAparelho ?? false),
            corpo.Lembrar ?? true, cancelamento);

    /// <summary>Mandar outro código (60 segundos depois do último; até 5 a cada 15 minutos). 401: a etapa venceu.</summary>
    [HttpPost("reenviar")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<VerificacaoDto>>> Reenviar([FromBody] ReenviarCodigoRequest corpo, CancellationToken cancelamento) =>
        Responder(new ReenviarCodigoCommand(corpo.TokenVerificacao), cancelamento);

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

    /// <summary>A entrada: com sessão, grava o cookie de renovação; com o aparelho lembrado, o cookie do aparelho.</summary>
    private async Task<ActionResult<BaseResult<EntradaDto>>> ResponderEntrada(IRequest<BaseResult<EntradaDto>> pedido, bool lembrar,
        CancellationToken cancelamento)
    {
        var resposta = await Responder(pedido, cancelamento);
        if (resposta.Result is OkObjectResult { Value: BaseResult<EntradaDto> { Data: { } entrada } })
        {
            if (entrada.Sessao is { } sessao) CookieRenovacao.Gravar(Response, sessao.TokenRenovacao, sessao.RenovacaoExpiraEm, lembrar);
            if (entrada is { TokenAparelho: { } aparelho, AparelhoExpiraEm: { } expira }) CookieAparelho.Gravar(Response, aparelho, expira);
        }
        return resposta;
    }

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
