using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Rebrota.Api.Infrastructure.Email;

namespace Rebrota.Api.Infrastructure.Push;

/// <summary>
/// Quem manda o aviso se identifica ao serviço de push (VAPID, RFC 8292): um JWT ES256 assinado com a chave privada, com o
/// serviço (<c>aud</c>), o vencimento (<c>exp</c>, 12 horas: a Apple recusa mais de um dia) e o contato (<c>sub</c>), no
/// cabeçalho <c>Authorization: vapid t=…, k=…</c>. O mesmo JWT serve por uma hora para cada serviço (a Apple pede para não
/// renovar mais que isso). A chave privada fica só na memória.
/// </summary>
public sealed class AssinaturaVapid : IDisposable
{
    private static readonly TimeSpan Vale = TimeSpan.FromHours(12);
    private static readonly TimeSpan Renova = TimeSpan.FromHours(1);

    private readonly ECDsa _chave;
    private readonly TimeProvider _tempo;
    private readonly ConcurrentDictionary<string, (string Jwt, DateTimeOffset Renovar)> _jwts = new(StringComparer.Ordinal);

    public AssinaturaVapid(IOptions<ConfiguracaoWebPush> opcoes, IOptions<ConfiguracaoEmail> email, TimeProvider tempo)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        ArgumentNullException.ThrowIfNull(email);
        var config = opcoes.Value;
        _chave = ConfiguracaoWebPush.Chave(config.ChavePublica, config.ChavePrivada);
        ChavePublica = config.ChavePublica!.Trim();
        Contato = config.Contato?.Trim() is { Length: > 0 } contato ? contato
            : email.Value.EnderecoDoApp?.Trim() is { Length: > 0 } app && app.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? app
            : "https://rebrota.app";
        _tempo = tempo;
    }

    /// <summary>A chave pública (base64url), a mesma que o navegador usou para se inscrever.</summary>
    public string ChavePublica { get; }

    /// <summary>O contato que vai no JWT (<c>mailto:</c> ou <c>https:</c>).</summary>
    public string Contato { get; }

    /// <summary>O valor do cabeçalho <c>Authorization</c> para o endereço do aparelho.</summary>
    public string Autorizacao(Uri endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var servico = endpoint.GetLeftPart(UriPartial.Authority);
        var agora = _tempo.GetUtcNow();
        if (!_jwts.TryGetValue(servico, out var guardado) || guardado.Renovar <= agora)
        {
            guardado = (Jwt(servico, agora + Vale), agora + Renova);
            _jwts[servico] = guardado;
        }
        return $"vapid t={guardado.Jwt}, k={ChavePublica}";
    }

    private string Jwt(string servico, DateTimeOffset vence)
    {
        var cabecalho = Base64Url.EncodeToString("""{"typ":"JWT","alg":"ES256"}"""u8);
        var corpo = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["aud"] = servico,
            ["exp"] = vence.ToUnixTimeSeconds(),
            ["sub"] = Contato,
        }));
        var assinado = $"{cabecalho}.{corpo}";
        // ES256 no JWT: r e s lado a lado (IEEE P1363), 64 bytes
        var assinatura = _chave.SignData(System.Text.Encoding.ASCII.GetBytes(assinado), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{assinado}.{Base64Url.EncodeToString(assinatura)}";
    }

    public void Dispose() => _chave.Dispose();
}
