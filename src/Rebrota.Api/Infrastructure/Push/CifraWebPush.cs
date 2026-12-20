using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Rebrota.Api.Infrastructure.Push;

/// <summary>
/// A cifra do aviso para o navegador (RFC 8291, "aes128gcm" do RFC 8188), só com o que vem no .NET: uma chave P-256 nova a
/// cada aviso, o acordo ECDH com a chave do navegador (<c>p256dh</c>), HKDF com o segredo dele (<c>auth</c>) e AES-128-GCM
/// num registro só. É a cifra do padrão final, que todos os navegadores aceitam (o Safari do iPhone também); a antiga
/// ("aesgcm", de rascunho) fica de fora. Conferida com os valores do Apêndice A do RFC 8291 nos testes.
/// </summary>
public static class CifraWebPush
{
    /// <summary>O tamanho do registro: o aviso inteiro cabe num só (o serviço de push aceita até 4 KB).</summary>
    public const int TamanhoDoRegistro = 4096;

    private const int Cabecalho = 16 + 4 + 1 + 65;
    private const int Etiqueta = 16;

    /// <summary>O máximo de bytes do conteúdo (registro menos a etiqueta do GCM e o delimitador).</summary>
    public const int MaximoDoConteudo = TamanhoDoRegistro - Cabecalho - Etiqueta - 1;

    /// <summary>Cifra com uma chave e um sal novos.</summary>
    public static byte[] Cifrar(byte[] chaveDoNavegador, byte[] segredo, byte[] conteudo)
    {
        using var efemera = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return Cifrar(chaveDoNavegador, segredo, conteudo, efemera, RandomNumberGenerator.GetBytes(16));
    }

    /// <summary>
    /// Cabeçalho (sal, tamanho do registro, chave pública desta cifra) e o registro cifrado. Lança
    /// <see cref="ArgumentException"/> ou <see cref="CryptographicException"/> se as chaves do navegador não servem.
    /// </summary>
    public static byte[] Cifrar(byte[] chaveDoNavegador, byte[] segredo, byte[] conteudo, ECDiffieHellman efemera, byte[] sal)
    {
        ArgumentNullException.ThrowIfNull(chaveDoNavegador);
        ArgumentNullException.ThrowIfNull(segredo);
        ArgumentNullException.ThrowIfNull(conteudo);
        ArgumentNullException.ThrowIfNull(efemera);
        ArgumentNullException.ThrowIfNull(sal);
        if (segredo.Length != 16) throw new ArgumentException("O segredo do navegador tem 16 bytes.", nameof(segredo));
        if (sal.Length != 16) throw new ArgumentException("O sal tem 16 bytes.", nameof(sal));
        if (conteudo.Length > MaximoDoConteudo) throw new ArgumentException("O aviso passa do tamanho de um registro.", nameof(conteudo));

        using var navegador = ChaveDoNavegador(chaveDoNavegador);
        var publica = Ponto(efemera.ExportParameters(false).Q);
        var acordo = efemera.DeriveRawSecretAgreement(navegador.PublicKey);
        byte[] infoDaChave = [.. "WebPush: info"u8, 0, .. chaveDoNavegador, .. publica];
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, acordo, 32, segredo, infoDaChave);
        var cek = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, sal, [.. "Content-Encoding: aes128gcm"u8, 0]);
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, sal, [.. "Content-Encoding: nonce"u8, 0]);

        // Um registro só, e o último: o conteúdo e o delimitador 0x02, sem preenchimento
        byte[] claro = [.. conteudo, 0x02];
        var saida = new byte[Cabecalho + claro.Length + Etiqueta];
        sal.CopyTo(saida, 0);
        BinaryPrimitives.WriteUInt32BigEndian(saida.AsSpan(16), TamanhoDoRegistro);
        saida[20] = (byte)publica.Length;
        publica.CopyTo(saida, 21);
        using var aes = new AesGcm(cek, Etiqueta);
        aes.Encrypt(nonce, claro, saida.AsSpan(Cabecalho, claro.Length), saida.AsSpan(Cabecalho + claro.Length, Etiqueta));
        return saida;
    }

    /// <summary>Se a chave do navegador é um ponto da curva P-256 (65 bytes, sem compressão).</summary>
    public static bool ChaveDoNavegadorValida(byte[]? chave)
    {
        if (chave is not { Length: 65 } || chave[0] != 0x04) return false;
        try
        {
            using var _ = ChaveDoNavegador(chave);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>O ponto sem compressão: 0x04, X e Y.</summary>
    public static byte[] Ponto(ECPoint ponto) => [0x04, .. ponto.X!, .. ponto.Y!];

    private static ECDiffieHellman ChaveDoNavegador(byte[] chave)
    {
        if (chave.Length != 65 || chave[0] != 0x04) throw new ArgumentException("A chave do navegador tem 65 bytes e começa com 0x04.", nameof(chave));
        return ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = chave[1..33], Y = chave[33..] },
        });
    }
}
