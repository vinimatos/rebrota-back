using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>Abre a sessão da API (token de acesso + renovação gravada) para quem já foi conferido.</summary>
public sealed class SessoesDaConta(ServicoTokens tokens, RepositorioSessoesApi sessoes, RepositorioPrivacidade privacidade, IConfiguration configuracao,
    Relogio relogio)
{
    /// <summary>Quem entrou, com a versão do termo que falta aceitar (o front não precisa perguntar a cada entrada).</summary>
    public async Task<UsuarioDto> DtoAsync(Usuario usuario, CancellationToken cancelamento) =>
        new(usuario.Id, usuario.Nome, usuario.Login, ServicoTokens.Papeis(usuario), usuario.TrocarSenha, usuario.Notificacoes, PerguntarCria(usuario),
            TermoDeUsoFilter.Versao(configuracao) is { } versao && !await AceiteDoTermo.AceitouAsync(privacidade, usuario.Id, versao, cancelamento)
                ? versao : null);

    /// <summary>Produtor que ainda não disse o que cria (conta de antes da pergunta): o front pergunta depois de entrar.</summary>
    public static bool PerguntarCria(Usuario usuario) => usuario.Perfil == Perfil.Produtor && usuario.Cria.Length == 0;

    public async Task<SessaoDto> AbrirAsync(Usuario usuario, string? ip, string? aparelho, CancellationToken cancelamento)
    {
        var renovacao = tokens.EmitirRenovacao();
        await sessoes.CriarAsync(usuario.Id, usuario.Carimbo, renovacao.Hash, relogio.Agora, renovacao.ExpiraEm, ip, aparelho, cancelamento);
        return await MontarAsync(usuario, renovacao, cancelamento);
    }

    public async Task<SessaoDto> MontarAsync(Usuario usuario, TokenDeRenovacao renovacao, CancellationToken cancelamento)
    {
        var acesso = tokens.EmitirAcesso(usuario);
        return new SessaoDto(acesso.Token, acesso.ExpiraEm, renovacao.Token, renovacao.ExpiraEm, await DtoAsync(usuario, cancelamento));
    }
}
