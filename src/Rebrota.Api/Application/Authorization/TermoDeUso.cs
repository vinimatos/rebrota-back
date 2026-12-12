using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Application.Authorization;

/// <summary>Rota que responde mesmo sem o aceite do termo de uso em vigor (o termo, a troca de senha e o "eu").</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class LiberadoSemTermoAttribute : Attribute;

/// <summary>
/// O termo de uso e privacidade (como no protótipo): só com <c>Sistema:Termo:Versao</c> configurado (o texto é decisão
/// jurídica). Até aceitar a versão em vigor, só as rotas marcadas com <see cref="LiberadoSemTermoAttribute"/> e as
/// anônimas respondem; as outras devolvem 403 com <see cref="Mensagem"/>. O aceite fica no banco (aceite_termo).
/// </summary>
public sealed class TermoDeUsoFilter(IConfiguration configuracao) : IAsyncAuthorizationFilter
{
    public const string Mensagem = "Aceite o termo de uso para continuar.";

    /// <summary>A versão do termo em vigor (nula: sem termo configurado).</summary>
    public static string? Versao(IConfiguration configuracao) => configuracao["Sistema:Termo:Versao"]?.Trim() is { Length: > 0 } v ? v : null;

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (Versao(configuracao) is not { } versao || context.HttpContext.User.Identity?.IsAuthenticated != true) return;
        var metadados = context.ActionDescriptor.EndpointMetadata;
        if (metadados.OfType<LiberadoSemTermoAttribute>().Any() || metadados.OfType<IAllowAnonymous>().Any()) return;
        var usuario = context.HttpContext.RequestServices.GetRequiredService<IUsuarioAtual>();
        var privacidade = context.HttpContext.RequestServices.GetRequiredService<RepositorioPrivacidade>();
        if (!await AceiteDoTermo.AceitouAsync(privacidade, usuario.Id, versao, context.HttpContext.RequestAborted))
            context.Result = new ObjectResult(BaseResult<object>.CreateFailure(Mensagem, TipoErro.Proibido)) { StatusCode = StatusCodes.Status403Forbidden };
    }
}
