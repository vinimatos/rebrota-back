using MediatR;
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
/// A segunda etapa da entrada: conferir o código (ou entrar sem ele, com o e-mail ainda não confirmado) e mandar outro.
/// O código errado conta nas mesmas falhas da senha: 5 seguidas bloqueiam por 15 minutos, com aviso por e-mail.
/// </summary>
public sealed class VerificacaoCommandHandlers(RepositorioUsuarios usuarios, SessoesDaConta sessoes, VerificacaoEmDuasEtapas verificacao,
    AvisosPorEmail avisos, IUsuarioAtual atual, Relogio relogio, Frases frases) :
    IRequestHandler<VerificarEntradaCommand, BaseResult<EntradaDto>>,
    IRequestHandler<ReenviarCodigoCommand, BaseResult<VerificacaoDto>>
{
    public async Task<BaseResult<EntradaDto>> Handle(VerificarEntradaCommand request, CancellationToken cancellationToken)
    {
        var t = frases.Verificacao;
        var (usuario, recusa) = await QuemEstaNaEtapaAsync<EntradaDto>(request.TokenVerificacao, cancellationToken);
        if (usuario is null) return recusa!;

        // A verificação foi desligada (ou o e-mail saiu da conta) no meio do caminho: a senha já foi conferida
        if (!verificacao.PedeCodigo(usuario)) return await AbrirAsync(usuario, null, cancellationToken);

        if (request.SemCodigo)
            return usuario.EmailConfirmadoEm is null
                ? await AbrirAsync(usuario, null, cancellationToken)
                : Erros.Campo<EntradaDto>("codigo", t.CodigoErro);

        if (VerificacaoEmDuasEtapas.NormalizarCodigo(request.Codigo) is not { } codigo) return Erros.Campo<EntradaDto>("codigo", t.CodigoErro);

        var (desfecho, destino) = await verificacao.ConferirAsync(usuario, codigo, cancellationToken);
        switch (desfecho)
        {
            case DesfechoCodigo.Certo:
                if (destino is not null) await usuarios.ConfirmarEmailAsync(usuario.Id, destino, relogio.Agora, cancellationToken);
                var aparelho = request.LembrarAparelho
                    ? await verificacao.LembrarAparelhoAsync(usuario, atual.Ip, atual.Aparelho, cancellationToken)
                    : null;
                return await AbrirAsync(usuario, aparelho, cancellationToken);
            case DesfechoCodigo.SemCodigo:
                return Erros.Campo<EntradaDto>("codigo", t.CodigoVencido);
            default:
                var bloqueou = await usuarios.RegistrarFalhaAsync(usuario.Id, relogio.Agora, cancellationToken);
                await usuarios.RegistrarHistoricoAsync(bloqueou ? ResultadoAcesso.Bloqueou : ResultadoAcesso.SenhaIncorreta, usuario.Id, usuario.Login,
                    atual.Ip, atual.Aparelho);
                if (!bloqueou)
                    return Erros.Campo<EntradaDto>("codigo", desfecho == DesfechoCodigo.Esgotado ? t.CodigoEsgotado : t.CodigoIncorreto);
                await avisos.BloqueioAsync(usuario, cancellationToken);
                return BaseResult<EntradaDto>.CreateFailure(frases.Entrar.Bloqueado, TipoErro.NaoAutenticado);
        }
    }

    public async Task<BaseResult<VerificacaoDto>> Handle(ReenviarCodigoCommand request, CancellationToken cancellationToken)
    {
        var t = frases.Verificacao;
        var (usuario, recusa) = await QuemEstaNaEtapaAsync<VerificacaoDto>(request.TokenVerificacao, cancellationToken);
        if (usuario is null) return recusa!;
        if (!verificacao.PedeCodigo(usuario)) return BaseResult<VerificacaoDto>.CreateFailure(t.Venceu, TipoErro.NaoAutenticado);

        var (envio, segundos) = await verificacao.EnviarCodigoAsync(usuario, atual.Ip, cancellationToken);
        return envio switch
        {
            EnvioDoCodigo.Enviado => Sucesso(verificacao.Montar(usuario,
                Frases.Preencher(t.Reenviado, ("email", ModelosDeEmail.Mascarar(usuario.Email!))), segundos)),
            EnvioDoCodigo.Aguarde => BaseResult<VerificacaoDto>.CreateFailure(Frases.Preencher(t.Aguarde, ("segundos", segundos))),
            EnvioDoCodigo.Limite => BaseResult<VerificacaoDto>.CreateFailure(t.Limite),
            _ => BaseResult<VerificacaoDto>.CreateFailure(t.NaoSaiu),
        };

        static BaseResult<VerificacaoDto> Sucesso(VerificacaoDto dto) => BaseResult<VerificacaoDto>.CreateSuccess(dto, dto.Mensagem);
    }

    /// <summary>
    /// Quem está na etapa do código: o token vale, a pessoa segue ativa e aprovada, a senha não mudou desde então e a
    /// conta não está bloqueada. Senão, 401 (volta para a senha).
    /// </summary>
    private async Task<(Usuario? Usuario, BaseResult<T>? Recusa)> QuemEstaNaEtapaAsync<T>(string? token, CancellationToken cancelamento)
    {
        var venceu = BaseResult<T>.CreateFailure(frases.Verificacao.Venceu, TipoErro.NaoAutenticado);
        if (verificacao.LerToken(token) is not { } etapa) return (null, venceu);
        var usuario = await usuarios.ObterAsync(etapa.UsuarioId, cancelamento);
        if (usuario is null || !usuario.Ativo || usuario.Acesso != AcessoConta.Aprovado || usuario.Carimbo != etapa.Carimbo) return (null, venceu);
        if (RegrasUsuario.Bloqueado(usuario, relogio.Agora))
            return (null, BaseResult<T>.CreateFailure(frases.Entrar.Bloqueado, TipoErro.NaoAutenticado));
        return (usuario, null);
    }

    private async Task<BaseResult<EntradaDto>> AbrirAsync(Usuario usuario, (string Token, DateTimeOffset ExpiraEm)? aparelho,
        CancellationToken cancelamento)
    {
        await usuarios.RegistrarAcessoAsync(usuario.Id, null, cancelamento);
        await usuarios.RegistrarHistoricoAsync(ResultadoAcesso.Entrou, usuario.Id, usuario.Login, atual.Ip, atual.Aparelho);
        var sessao = await sessoes.AbrirAsync(usuario, atual.Ip, atual.Aparelho, cancelamento);
        return BaseResult<EntradaDto>.CreateSuccess(new EntradaDto(sessao, null, aparelho?.Token, aparelho?.ExpiraEm), "Entrou.");
    }
}
