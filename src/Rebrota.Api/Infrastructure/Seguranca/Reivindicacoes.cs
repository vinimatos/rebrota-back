namespace Rebrota.Api.Infrastructure.Seguranca;

/// <summary>Nomes das informações (claims) do token de acesso.</summary>
public static class Reivindicacoes
{
    public const string Login = "login";
    /// <summary>Carimbo do usuário: troca de senha, desativação ou "encerrar as sessões" mudam o carimbo e o token cai.</summary>
    public const string Carimbo = "carimbo";
    /// <summary>"sim" enquanto a senha temporária não foi trocada: só as rotas da conta respondem.</summary>
    public const string TrocarSenha = "trocar_senha";
    /// <summary>Papel de quem tem usuario.suporte: soma-se ao de administrador.</summary>
    public const string PapelSuporte = "Suporte";
}
