using Rebrota.Api.Shared;

namespace Rebrota.Api.Application;

/// <summary>
/// Os erros de campo de um formulário, como o protótipo mostrava ao lado de cada campo. A chave sai no nome do campo do
/// JSON (camelCase: "Nome" vira "nome"); o primeiro erro de cada campo vale.
/// </summary>
public sealed class Erros
{
    private readonly Dictionary<string, string> _campos = [];

    public bool Algum => _campos.Count > 0;

    public Erros Add(string campo, string mensagem)
    {
        _campos.TryAdd(Chave(campo), mensagem);
        return this;
    }

    public Erros Se(bool condicao, string campo, string mensagem) => condicao ? Add(campo, mensagem) : this;

    public Erros Juntar(IReadOnlyDictionary<string, string> erros, string prefixo = "")
    {
        foreach (var (campo, mensagem) in erros) Add(string.IsNullOrEmpty(prefixo) ? campo : $"{prefixo}.{campo}", mensagem);
        return this;
    }

    public BaseResult<T> Falha<T>(string mensagem = "Confira os campos.") => BaseResult<T>.CreateFailure(_campos, mensagem);

    public static string Chave(string campo) => string.Join('.', campo.Split('.').Select(p => p.Length == 0 ? p : char.ToLowerInvariant(p[0]) + p[1..]));

    /// <summary>Um erro só, num campo.</summary>
    public static BaseResult<T> Campo<T>(string campo, string mensagem) => new Erros().Add(campo, mensagem).Falha<T>(mensagem);
}
