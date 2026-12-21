using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using Rebrota.Api.Infrastructure;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Infrastructure.Prints;

/// <summary>O texto lido de uma imagem; <see cref="SemLeitor"/> quando o programa de leitura não está instalado no servidor.</summary>
public sealed record TextoDaImagem(string? Texto, bool SemLeitor = false);

/// <summary>Lê o texto de uma imagem (print). Nos testes, um leitor de mentira.</summary>
public interface ILeitorDeImagem
{
    Task<TextoDaImagem> LerAsync(byte[] imagem, CancellationToken cancelamento);
}

/// <summary>
/// Lê com o Tesseract instalado no servidor (o Dockerfile instala, com o português), chamado como programa: sem pacote
/// NuGet e sem serviço de fora; a imagem não sai do servidor nem fica guardada. Um print de cada vez (o plano de 512 MB),
/// uma linha de execução só e tempo máximo: passou, o programa é encerrado. O texto lido é só dado: vai para a regra
/// (<see cref="LeituraDePrintDeCotacao"/>) e volta para a tela conferir; nada é gravado sem a pessoa lançar.
/// </summary>
public sealed class LeitorTesseract(ConfiguracaoCotacoes configuracao, ILogger<LeitorTesseract> logger) : ILeitorDeImagem
{
    private static readonly SemaphoreSlim UmDeCadaVez = new(1, 1);
    private const int MaximoDeTexto = 200_000;

    public async Task<TextoDaImagem> LerAsync(byte[] imagem, CancellationToken cancelamento)
    {
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
        prazo.CancelAfter(TimeSpan.FromSeconds(configuracao.SegundosParaLerPrint));
        await UmDeCadaVez.WaitAsync(prazo.Token);
        Process? programa = null;
        try
        {
            var inicio = new ProcessStartInfo(configuracao.Tesseract)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            // A imagem entra pela entrada padrão e o texto sai pela saída: nenhum arquivo em disco, nenhum argumento vindo do pedido
            foreach (var argumento in new[] { "stdin", "stdout", "-l", "por", "--psm", "6" }) inicio.ArgumentList.Add(argumento);
            inicio.Environment["OMP_THREAD_LIMIT"] = "1";
            try
            {
                programa = Process.Start(inicio);
            }
            catch (Win32Exception)
            {
                logger.TesseractFaltando(configuracao.Tesseract);
                return new TextoDaImagem(null, SemLeitor: true);
            }
            if (programa is null) return new TextoDaImagem(null, SemLeitor: true);

            var saida = programa.StandardOutput.ReadToEndAsync(prazo.Token);
            var erros = programa.StandardError.ReadToEndAsync(prazo.Token);
            await programa.StandardInput.BaseStream.WriteAsync(imagem, prazo.Token);
            programa.StandardInput.Close();
            await programa.WaitForExitAsync(prazo.Token);
            var texto = await saida;
            if (programa.ExitCode != 0)
            {
                logger.TesseractFalhou(programa.ExitCode, (await erros).Trim());
                return new TextoDaImagem(null);
            }
            return new TextoDaImagem(texto.Length > MaximoDeTexto ? texto[..MaximoDeTexto] : texto);
        }
        catch (OperationCanceledException) when (!cancelamento.IsCancellationRequested)
        {
            logger.TesseractDemorou(configuracao.SegundosParaLerPrint);
            return new TextoDaImagem(null);
        }
        finally
        {
            if (programa is { HasExited: false })
            {
                try { programa.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { /* já saiu */ }
            }
            programa?.Dispose();
            UmDeCadaVez.Release();
        }
    }
}

/// <summary>
/// Confere o print antes de ler: PNG ou JPEG pelo conteúdo (não pelo nome) e o tamanho em pixels, lido do cabeçalho. Uma
/// imagem pequena em bytes pode dizer que tem 50 mil pixels de lado e estourar a memória do servidor na leitura.
/// </summary>
public static class ImagemDoPrint
{
    public const int MaximoDeArquivos = 5;
    public const int MaximoDeBytes = 5 * 1024 * 1024;
    public const int MaximoDeLado = 12_000;
    public const long MaximoDePixels = 30_000_000;

    /// <summary>Nulo: a imagem pode ser lida. Senão, o motivo para a tela.</summary>
    public static string? Problema(byte[] conteudo)
    {
        if (conteudo.Length == 0) return "Um dos arquivos veio vazio.";
        if (conteudo.Length > MaximoDeBytes) return "Cada print pode ter até 5 MB.";
        if (Tamanho(conteudo) is not var (largura, altura)) return "Mande o print como imagem PNG ou JPG.";
        return largura <= 0 || altura <= 0 || largura > MaximoDeLado || altura > MaximoDeLado || (long)largura * altura > MaximoDePixels
            ? "O print é grande demais: corte só a parte da tabela."
            : null;
    }

    /// <summary>Largura e altura do PNG ou do JPEG; nulo para qualquer outro conteúdo.</summary>
    public static (int Largura, int Altura)? Tamanho(ReadOnlySpan<byte> b)
    {
        // PNG: assinatura de 8 bytes e o IHDR logo depois, com a largura e a altura
        if (b.Length >= 24 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) && b[12..16].SequenceEqual("IHDR"u8))
            return ((int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(b[16..20]), int.MaxValue), (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(b[20..24]), int.MaxValue));
        // JPEG: percorre os blocos até o SOF (C0 a CF, menos C4, C8 e CC), que traz a altura e a largura
        if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return null;
        var i = 2;
        while (i + 9 < b.Length)
        {
            if (b[i] != 0xFF) return null;
            var marca = b[i + 1];
            if (marca == 0xFF) { i++; continue; }
            if (marca is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7)) { i += 2; continue; }
            var tamanho = BinaryPrimitives.ReadUInt16BigEndian(b[(i + 2)..(i + 4)]);
            if (tamanho < 2) return null;
            if (marca is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                return (BinaryPrimitives.ReadUInt16BigEndian(b[(i + 7)..(i + 9)]), BinaryPrimitives.ReadUInt16BigEndian(b[(i + 5)..(i + 7)]));
            i += 2 + tamanho;
        }
        return null;
    }
}
