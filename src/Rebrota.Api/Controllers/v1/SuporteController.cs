using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Configurations;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// O painel de suporte (porta de <c>Pages/Suporte</c>): só o responsável pela ferramenta, marcado no banco, pela política
/// <see cref="AutenticacaoConfig.PoliticaSuporte"/> (os outros: 403). Cada ação de socorro vai para a trilha do suporte.
/// </summary>
[Route("api/v1/suporte")]
[Authorize(Policy = AutenticacaoConfig.PoliticaSuporte)]
public sealed class SuporteController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>O panorama do sistema, os acessos (quem precisa de ajuda primeiro) e os logins digitados que não existem.</summary>
    [HttpGet]
    public Task<ActionResult<BaseResult<PainelDoSuporteDto>>> Painel(CancellationToken cancelamento) => Responder(new PainelDoSuporteQuery(), cancelamento);

    /// <summary>Criar um acesso de qualquer perfil (inclusive administrador). A senha temporária vem só nesta resposta.</summary>
    [HttpPost("usuarios")]
    public Task<ActionResult<BaseResult<SenhaTemporariaDto>>> CriarAcesso([FromBody] CriarAcessoPeloSuporteRequest corpo, CancellationToken cancelamento) =>
        Responder(new CriarAcessoPeloSuporteCommand(corpo.Nome, corpo.Login, corpo.Perfil), cancelamento);

    /// <summary>Um acesso: situação, as últimas 30 entradas, as fazendas que usa e as em que ainda pode entrar na equipe.</summary>
    [HttpGet("usuarios/{id:guid}")]
    public Task<ActionResult<BaseResult<AcessoDoSuporteDto>>> Acesso(Guid id, CancellationToken cancelamento) =>
        Responder(new AcessoDoSuporteQuery(id), cancelamento);

    /// <summary>Desbloquear (vale também para o próprio acesso).</summary>
    [HttpPost("usuarios/{id:guid}/desbloquear")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Desbloquear(Guid id, CancellationToken cancelamento) =>
        Responder(new DesbloquearAcessoCommand(id), cancelamento);

    /// <summary>Gerar senha temporária (vem só nesta resposta). O próprio: 409.</summary>
    [HttpPost("usuarios/{id:guid}/senha")]
    public Task<ActionResult<BaseResult<SenhaTemporariaDto>>> GerarSenha(Guid id, CancellationToken cancelamento) =>
        Responder(new GerarSenhaTemporariaCommand(id), cancelamento);

    /// <summary>Encerrar as sessões abertas em todos os aparelhos. O próprio: 409.</summary>
    [HttpPost("usuarios/{id:guid}/encerrar-sessoes")]
    public Task<ActionResult<BaseResult<AvisoDto>>> EncerrarSessoes(Guid id, CancellationToken cancelamento) =>
        Responder(new EncerrarSessoesCommand(id), cancelamento);

    /// <summary>Desativar ou reativar. O próprio: 409.</summary>
    [HttpPut("usuarios/{id:guid}/ativo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Ativar(Guid id, [FromBody] AtivarAcessoRequest corpo, CancellationToken cancelamento) =>
        Responder(new AtivarAcessoPeloSuporteCommand(id, corpo.Ativo), cancelamento);

    /// <summary>Mudar o perfil. O mesmo: <c>jaRegistrado</c>; o próprio: 409.</summary>
    [HttpPut("usuarios/{id:guid}/perfil")]
    public Task<ActionResult<BaseResult<AvisoDto>>> MudarPerfil(Guid id, [FromBody] TrocarPerfilRequest corpo, CancellationToken cancelamento) =>
        Responder(new MudarPerfilPeloSuporteCommand(id, corpo.Perfil), cancelamento);

    /// <summary>Pôr na equipe de uma fazenda (só acesso de produtor; os outros: 409). Já é da equipe: <c>jaRegistrado</c>.</summary>
    [HttpPost("usuarios/{id:guid}/equipe")]
    public Task<ActionResult<BaseResult<AvisoDto>>> EntrarNaEquipe(Guid id, [FromBody] EntrarNaEquipeRequest corpo, CancellationToken cancelamento) =>
        Responder(new EntrarNaEquipePeloSuporteCommand(id, corpo.FazendaId, corpo.Papel), cancelamento);

    /// <summary>Mudar o papel na equipe (gerente ↔ vaqueiro). Vínculo que não é deste acesso ou já acabou: 404.</summary>
    [HttpPut("usuarios/{id:guid}/equipe/{acessoId:long}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> MudarPapel(Guid id, long acessoId, [FromBody] MudarPapelRequest corpo, CancellationToken cancelamento) =>
        Responder(new MudarPapelPeloSuporteCommand(id, acessoId, corpo.Papel), cancelamento);

    /// <summary>Tirar da equipe: deixa de ver a fazenda; o que lançou fica, com a pessoa como autora.</summary>
    [HttpDelete("usuarios/{id:guid}/equipe/{acessoId:long}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TirarDaEquipe(Guid id, long acessoId, CancellationToken cancelamento) =>
        Responder(new TirarDaEquipePeloSuporteCommand(id, acessoId), cancelamento);

    /// <summary>Os convites do "Criar meu acesso" (os 200 mais novos), com a situação e quem já usou cada um.</summary>
    [HttpGet("convites")]
    public Task<ActionResult<BaseResult<ConvitesDoSuporteDto>>> Convites(CancellationToken cancelamento) =>
        Responder(new ConvitesDoSuporteQuery(), cancelamento);

    /// <summary>
    /// Gerar um código de convite: para quem (anotação), e-mail (opcional: só ele usa), dias de validade (padrão 30, até
    /// 365) e quantas contas cria (padrão 1, até 100). O código aparece só nesta resposta.
    /// </summary>
    [HttpPost("convites")]
    public Task<ActionResult<BaseResult<ConviteCriadoDto>>> CriarConvite([FromBody] CriarConviteRequest corpo, CancellationToken cancelamento) =>
        Responder(new CriarConviteCommand(corpo.Para, corpo.Email, corpo.Dias, corpo.Usos), cancelamento);

    /// <summary>
    /// Quantos convites o produtor e o administrador podem ter ao mesmo tempo, na tela "Convidar fazendeiros" (valendo ou
    /// já aceitos). Em branco: sem limite; 0: não convida. Erros nos campos <c>produtor</c> e <c>admin</c>.
    /// </summary>
    [HttpPut("convites/limites")]
    public Task<ActionResult<BaseResult<AvisoDto>>> LimitesDeConvite([FromBody] LimitesDeConviteRequest corpo, CancellationToken cancelamento) =>
        Responder(new SalvarLimitesDeConviteCommand(corpo.Produtor, corpo.Admin), cancelamento);

    /// <summary>
    /// A regra de convites de uma pessoa: <c>padrao</c> (o do perfil), <c>semLimite</c> ou <c>limite</c> com o número.
    /// Só produtor e administrador convidam (os outros: 409). A mesma: <c>jaRegistrado</c>.
    /// </summary>
    [HttpPut("usuarios/{id:guid}/convites")]
    public Task<ActionResult<BaseResult<AvisoDto>>> RegraDeConvites(Guid id, [FromBody] RegraDeConvitesRequest corpo, CancellationToken cancelamento) =>
        Responder(new GravarRegraDeConvitesCommand(id, corpo.Regra, corpo.Limite), cancelamento);

    /// <summary>Revogar o convite: ninguém mais cria conta com ele. Já revogado: <c>jaRegistrado</c>; não existe: 404.</summary>
    [HttpPost("convites/{id:long}/revogar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> RevogarConvite(long id, CancellationToken cancelamento) =>
        Responder(new RevogarConviteCommand(id), cancelamento);

    /// <summary>A trilha das ações do suporte (só inclusão), 50 por página.</summary>
    [HttpGet("historico")]
    public Task<ActionResult<BaseResult<TrilhaDoSuporteDto>>> Historico([FromQuery] int pagina, CancellationToken cancelamento) =>
        Responder(new TrilhaDoSuporteQuery(pagina), cancelamento);

    /// <summary>O andamento dos primeiros passos de cada fazenda: quem travou aparece primeiro.</summary>
    [HttpGet("primeiros-passos")]
    public Task<ActionResult<BaseResult<PrimeirosPassosDoSuporteDto>>> PrimeirosPassos(CancellationToken cancelamento) =>
        Responder(new PrimeirosPassosDoSuporteQuery(), cancelamento);
}
