using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Rebrota.Api.Configurations;

/// <summary>
/// Freio das rotas sem login (entrar, renovar, sair), por IP real (depois do UseForwardedHeaders). A proteção principal
/// contra tentativa de senha é por conta: 5 erros seguidos bloqueiam por 15 minutos (RegrasUsuario).
/// </summary>
public static class RateLimitConfig
{
    public const string PoliticaPublica = "publico";

    public static IServiceCollection AddRateLimitConfig(this IServiceCollection services, IConfiguration configuracao)
    {
        var limitePorMinuto = configuracao.GetValue("RateLimit:PublicoPorMinuto", 30);
        services.AddRateLimiter(opcoes =>
        {
            opcoes.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            opcoes.OnRejected = async (contexto, cancelamento) =>
                await contexto.HttpContext.Response.WriteAsJsonAsync(
                    new { success = false, message = "Muitas tentativas. Espere um minuto e tente de novo.", errors = Array.Empty<string>() },
                    cancelamento);
            opcoes.AddPolicy(PoliticaPublica, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limitePorMinuto, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        return services;
    }
}
