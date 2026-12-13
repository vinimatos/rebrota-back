using System.Text.RegularExpressions;

namespace Rebrota.Core.Dominio;

/// <summary>
/// Login pelo celular (que todo produtor tem e lembra) ou por e-mail. O celular é guardado só com os
/// dígitos (DDD + número), então "(75) 99999-1234" e "75999991234" entram no mesmo acesso.
/// </summary>
public static partial class RegrasUsuario
{
    public const int TamanhoMinimoSenha = 6;
    public const int FalhasParaBloquear = 5;
    public static readonly TimeSpan TempoBloqueio = TimeSpan.FromMinutes(15);

    /// <summary>O e-mail da conta em minúsculas, sem espaços em volta; nulo se não é um e-mail.</summary>
    public static string? NormalizarEmail(string? valor) =>
        valor?.Trim() is { Length: > 0 and <= 254 } limpo && Email().IsMatch(limpo) ? limpo.ToLowerInvariant() : null;

    public static string? NormalizarLogin(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        valor = valor.Trim();
        if (valor.Contains('@', StringComparison.Ordinal))
            return Email().IsMatch(valor) ? valor.ToLowerInvariant() : null;

        var digitos = new string([.. valor.Where(char.IsAsciiDigit)]);
        // Aceita o celular com o 55 do país na frente
        if (digitos.Length == 13 && digitos.StartsWith("55", StringComparison.Ordinal)) digitos = digitos[2..];
        // Só sobram dígitos e separadores comuns; letras no meio indicam erro de digitação
        var sobra = valor.Where(c => !char.IsAsciiDigit(c) && c is not (' ' or '(' or ')' or '-' or '.' or '+'));
        return digitos.Length is 10 or 11 && !sobra.Any() ? digitos : null;
    }

    /// <summary>Celular para exibir: (75) 99999-1234.</summary>
    public static string FormatarLogin(string login) => login.Length switch
    {
        11 when login.All(char.IsAsciiDigit) => $"({login[..2]}) {login[2..7]}-{login[7..]}",
        10 when login.All(char.IsAsciiDigit) => $"({login[..2]}) {login[2..6]}-{login[6..]}",
        _ => login,
    };

    public static string? ValidarSenha(string? senha) =>
        string.IsNullOrEmpty(senha) || senha.Length < TamanhoMinimoSenha
            ? $"A senha precisa ter pelo menos {TamanhoMinimoSenha} letras ou números."
            : null;

    public static bool Bloqueado(Usuario usuario, DateTimeOffset agora) => usuario.BloqueadoAte is { } ate && ate > agora;

    public static SituacaoAcesso Situacao(Usuario usuario, DateTimeOffset agora) =>
        !usuario.Ativo ? SituacaoAcesso.Desativado
        : Bloqueado(usuario, agora) ? SituacaoAcesso.Bloqueado
        : usuario.TrocarSenha ? SituacaoAcesso.AguardandoTrocaDeSenha
        : SituacaoAcesso.Ativo;

    // Sem letras e números que se confundem ao ditar por telefone (0/O, 1/l/I)
    private const string AlfabetoSenha = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>Senha temporária para ditar ao usuário: 4 letras, hífen, 4 letras/números ("kfmr-7xq2").</summary>
    public static string GerarSenhaTemporaria()
    {
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(8);
        var letras = bytes.Select(b => AlfabetoSenha[b % AlfabetoSenha.Length]).ToArray();
        return $"{new string(letras[..4])}-{new string(letras[4..])}";
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex Email();
}
