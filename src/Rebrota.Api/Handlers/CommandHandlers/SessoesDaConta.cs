using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>Abre a sessão da API (token de acesso + renovação gravada) para quem já foi conferido.</summary>
public sealed class SessoesDaConta(ServicoTokens tokens, RepositorioSessoesApi sessoes, Relogio relogio)
{
    public static UsuarioDto Dto(Usuario usuario) => new(usuario.Id, usuario.Nome, usuario.Login, ServicoTokens.Papeis(usuario),
        usuario.TrocarSenha, usuario.TemaEscuro, usuario.Notificacoes, PerguntarCria(usuario));

    /// <summary>Produtor que ainda não disse o que cria (conta de antes da pergunta): o front pergunta depois de entrar.</summary>
    public static bool PerguntarCria(Usuario usuario) => usuario.Perfil == Perfil.Produtor && usuario.Cria.Length == 0;

    public async Task<SessaoDto> AbrirAsync(Usuario usuario, string? ip, string? aparelho, CancellationToken cancelamento)
    {
        var renovacao = tokens.EmitirRenovacao();
        await sessoes.CriarAsync(usuario.Id, usuario.Carimbo, renovacao.Hash, relogio.Agora, renovacao.ExpiraEm, ip, aparelho, cancelamento);
        return Montar(usuario, renovacao);
    }

    public SessaoDto Montar(Usuario usuario, TokenDeRenovacao renovacao)
    {
        var acesso = tokens.EmitirAcesso(usuario);
        return new SessaoDto(acesso.Token, acesso.ExpiraEm, renovacao.Token, renovacao.ExpiraEm, Dto(usuario));
    }
}
