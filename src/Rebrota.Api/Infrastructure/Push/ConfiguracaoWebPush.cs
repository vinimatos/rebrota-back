using System.Buffers.Text;
using System.Security.Cryptography;

namespace Rebrota.Api.Infrastructure.Push;

/// <summary>
/// Seção "WebPush": o aviso com o app fechado na web, pelo padrão Web Push com chaves VAPID que nós mesmos geramos (sem conta
/// no Firebase). A chave privada (<c>WebPush__ChavePrivada</c>) vem só dos segredos do servidor, nunca do appsettings; a
/// pública vai para o navegador (<c>GET /api/v1/aparelhos/chave</c>). Sem as duas, nada sai e o app segue só com o sino.
/// Para gerar um par novo: <c>dotnet run --project src/Rebrota.Api -- gerar-chaves-push</c>.
/// </summary>
public sealed class ConfiguracaoWebPush
{
    public const string Secao = "WebPush";

    /// <summary>A chave pública VAPID (base64url, 65 bytes): vai para o navegador inscrever o aparelho.</summary>
    public string? ChavePublica { get; init; }

    /// <summary>A chave privada VAPID (base64url, 32 bytes). Só em segredo do servidor.</summary>
    public string? ChavePrivada { get; init; }

    /// <summary>
    /// Contato de quem manda, exigido pelo padrão (<c>mailto:</c> ou <c>https:</c>): o serviço de push usa se precisar falar
    /// com a gente. Vazio: o endereço do app (<c>Email:EnderecoDoApp</c>).
    /// </summary>
    public string? Contato { get; init; }

    /// <summary>Quanto tempo o serviço de push guarda o aviso do celular desligado ou sem sinal.</summary>
    public int HorasGuardado { get; init; } = 48;

    /// <summary>Tempo máximo de cada envio.</summary>
    public int SegundosLimite { get; init; } = 10;

    public bool Ligado => !string.IsNullOrWhiteSpace(ChavePublica) && !string.IsNullOrWhiteSpace(ChavePrivada);

    /// <summary>
    /// Chaves erradas param a API ao subir, com a mensagem do que conferir (sem mostrar as chaves): melhor do que nenhum
    /// aviso sair sem ninguém saber.
    /// </summary>
    public static void Validar(ConfiguracaoWebPush config)
    {
        ArgumentNullException.ThrowIfNull(config);
        using var _ = Chave(config.ChavePublica, config.ChavePrivada);
        var contato = config.Contato?.Trim();
        if (!string.IsNullOrEmpty(contato)
            && !(contato.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) && contato.Length > 7
                 || Uri.TryCreate(contato, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
            throw new InvalidOperationException("WebPush: WebPush__Contato precisa começar com mailto: ou https:.");
    }

    /// <summary>
    /// A chave de assinar, a partir do par em base64url (pública: 65 bytes, privada: 32). Confere que as duas são do mesmo
    /// par (assina e confere com a pública): uma privada trocada faria todo aviso ser recusado.
    /// </summary>
    public static ECDsa Chave(string? publica, string? privada)
    {
        const string Erro = "WebPush: confira WebPush__ChavePublica e WebPush__ChavePrivada (o par gerado por 'gerar-chaves-push').";
        byte[] q, d;
        try
        {
            q = Base64Url.DecodeFromChars((publica ?? "").Trim().TrimEnd('='));
            d = Base64Url.DecodeFromChars((privada ?? "").Trim().TrimEnd('='));
        }
        catch (FormatException)
        {
            throw new InvalidOperationException(Erro);
        }
        if (q is not { Length: 65 } || q[0] != 0x04 || d.Length != 32) throw new InvalidOperationException(Erro);
        var ponto = new ECPoint { X = q[1..33], Y = q[33..] };
        ECDsa? chave = null;
        try
        {
            chave = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = ponto, D = d });
            using var soPublica = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = ponto });
            var teste = "rebrota"u8.ToArray();
            if (!soPublica.VerifyData(teste, chave.SignData(teste, HashAlgorithmName.SHA256), HashAlgorithmName.SHA256))
                throw new CryptographicException("par trocado");
            return chave;
        }
        catch (CryptographicException)
        {
            chave?.Dispose();
            throw new InvalidOperationException(Erro);
        }
    }

    /// <summary>Um par novo de chaves P-256, em base64url, para pôr nos segredos do servidor.</summary>
    public static (string Publica, string Privada) GerarChaves()
    {
        using var chave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var par = chave.ExportParameters(true);
        return (Base64Url.EncodeToString(CifraWebPush.Ponto(par.Q)), Base64Url.EncodeToString(par.D));
    }
}
