using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Infrastructure.Http;

/// <summary>
/// Pipeline do MediatR (o mais externo): quando um handler devolve um <see cref="BaseResult"/> de falha, guarda o
/// <see cref="TipoErro"/> no HttpContext para o <see cref="TipoErroResultFilter"/> trocar o status HTTP. O controller só
/// devolve <c>Responder(resultado)</c>.
/// </summary>
public sealed class TipoErroBehavior<TRequest, TResponse>(IHttpContextAccessor acessor) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public const string ChaveItem = "Rebrota.TipoErro";

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var resposta = await next(cancellationToken);
        if (resposta is BaseResult { Success: false } falha && acessor.HttpContext is { } http)
            http.Items[ChaveItem] = falha.TipoErro;
        return resposta;
    }
}

/// <summary>
/// Filtro global: só age sobre 400 vindos do controller quando o handler classificou a falha. Validação continua 400;
/// NaoEncontrado vira 404, Proibido 403, Conflito 409 e NaoAutenticado 401.
/// </summary>
public sealed class TipoErroResultFilter : IResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not ObjectResult { StatusCode: StatusCodes.Status400BadRequest } resultado) return;
        if (!context.HttpContext.Items.TryGetValue(TipoErroBehavior<object, object>.ChaveItem, out var valor) || valor is not TipoErro tipo) return;

        resultado.StatusCode = tipo switch
        {
            TipoErro.NaoEncontrado => StatusCodes.Status404NotFound,
            TipoErro.Proibido => StatusCodes.Status403Forbidden,
            TipoErro.Conflito => StatusCodes.Status409Conflict,
            TipoErro.NaoAutenticado => StatusCodes.Status401Unauthorized,
            _ => resultado.StatusCode,
        };
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}
