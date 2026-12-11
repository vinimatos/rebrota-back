namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>"bate", "nao_bate" ou "nao_sei".</summary>
public sealed record RetornoRequest(string? Resposta);

/// <summary>Comentário e foto do retorno (formulário <c>multipart/form-data</c>).</summary>
public sealed class ComentarioRequest
{
    public string? Comentario { get; init; }
    public Microsoft.AspNetCore.Http.IFormFile? Foto { get; init; }
}

/// <summary>Área → nome novo.</summary>
public sealed record NomesRequest(IReadOnlyDictionary<Guid, string?>? Nomes);
