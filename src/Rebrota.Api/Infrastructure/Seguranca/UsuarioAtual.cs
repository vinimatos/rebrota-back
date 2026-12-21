using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Rebrota.Api.Application;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Infrastructure.Seguranca;

public sealed class UsuarioAtual(IHttpContextAccessor acessor) : IUsuarioAtual
{
    private HttpContext? Contexto => acessor.HttpContext;

    private ClaimsPrincipal? Principal => Contexto?.User is { Identity.IsAuthenticated: true } u ? u : null;

    public bool Autenticado => Principal is not null;

    public Guid Id => Guid.TryParse(Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : Guid.Empty;

    public string Nome => Principal?.FindFirstValue(JwtRegisteredClaimNames.Name) ?? "";

    public bool Produtor => Papel(nameof(PapelNoSistema.Produtor));

    public bool Admin => Papel(nameof(PapelNoSistema.Admin));

    public bool Suporte => Papel(nameof(PapelNoSistema.Suporte));

    public bool Profissional => Papel(nameof(PapelNoSistema.Tecnico)) || Papel(nameof(PapelNoSistema.Credito));

    public bool AgenteDeCredito => Papel(nameof(PapelNoSistema.Credito));

    public QuemPede QuemPede => new(Id, Admin, Suporte);

    public string? Ip
    {
        get
        {
            var ip = Contexto?.Connection.RemoteIpAddress;
            if (ip is { IsIPv4MappedToIPv6: true }) ip = ip.MapToIPv4();
            return ip?.ToString();
        }
    }

    public string? Aparelho => Contexto?.Request.Headers.UserAgent.ToString() is { Length: > 0 } a ? a : null;

    private bool Papel(string papel) => Principal?.IsInRole(papel) ?? false;
}
