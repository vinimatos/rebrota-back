using Rebrota.Core.Dominio;

namespace Rebrota.Api.Infrastructure.Push;

/// <summary>O que aconteceu com um aviso mandado a um aparelho.</summary>
public enum ResultadoDoPush
{
    /// <summary>O serviço de push aceitou (chega quando o celular tiver sinal).</summary>
    Entregue,
    /// <summary>A inscrição não existe mais (o navegador saiu, a permissão foi tirada): o aparelho sai da lista.</summary>
    Sumiu,
    /// <summary>Não saiu agora (serviço fora, tempo esgotado). O aviso continua no sino.</summary>
    Falhou,
}

/// <summary>
/// Manda o aviso a um navegador inscrito (Web Push). Nunca lança. Em produção, <see cref="PushPelaWeb"/>; sem as chaves,
/// <see cref="PushDesligado"/>.
/// </summary>
public interface IEnvioDePush
{
    /// <summary>Se dá para mandar (as chaves estão configuradas).</summary>
    bool Ligado { get; }

    /// <summary>A chave pública para o navegador inscrever o aparelho; nula quando desligado.</summary>
    string? ChavePublica { get; }

    Task<ResultadoDoPush> MandarAsync(AparelhoPush aparelho, string conteudo, CancellationToken cancelamento = default);
}

/// <summary>Sem as chaves VAPID: nada sai, e o navegador nem chega a se inscrever (a chave pública vai nula).</summary>
public sealed class PushDesligado : IEnvioDePush
{
    public bool Ligado => false;

    public string? ChavePublica => null;

    public Task<ResultadoDoPush> MandarAsync(AparelhoPush aparelho, string conteudo, CancellationToken cancelamento = default) =>
        Task.FromResult(ResultadoDoPush.Falhou);
}

/// <summary>
/// Os serviços de push dos navegadores. O servidor só manda para eles: o endereço vem do navegador, e sem essa lista
/// qualquer pessoa com conta faria o servidor chamar um endereço qualquer.
/// </summary>
public static class ServicosDePush
{
    private static readonly string[] Dominios =
    [
        "fcm.googleapis.com",            // Chrome, Edge (Android e computador), Samsung Internet
        "android.googleapis.com",        // inscrições antigas do Chrome
        "push.services.mozilla.com",     // Firefox
        "push.apple.com",                // Safari (iPhone com o app na tela de início, Mac)
        "notify.windows.com",            // Edge antigo no Windows
    ];

    /// <summary>Se o endereço é https e de um serviço de push conhecido (o domínio ou um subdomínio dele).</summary>
    public static bool Permitido(string? endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
        && string.IsNullOrEmpty(uri.UserInfo)
        && Dominios.Any(d => uri.Host.Equals(d, StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));

    /// <summary>O nome do serviço, para o log (o endereço inteiro identifica o aparelho e não vai para o log).</summary>
    public static string Nome(string endpoint) => Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ? uri.Host : "?";
}
