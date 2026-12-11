using Microsoft.AspNetCore.Identity;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Infrastructure.Seguranca;

/// <summary>
/// Senha conferida com o PasswordHasher do ASP.NET Core (PBKDF2), o mesmo do protótipo: as senhas já gravadas
/// continuam valendo.
/// </summary>
public static class Senhas
{
    private static readonly PasswordHasher<Usuario> Hasher = new();

    // Conferido quando o login não existe, para a resposta demorar o mesmo e não revelar quem tem acesso
    private static readonly string HashDescartavel = Hasher.HashPassword(new Usuario(), "senha-que-nao-existe-1");

    public static string GerarHash(string senha) => Hasher.HashPassword(new Usuario(), senha);

    public static PasswordVerificationResult Conferir(Usuario usuario, string senha) =>
        Hasher.VerifyHashedPassword(usuario, usuario.SenhaHash, senha);

    public static bool Confere(Usuario usuario, string senha) => Conferir(usuario, senha) != PasswordVerificationResult.Failed;

    /// <summary>Gasta o mesmo tempo de uma conferência de verdade.</summary>
    public static void ConferirDescartavel(string senha) => Hasher.VerifyHashedPassword(new Usuario(), HashDescartavel, senha);
}
