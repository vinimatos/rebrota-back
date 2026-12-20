using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Renovação com rotação: o token de renovação vale uma vez. Qualquer recusa responde 401 com a mesma mensagem
/// (o app volta para a tela de entrar). O reuso de um token já usado encerra a entrada inteira e vai para o log.
/// </summary>
public sealed class RenovarSessaoCommandHandler(RepositorioSessoesApi sessoes, RepositorioUsuarios usuarios, ServicoTokens tokens,
    SessoesDaConta conta, IUsuarioAtual atual, Relogio relogio, ILogger<RenovarSessaoCommandHandler> logger)
    : IRequestHandler<RenovarSessaoCommand, BaseResult<SessaoDto>>
{
    public const string Mensagem = "A sessão terminou. Entre de novo.";

    public async Task<BaseResult<SessaoDto>> Handle(RenovarSessaoCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.TokenRenovacao)) return Recusa();

        var nova = tokens.EmitirRenovacao();
        var renovacao = await sessoes.RenovarAsync(ServicoTokens.Hash(request.TokenRenovacao), nova.Hash, relogio.Agora, nova.ExpiraEm,
            atual.Ip, atual.Aparelho, cancellationToken);
        if (renovacao.Desfecho == DesfechoRenovacao.Reusada) logger.RenovacaoReusada(renovacao.UsuarioId);
        if (renovacao is not { Desfecho: DesfechoRenovacao.Renovada, UsuarioId: { } id }) return Recusa();

        var usuario = await usuarios.ObterAsync(id, cancellationToken);
        return usuario is null ? Recusa() : BaseResult<SessaoDto>.CreateSuccess(await conta.MontarAsync(usuario, nova, cancellationToken), "Sessão renovada.");
    }

    private static BaseResult<SessaoDto> Recusa() => BaseResult<SessaoDto>.CreateFailure(Mensagem, TipoErro.NaoAutenticado);
}
