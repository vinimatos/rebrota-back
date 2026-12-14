using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Assinatura dos pedidos ao S3 (AWS Signature Version 4, a do AWS CLI), sem o SDK da AWS: só para ler um arquivo
/// (GET sem corpo) de um bucket privado. Assina o host, o <c>Range</c> se houver, o <c>x-amz-content-sha256</c> e o
/// <c>x-amz-date</c>. Conferida com o exemplo "GET Object" da documentação da AWS.
/// </summary>
public static class AssinaturaS3
{
    /// <summary>SHA-256 do corpo vazio (o GET não tem corpo).</summary>
    public const string CorpoVazio = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>Põe no pedido os cabeçalhos <c>x-amz-date</c>, <c>x-amz-content-sha256</c> e <c>Authorization</c>.</summary>
    public static void Assinar(HttpRequestMessage pedido, string chave, string segredo, string regiao, DateTimeOffset agora)
    {
        var uri = pedido.RequestUri ?? throw new ArgumentException("Pedido sem endereço.", nameof(pedido));
        var instante = agora.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var dia = instante[..8];
        pedido.Headers.Remove("x-amz-date");
        pedido.Headers.Remove("x-amz-content-sha256");
        pedido.Headers.TryAddWithoutValidation("x-amz-date", instante);
        pedido.Headers.TryAddWithoutValidation("x-amz-content-sha256", CorpoVazio);

        var cabecalhos = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["host"] = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}",
            ["x-amz-content-sha256"] = CorpoVazio,
            ["x-amz-date"] = instante,
        };
        if (pedido.Headers.Range is { } faixa) cabecalhos["range"] = faixa.ToString();
        var assinados = string.Join(";", cabecalhos.Keys);
        var pedidoCanonico = string.Join("\n",
            pedido.Method.Method,
            Caminho(uri),
            Consulta(uri),
            string.Concat(cabecalhos.Select(c => $"{c.Key}:{c.Value.Trim()}\n")),
            assinados,
            CorpoVazio);

        var escopo = $"{dia}/{regiao}/s3/aws4_request";
        var texto = $"AWS4-HMAC-SHA256\n{instante}\n{escopo}\n{Hex(SHA256.HashData(Encoding.UTF8.GetBytes(pedidoCanonico)))}";
        var chaveDoDia = Hmac(Hmac(Hmac(Hmac(Encoding.UTF8.GetBytes("AWS4" + segredo), dia), regiao), "s3"), "aws4_request");
        var assinatura = Hex(Hmac(chaveDoDia, texto));
        pedido.Headers.TryAddWithoutValidation("Authorization",
            $"AWS4-HMAC-SHA256 Credential={chave}/{escopo},SignedHeaders={assinados},Signature={assinatura}");
    }

    /// <summary>O caminho com cada parte codificada como o S3 espera (a barra fica; o resto, fora de A-Z a-z 0-9 - . _ ~, vira %XX).</summary>
    private static string Caminho(Uri uri)
    {
        var caminho = Uri.UnescapeDataString(uri.AbsolutePath);
        return string.Join("/", caminho.Split('/').Select(Codificar));
    }

    private static string Consulta(Uri uri) =>
        uri.Query.Length <= 1 ? "" : string.Join("&", uri.Query[1..].Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .Select(p => (Nome: Codificar(Uri.UnescapeDataString(p[0])), Valor: Codificar(Uri.UnescapeDataString(p.Length > 1 ? p[1] : ""))))
            .OrderBy(p => p.Nome, StringComparer.Ordinal).ThenBy(p => p.Valor, StringComparer.Ordinal)
            .Select(p => $"{p.Nome}={p.Valor}"));

    private static string Codificar(string parte)
    {
        var saida = new StringBuilder();
        foreach (var b in Encoding.UTF8.GetBytes(parte))
        {
            var c = (char)b;
            if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '.' or '_' or '~') saida.Append(c);
            else saida.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
        }
        return saida.ToString();
    }

    private static byte[] Hmac(byte[] chave, string texto) => HMACSHA256.HashData(chave, Encoding.UTF8.GetBytes(texto));

    private static string Hex(byte[] bytes) => Convert.ToHexStringLower(bytes);
}
