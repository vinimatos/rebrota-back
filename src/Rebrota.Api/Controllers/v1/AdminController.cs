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
/// A área técnica (porta de <c>Pages/Admin</c>): fazendas, acessos e o job do satélite. Só o administrador (e o suporte),
/// pela política <see cref="AutenticacaoConfig.PoliticaAdmin"/>; os outros recebem 403.
/// </summary>
[Route("api/v1/admin")]
[Authorize(Policy = AutenticacaoConfig.PoliticaAdmin)]
public sealed class AdminController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>As fazendas, os donos para o cadastro, as divisões esperando a conferência e as tentativas de cerca dos últimos 30 dias.</summary>
    [HttpGet("fazendas")]
    public Task<ActionResult<BaseResult<FazendasDaAdminDto>>> Fazendas(CancellationToken cancelamento) =>
        Responder(new FazendasDaAdminQuery(), cancelamento);

    /// <summary>Nova fazenda (o KML vem depois). O aviso leva à fazenda.</summary>
    [HttpPost("fazendas")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CriarFazenda([FromBody] CriarFazendaNaAdminRequest corpo, CancellationToken cancelamento) =>
        Responder(new CriarFazendaNaAdminCommand(corpo.Nome, corpo.Municipio, corpo.Uf, corpo.DonoId, corpo.Tarefas), cancelamento);

    /// <summary>Nova fazenda pelo número do CAR, já conferida. CAR já cadastrado, cancelado, fora do ar ou que entra numa vizinha: 409.</summary>
    [HttpPost("fazendas/pelo-car")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CriarFazendaPeloCar([FromBody] CriarFazendaPeloCarNaAdminRequest corpo, CancellationToken cancelamento) =>
        Responder(new CriarFazendaPeloCarNaAdminCommand(corpo.Numero, corpo.Nome, corpo.DonoId), cancelamento);

    /// <summary>Os pedidos de acesso e os acessos, com as fazendas de cada um.</summary>
    [HttpGet("usuarios")]
    public Task<ActionResult<BaseResult<AcessosDaAdminDto>>> Usuarios(CancellationToken cancelamento) =>
        Responder(new AcessosDaAdminQuery(), cancelamento);

    /// <summary>Novo acesso com senha temporária. Login já usado: campo <c>login</c>.</summary>
    [HttpPost("usuarios")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CriarAcesso([FromBody] CriarAcessoRequest corpo, CancellationToken cancelamento) =>
        Responder(new CriarAcessoCommand(corpo.Nome, corpo.Login, corpo.Perfil, corpo.Senha), cancelamento);

    /// <summary>Redefinir a senha (troca no próximo acesso).</summary>
    [HttpPut("usuarios/{usuarioId:guid}/senha")]
    public Task<ActionResult<BaseResult<AvisoDto>>> RedefinirSenha(Guid usuarioId, [FromBody] RedefinirSenhaRequest corpo, CancellationToken cancelamento) =>
        Responder(new RedefinirSenhaCommand(usuarioId, corpo.Senha), cancelamento);

    /// <summary>Trocar o perfil. O próprio: 409; o mesmo perfil: <c>jaRegistrado</c>.</summary>
    [HttpPut("usuarios/{usuarioId:guid}/perfil")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TrocarPerfil(Guid usuarioId, [FromBody] TrocarPerfilRequest corpo, CancellationToken cancelamento) =>
        Responder(new TrocarPerfilCommand(usuarioId, corpo.Perfil), cancelamento);

    /// <summary>Aprovar ou recusar um pedido de acesso. Já decidido: <c>jaRegistrado</c>.</summary>
    [HttpPost("usuarios/{usuarioId:guid}/decisao")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Decidir(Guid usuarioId, [FromBody] DecidirAcessoRequest corpo, CancellationToken cancelamento) =>
        Responder(new DecidirAcessoCommand(usuarioId, corpo.Aprovar), cancelamento);

    /// <summary>Desativar ou reativar um acesso. O próprio: 409.</summary>
    [HttpPut("usuarios/{usuarioId:guid}/ativo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Ativar(Guid usuarioId, [FromBody] AtivarAcessoRequest corpo, CancellationToken cancelamento) =>
        Responder(new AtivarAcessoCommand(usuarioId, corpo.Ativo), cancelamento);

    /// <summary>As execuções do job do satélite, 50 por página.</summary>
    [HttpGet("processamentos")]
    public Task<ActionResult<BaseResult<ProcessamentosDto>>> Processamentos([FromQuery] int pagina, CancellationToken cancelamento) =>
        Responder(new ProcessamentosQuery(pagina), cancelamento);

    /// <summary>"Processar agora": grava um pedido na fila do job. Já há um: <c>jaRegistrado</c>; job fora do servidor: 409.</summary>
    [HttpPost("processamentos")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Processar(CancellationToken cancelamento) =>
        Responder(new PedirProcessamentoCommand(), cancelamento);
}
