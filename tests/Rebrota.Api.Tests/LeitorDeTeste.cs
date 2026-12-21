using System.Buffers.Binary;
using System.Text;
using Rebrota.Api.Infrastructure.Prints;

namespace Rebrota.Api.Tests;

/// <summary>
/// O leitor de prints dos testes: o "print" é um cabeçalho de PNG de verdade (passa na conferência do tipo e do tamanho)
/// seguido do texto que o leitor "lê". <see cref="SemLeitor"/> finge o servidor sem o Tesseract; <see cref="Ilegivel"/>,
/// um print que não deu para ler.
/// </summary>
public sealed class LeitorDeTeste : ILeitorDeImagem
{
    public const string SemLeitor = "<<sem leitor>>";
    public const string Ilegivel = "<<ilegivel>>";
    private const int Cabecalho = 33;

    /// <summary>Um PNG com o tamanho dado e o texto que o leitor vai devolver.</summary>
    public static byte[] Print(string texto, uint largura = 874, uint altura = 846)
    {
        var png = new byte[Cabecalho];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 }.CopyTo(png, 0);
        "IHDR"u8.CopyTo(png.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), largura);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), altura);
        png[24] = 8;
        png[25] = 6;
        return [.. png, .. Encoding.UTF8.GetBytes(texto)];
    }

    public Task<TextoDaImagem> LerAsync(byte[] imagem, CancellationToken cancelamento)
    {
        var texto = Encoding.UTF8.GetString(imagem.AsSpan(Cabecalho));
        return Task.FromResult(texto switch
        {
            SemLeitor => new TextoDaImagem(null, SemLeitor: true),
            Ilegivel => new TextoDaImagem(null),
            _ => new TextoDaImagem(texto),
        });
    }
}
