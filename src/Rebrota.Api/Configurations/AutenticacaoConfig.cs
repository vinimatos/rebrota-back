using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Configurations;

/// <summary>
/// Token de acesso no cabeçalho <c>Authorization: Bearer</c> (app e front). Em cada pedido, além da assinatura e do
/// prazo, confere no banco se o usuário segue ativo e aprovado e se o carimbo não mudou (senha trocada, acesso
/// desativado, "encerrar as sessões"): é a mesma conferência que o protótipo fazia no cookie.
/// </summary>
public static class AutenticacaoConfig
{
    public const string PoliticaAdmin = "admin";
    public const string PoliticaSuporte = "suporte";
    /// <summary>A consulta por CAR (o <c>FiltroConsulta</c> do protótipo): técnico de campo, agente de crédito e administrador (e o suporte).</summary>
    public const string PoliticaConsulta = "consulta";

    public static IServiceCollection AddAutenticacao(this IServiceCollection services, IConfiguration configuracao)
    {
        var secao = configuracao.GetSection(ConfiguracaoTokens.Secao);
        services.Configure<ConfiguracaoTokens>(secao);
        var tokens = secao.Get<ConfiguracaoTokens>() ?? new ConfiguracaoTokens();
        if (tokens.Chave.Length < ConfiguracaoTokens.TamanhoMinimoChave)
            throw new InvalidOperationException(
                $"Configure Tokens__Chave (pelo menos {ConfiguracaoTokens.TamanhoMinimoChave} caracteres) no ambiente ou no user-secrets.");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(opcoes =>
        {
            // Nomes das informações como estão no token ("sub", "name", "role"), sem a tradução antiga da Microsoft
            opcoes.MapInboundClaims = false;
            opcoes.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = tokens.Emissor,
                ValidateAudience = true,
                ValidAudience = tokens.Publico,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = ServicoTokens.Chave(tokens),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = "name",
                RoleClaimType = "role",
            };
            opcoes.Events = new JwtBearerEvents
            {
                OnTokenValidated = async contexto =>
                {
                    var principal = contexto.Principal;
                    var valido = Guid.TryParse(principal?.FindFirst("sub")?.Value, out var id)
                        && Guid.TryParse(principal?.FindFirst(Reivindicacoes.Carimbo)?.Value, out var carimbo)
                        && await contexto.HttpContext.RequestServices.GetRequiredService<RepositorioUsuarios>().ValidarSessaoAsync(id, carimbo) is not null;
                    if (!valido) contexto.Fail("Sessão encerrada.");
                },
                // 401/403 do próprio pipeline também no envelope { success, message }
                OnChallenge = async contexto =>
                {
                    contexto.HandleResponse();
                    if (contexto.Response.HasStarted) return;
                    contexto.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await contexto.Response.WriteAsJsonAsync(new { success = false, message = "Entre para continuar.", errors = Array.Empty<string>() });
                },
                OnForbidden = async contexto =>
                {
                    if (contexto.Response.HasStarted) return;
                    contexto.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await contexto.Response.WriteAsJsonAsync(new { success = false, message = "Você não tem acesso a esta parte.", errors = Array.Empty<string>() });
                },
            };
        });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(PoliticaAdmin, p => p.RequireRole(nameof(PapelNoSistema.Admin)))
            .AddPolicy(PoliticaSuporte, p => p.RequireRole(nameof(PapelNoSistema.Suporte)))
            .AddPolicy(PoliticaConsulta, p => p.RequireRole(nameof(PapelNoSistema.Tecnico), nameof(PapelNoSistema.Credito), nameof(PapelNoSistema.Admin)));
        return services;
    }
}
