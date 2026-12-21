using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Infrastructure.Seguranca;

/// <summary>Token de acesso emitido: o JWT e quando vence.</summary>
public sealed record TokenDeAcesso(string Token, DateTimeOffset ExpiraEm);

/// <summary>Token de renovação: o valor vai só para o aparelho; o banco guarda o hash.</summary>
public sealed record TokenDeRenovacao(string Token, byte[] Hash, DateTimeOffset ExpiraEm);

/// <summary>
/// Emite o token de acesso (JWT HMAC-SHA256, curto) e o de renovação (32 bytes aleatórios, longo). O token de acesso
/// leva o id, o nome, o login, o carimbo, os papéis e se a senha precisa ser trocada.
/// </summary>
public sealed class ServicoTokens(IOptions<ConfiguracaoTokens> opcoes, TimeProvider tempo)
{
    private readonly ConfiguracaoTokens _config = opcoes.Value;

    public static SymmetricSecurityKey Chave(ConfiguracaoTokens config) => new(Encoding.UTF8.GetBytes(config.Chave));

    public TokenDeAcesso EmitirAcesso(Usuario usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        var agora = tempo.GetUtcNow();
        var expira = agora.AddMinutes(_config.MinutosAcesso);
        var reivindicacoes = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, usuario.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Name, usuario.Nome),
            new(Reivindicacoes.Login, usuario.Login),
            new(Reivindicacoes.Carimbo, usuario.Carimbo.ToString()),
            new(Reivindicacoes.TrocarSenha, usuario.TrocarSenha ? "sim" : "nao"),
        };
        reivindicacoes.AddRange(Papeis(usuario).Select(p => new Claim("role", p)));

        var descritor = new SecurityTokenDescriptor
        {
            Issuer = _config.Emissor,
            Audience = _config.Publico,
            Subject = new ClaimsIdentity(reivindicacoes),
            IssuedAt = agora.UtcDateTime,
            NotBefore = agora.UtcDateTime,
            Expires = expira.UtcDateTime,
            SigningCredentials = new SigningCredentials(Chave(_config), SecurityAlgorithms.HmacSha256),
        };
        return new TokenDeAcesso(new JsonWebTokenHandler().CreateToken(descritor), expira);
    }

    public TokenDeRenovacao EmitirRenovacao()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var token = Base64UrlEncoder.Encode(bytes);
        return new TokenDeRenovacao(token, Hash(token), tempo.GetUtcNow().AddDays(_config.DiasRenovacao));
    }

    /// <summary>SHA-256 do token como chegou do aparelho (o que se procura na tabela sessao_api).</summary>
    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    /// <summary>
    /// Os papéis do token, pelo nome (<see cref="PapelNoSistema"/>): um por perfil; técnico e agente de crédito recebe
    /// os dois. O suporte ("super root") é administrador e suporte, e só isso. <see cref="PapelNoSistema.Nenhum"/>
    /// nunca sai.
    /// </summary>
    public static IReadOnlyList<string> Papeis(Usuario usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return [.. usuario.Perfil.PapeisDoLogin(usuario.Suporte)
            .Where(p => p != PapelNoSistema.Nenhum && Enum.IsDefined(p))
            .Select(p => p.ToString())];
    }
}
