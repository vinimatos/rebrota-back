using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Troca da própria senha (obrigatória no primeiro acesso com a senha temporária). A troca muda o carimbo: os tokens dos
/// outros aparelhos caem, e este recebe uma sessão nova.
/// </summary>
public sealed class TrocarSenhaCommandHandler(RepositorioUsuarios usuarios, SessoesDaConta sessoes, IUsuarioAtual atual)
    : IRequestHandler<TrocarSenhaCommand, BaseResult<SessaoDto>>
{
    public async Task<BaseResult<SessaoDto>> Handle(TrocarSenhaCommand request, CancellationToken cancellationToken)
    {
        if (await usuarios.ObterAsync(atual.Id, cancellationToken) is not { } usuario)
            return BaseResult<SessaoDto>.CreateFailure("Entre de novo.", TipoErro.NaoAutenticado);

        var erros = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(request.Atual) || !Senhas.Confere(usuario, request.Atual))
            erros["atual"] = "Essa não é a senha que você usou para entrar. Confira e digite de novo.";
        if (RegrasUsuario.ValidarSenha(request.Nova) is { } problema)
            erros["nova"] = problema;
        else if (request.Nova == request.Atual)
            erros["nova"] = "Escolha uma senha diferente da de agora.";
        if (request.Confirmacao != request.Nova)
            erros["confirmacao"] = "As duas senhas novas não estão iguais. Digite de novo.";
        if (erros.Count > 0) return BaseResult<SessaoDto>.CreateFailure(erros);

        await usuarios.TrocarSenhaAsync(usuario.Id, Senhas.GerarHash(request.Nova!), trocarNoProximoAcesso: false, cancellationToken);
        var renovado = (await usuarios.ObterAsync(usuario.Id, cancellationToken))!;
        return BaseResult<SessaoDto>.CreateSuccess(await sessoes.AbrirAsync(renovado, atual.Ip, atual.Aparelho, cancellationToken), "Senha trocada.");
    }
}
