using System.Collections.Concurrent;
using Rebrota.Api.Infrastructure.Planta;

namespace Rebrota.Api.Tests;

/// <summary>
/// O leitor de planta dos testes: por padrão devolve a leitura de exemplo (a planta do curral para 100 animais); os
/// resultados postos em <see cref="Proximos"/> saem antes, um por leitura.
/// </summary>
public sealed class LeitorDePlantaDeTeste : ILeitorDePlanta
{
    public static readonly string Exemplo = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Dados", "planta-curral-100.json"));

    public ConcurrentQueue<ResultadoDaLeitura> Proximos { get; } = new();

    /// <summary>Quantas leituras foram pedidas.</summary>
    public int Leituras => _leituras;

    private int _leituras;

    public bool Ligado => true;

    public Task<ResultadoDaLeitura> LerAsync(string tipo, byte[] conteudo, CancellationToken cancelamento)
    {
        Interlocked.Increment(ref _leituras);
        return Task.FromResult(Proximos.TryDequeue(out var proximo) ? proximo : ResultadoDaLeitura.Lida(Exemplo, "leitor-de-teste"));
    }

    /// <summary>Um JPEG mínimo (só o começo que a rota confere).</summary>
    public static byte[] Jpeg() => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];

}
