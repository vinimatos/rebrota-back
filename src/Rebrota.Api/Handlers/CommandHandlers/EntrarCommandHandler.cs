using MediatR;
using Microsoft.AspNetCore.Identity;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// A entrada do protótipo (ServicoAcesso.EntrarAsync), sem cookie: confere a senha, conta as falhas (5 seguidas
/// bloqueiam por 15 minutos, com aviso por e-mail), só deixa entrar acesso aprovado e grava tudo no histórico de
/// acessos. A quem não sabe a senha, a resposta é sempre a mesma (não revela quem tem acesso nem se a conta está em
/// análise). Com a senha certa, quem tem e-mail passa pela etapa do código (<see cref="VerificacaoEmDuasEtapas"/>),
/// a não ser num aparelho lembrado.
/// </summary>
public sealed class EntrarCommandHandler(RepositorioUsuarios usuarios, SessoesDaConta sessoes, VerificacaoEmDuasEtapas verificacao,
    AvisosPorEmail avisos, IUsuarioAtual atual, Relogio relogio, Frases frases) : IRequestHandler<EntrarCommand, BaseResult<EntradaDto>>
{
    public async Task<BaseResult<EntradaDto>> Handle(EntrarCommand request, CancellationToken cancellationToken)
    {
        var textos = frases.Entrar;
        var login = RegrasUsuario.NormalizarLogin(request.Login);
        var erros = new Dictionary<string, string>();
        if (login is null) erros["login"] = textos.ErroLogin;
        if (string.IsNullOrEmpty(request.Senha)) erros["senha"] = textos.ErroSenha;
        if (erros.Count > 0) return BaseResult<EntradaDto>.CreateFailure(erros);

        var senha = request.Senha!;
        var agora = relogio.Agora;
        var usuario = await usuarios.ObterPorLoginAsync(login!, cancellationToken);
        if (usuario is null || !usuario.Ativo)
        {
            Senhas.ConferirDescartavel(senha);
            await RegistrarAsync(usuario is null ? ResultadoAcesso.LoginDesconhecido : ResultadoAcesso.UsuarioDesativado, usuario?.Id, login!);
            return Recusa(textos.Recusado);
        }
        if (RegrasUsuario.Bloqueado(usuario, agora))
        {
            await RegistrarAsync(ResultadoAcesso.TentouBloqueado, usuario.Id, login!);
            return Recusa(textos.Bloqueado);
        }

        var conferencia = Senhas.Conferir(usuario, senha);
        if (conferencia == PasswordVerificationResult.Failed)
        {
            var bloqueou = await usuarios.RegistrarFalhaAsync(usuario.Id, agora, cancellationToken);
            await RegistrarAsync(bloqueou ? ResultadoAcesso.Bloqueou : ResultadoAcesso.SenhaIncorreta, usuario.Id, login!);
            if (bloqueou) await avisos.BloqueioAsync(usuario, cancellationToken);
            return Recusa(bloqueou ? textos.Bloqueado : textos.Recusado);
        }

        // Só depois da senha certa: acesso por convite ainda em análise ou recusado
        if (usuario.Acesso != AcessoConta.Aprovado)
        {
            var recusado = usuario.Acesso == AcessoConta.Recusado;
            await RegistrarAsync(recusado ? ResultadoAcesso.AcessoRecusado : ResultadoAcesso.AcessoEmAnalise, usuario.Id, login!);
            return BaseResult<EntradaDto>.CreateFailure(recusado ? textos.NaoAprovado : textos.EmAnalise, TipoErro.Proibido);
        }

        var novoHash = conferencia == PasswordVerificationResult.SuccessRehashNeeded ? Senhas.GerarHash(senha) : null;

        // Segunda etapa: as falhas seguidas não zeram aqui (só com o código certo), senão a senha certa liberaria
        // tentar códigos sem fim
        if (verificacao.PedeCodigo(usuario)
            && !await verificacao.AparelhoConfiavelAsync(usuario, request.TokenAparelho, atual.Aparelho, cancellationToken))
        {
            if (novoHash is not null) await usuarios.RegravarSenhaAsync(usuario.Id, novoHash, cancellationToken);
            var etapa = await verificacao.IniciarAsync(usuario, atual.Ip, cancellationToken);
            return BaseResult<EntradaDto>.CreateSuccess(new EntradaDto(null, etapa), etapa.Mensagem);
        }

        await usuarios.RegistrarAcessoAsync(usuario.Id, novoHash, cancellationToken);
        await RegistrarAsync(ResultadoAcesso.Entrou, usuario.Id, login!);
        return BaseResult<EntradaDto>.CreateSuccess(
            new EntradaDto(await sessoes.AbrirAsync(usuario, atual.Ip, atual.Aparelho, cancellationToken), null), "Entrou.");
    }

    private static BaseResult<EntradaDto> Recusa(string mensagem) => BaseResult<EntradaDto>.CreateFailure(mensagem, TipoErro.NaoAutenticado);

    private Task RegistrarAsync(ResultadoAcesso resultado, Guid? usuarioId, string login) =>
        usuarios.RegistrarHistoricoAsync(resultado, usuarioId, login, atual.Ip, atual.Aparelho);
}
