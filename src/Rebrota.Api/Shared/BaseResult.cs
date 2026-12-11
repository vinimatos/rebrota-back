using System.Text.Json.Serialization;

namespace Rebrota.Api.Shared;

/// <summary>
/// Natureza de uma falha, usada só para escolher o status HTTP (ver <see cref="Infrastructure.Http.TipoErroResultFilter"/>).
/// Não vai para o JSON.
/// </summary>
public enum TipoErro
{
    Nenhum = 0,
    Validacao,
    NaoEncontrado,
    Proibido,
    Conflito,
    NaoAutenticado,
}

/// <summary>
/// Envelope de todas as respostas da API: <c>{ success, message, errors, data }</c>, o mesmo do ClinicCloud. Erro de campo
/// vai em <see cref="Campos"/> (nome do campo → mensagem para o produtor), para o front mostrar ao lado do campo.
/// </summary>
public abstract class BaseResult
{
    public bool Success { get; protected init; }
    public string Message { get; protected init; } = string.Empty;
    public IReadOnlyCollection<string> Errors { get; protected init; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? Campos { get; protected init; }

    [JsonIgnore]
    public TipoErro TipoErro { get; protected init; } = TipoErro.Nenhum;
}

public sealed class BaseResult<T> : BaseResult
{
    public T? Data { get; private init; }

    public static BaseResult<T> CreateSuccess(T data, string message = "Operação realizada com sucesso.") =>
        new() { Success = true, Data = data, Message = message };

    public static BaseResult<T> CreateFailure(string message, TipoErro tipo = TipoErro.Validacao) =>
        new() { Success = false, Message = message, TipoErro = tipo };

    /// <summary>Erros por campo (validação no servidor com mensagem por campo, como os formulários do protótipo).</summary>
    public static BaseResult<T> CreateFailure(IReadOnlyDictionary<string, string> campos, string message = "Confira os campos.") =>
        new() { Success = false, Message = message, Campos = campos, Errors = [.. campos.Values], TipoErro = TipoErro.Validacao };

    public static BaseResult<T> NaoEncontrado(string message = "Não encontrado.") => CreateFailure(message, TipoErro.NaoEncontrado);
}
