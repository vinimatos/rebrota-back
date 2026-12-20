using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Configurations;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// O cadastro (porta de <c>Pages/Cadastro</c>): criar o acesso (sem login, só com código de convite) e o produtor cadastrar
/// a própria fazenda pelo número do CAR ou pela localização do celular.
/// </summary>
[Route("api/v1/cadastro")]
public sealed class CadastroController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>
    /// As criações para marcar em "Criar meu acesso" (código e nome), na ordem do protótipo. Sem login: quem chega ainda
    /// não tem conta.
    /// </summary>
    [HttpGet("criacoes")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<IReadOnlyList<CriacaoParaMarcarDto>>>> Criacoes(CancellationToken cancelamento) =>
        Responder(new CriacoesDoCadastroQuery(), cancelamento);

    /// <summary>
    /// Criar meu acesso, só com convite: o código, nome, e-mail, senha e o que cria. A conta nasce aprovada e a resposta
    /// é o aviso de "Acesso criado" com o login. 400 com <c>campos.convite</c>: código que não existe, já usado, vencido ou
    /// revogado (<c>campos.login</c> se o convite é para outro e-mail); 409 quando o mesmo aparelho tentou códigos ou
    /// criou contas demais na última hora.
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<AvisoDto>>> PedirAcesso([FromBody] PedirAcessoRequest corpo, CancellationToken cancelamento) =>
        Responder(new PedirAcessoCommand(corpo.Nome, corpo.Login, corpo.Senha, corpo.Confirmar, corpo.Cria, corpo.Convite), cancelamento);

    /// <summary>
    /// Conferir o código do convite antes de preencher o resto (não gasta o uso: o convite só é gasto ao criar a conta,
    /// que confere de novo). 400 com <c>campos.codigo</c> quando não serve; 409 com tentativas demais deste aparelho.
    /// </summary>
    [HttpPost("convite")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitConfig.PoliticaPublica)]
    public Task<ActionResult<BaseResult<ConviteDoCadastroDto>>> ConferirConvite([FromBody] ConferirConviteRequest corpo, CancellationToken cancelamento) =>
        Responder(new ConferirConviteCommand(corpo.Codigo), cancelamento);

    /// <summary>A tela de cadastrar a fazenda: quantas esperam a conferência e se chegou ao limite. Só o produtor.</summary>
    [HttpGet("fazenda")]
    public Task<ActionResult<BaseResult<CadastroDaFazendaDto>>> Fazenda(CancellationToken cancelamento) =>
        Responder(new CadastroDaFazendaQuery(), cancelamento);

    /// <summary>Buscar o imóvel pelo número do CAR: a prévia e o mapa, ou a recusa. Não grava nada.</summary>
    [HttpPost("fazenda/busca")]
    public Task<ActionResult<BaseResult<BuscaDoCarDto>>> Buscar([FromBody] BuscarCarRequest corpo, CancellationToken cancelamento) =>
        Responder(new BuscarCarCommand(corpo.Numero, corpo.Lat, corpo.Lon, corpo.Precisao, PeloGps: false), cancelamento);

    /// <summary>Achar o CAR pela localização do celular: a prévia (um só, com o produtor dentro) ou os CARs para escolher. O ponto não se grava.</summary>
    [HttpPost("fazenda/gps")]
    public Task<ActionResult<BaseResult<BuscaDoCarDto>>> Gps([FromBody] GpsRequest corpo, CancellationToken cancelamento) =>
        Responder(new BuscarCarCommand(null, corpo.Lat, corpo.Lon, corpo.Precisao, PeloGps: true), cancelamento);

    /// <summary>
    /// Cadastrar a fazenda pelo CAR (o desenho vem do SICAR de novo). Ela fica "a conferir" até o administrador conferir.
    /// 409: CAR já cadastrado, cancelado, entra numa vizinha ou o limite de fazendas a conferir.
    /// </summary>
    [HttpPost("fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Cadastrar([FromBody] CadastrarFazendaRequest corpo, CancellationToken cancelamento) =>
        Responder(new CadastrarFazendaPeloCarCommand(corpo.Numero, corpo.Nome), cancelamento);
}
