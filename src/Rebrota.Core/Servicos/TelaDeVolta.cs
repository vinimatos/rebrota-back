namespace Rebrota.Core.Servicos;

/// <summary>
/// Para onde leva o "Voltar" de uma tela aberta de qualquer lugar (os Avisos, pelo sino do topo): a tela de onde a pessoa
/// veio, se for uma tela do próprio sistema; senão, o início.
/// </summary>
public static class TelaDeVolta
{
    public const string Inicio = "/";

    /// <param name="pedida">O endereço que a tela de origem mandou (<c>?voltar=</c>), que vale primeiro.</param>
    /// <param name="origem">O caminho da página de origem informado pelo navegador (cabeçalho Referer), do próprio sistema.</param>
    /// <param name="propria">O começo do endereço da própria tela: voltar para ela não sai do lugar.</param>
    /// <remarks>
    /// Endereço de arquivo (<c>/sw.js</c>, <c>/css/app.css</c>) nunca é tela de volta: a busca antecipada da tela pelo
    /// service worker chega com o próprio <c>/sw.js</c> como origem, e o "Voltar" abria o código do script.
    /// </remarks>
    public static string Escolher(string? pedida, string? origem, string propria) =>
        Aceita(pedida, propria) ? pedida! : Aceita(origem, propria) ? origem! : Inicio;

    /// <summary>Um caminho local (começa com uma barra só), que não é arquivo, nem a tela de entrar, nem a própria tela.</summary>
    public static bool Aceita(string? caminho, string propria)
    {
        if (string.IsNullOrEmpty(caminho) || caminho[0] != '/' || caminho.StartsWith("//", StringComparison.Ordinal)
            || caminho.StartsWith("/\\", StringComparison.Ordinal) || caminho.Any(char.IsControl))
            return false;
        var fim = caminho.IndexOfAny(['?', '#']);
        var trecho = fim < 0 ? caminho : caminho[..fim];
        return !trecho.Contains('\\', StringComparison.Ordinal)
            && !trecho[(trecho.LastIndexOf('/') + 1)..].Contains('.', StringComparison.Ordinal)
            && !ComecaCom(trecho, propria)
            && !ComecaCom(trecho, "/entrar");
    }

    private static bool ComecaCom(string trecho, string inicio) =>
        trecho.StartsWith(inicio, StringComparison.OrdinalIgnoreCase)
        && (trecho.Length == inicio.Length || trecho[inicio.Length] == '/');
}
