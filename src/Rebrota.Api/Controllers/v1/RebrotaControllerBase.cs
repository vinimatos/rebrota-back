using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// Base dos controllers: login obrigatório, JSON, e a resposta padrão. Sucesso → 200; falha → 400, que o
/// <see cref="Infrastructure.Http.TipoErroResultFilter"/> troca por 401/403/404/409 conforme o handler classificou.
/// O controller só monta o comando e devolve <see cref="Responder{T}"/>: regra no Core, orquestração no handler.
/// </summary>
[ApiController]
[Authorize]
[Produces("application/json")]
public abstract class RebrotaControllerBase(IMediator mediator) : ControllerBase
{
    protected IMediator Mediator { get; } = mediator;

    protected async Task<ActionResult<BaseResult<T>>> Responder<T>(IRequest<BaseResult<T>> pedido, CancellationToken cancelamento)
    {
        var resultado = await Mediator.Send(pedido, cancelamento);
        return resultado.Success ? Ok(resultado) : BadRequest(resultado);
    }

    /// <summary>
    /// Um arquivo (foto): o próprio arquivo, guardado no aparelho por um dia (é privado: só quem vê a fazenda); sem ele,
    /// o envelope com o erro (404).
    /// </summary>
    /// <param name="guardar">Falso para o que muda a cada lançamento (o relatório em PDF): o aparelho não guarda a cópia.</param>
    protected async Task<IActionResult> Arquivo(IRequest<BaseResult<Application.Dto.ArquivoDto>> pedido, CancellationToken cancelamento, bool guardar = true)
    {
        var resultado = await Mediator.Send(pedido, cancelamento);
        if (!resultado.Success || resultado.Data is not { } arquivo) return BadRequest(resultado);
        Response.Headers.CacheControl = guardar ? "private, max-age=86400" : "no-store";
        return File(arquivo.Conteudo, arquivo.Tipo, arquivo.Nome);
    }

    /// <summary>O arquivo de um formulário (foto, laudo). O maior que o limite vai sem o conteúdo: o handler dá a mensagem no campo.</summary>
    protected static async Task<Application.Commands.FotoEnviada?> ArquivoEnviadoAsync(IFormFile? arquivo, CancellationToken cancelamento)
    {
        if (arquivo is not { Length: > 0 }) return null;
        if (arquivo.Length > Rebrota.Core.Dados.RepositorioRetornos.TamanhoMaximoFoto) return new(arquivo.ContentType, arquivo.Length, null);
        using var memoria = new MemoryStream();
        await arquivo.CopyToAsync(memoria, cancelamento);
        return new(arquivo.ContentType, arquivo.Length, memoria.ToArray());
    }
}
