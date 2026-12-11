using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Authorization;

/// <summary>Rota que responde mesmo com a senha temporária ainda não trocada (a troca de senha, o "eu" e a saída).</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class LiberadoComSenhaTemporariaAttribute : Attribute;

/// <summary>
/// Senha temporária (criada pelo administrador): até trocar, só as rotas marcadas com
/// <see cref="LiberadoComSenhaTemporariaAttribute"/> respondem; as outras devolvem 403 com <c>trocarSenha</c>.
/// </summary>
public sealed class SenhaTemporariaFilter : IAsyncAuthorizationFilter
{
    public const string Mensagem = "Troque a sua senha para continuar.";

    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (context.HttpContext.User.FindFirst(Reivindicacoes.TrocarSenha)?.Value == "sim"
            && !context.ActionDescriptor.EndpointMetadata.OfType<LiberadoComSenhaTemporariaAttribute>().Any())
        {
            context.Result = new ObjectResult(BaseResult<object>.CreateFailure(Mensagem, TipoErro.Proibido))
                { StatusCode = StatusCodes.Status403Forbidden };
        }
        return Task.CompletedTask;
    }
}
