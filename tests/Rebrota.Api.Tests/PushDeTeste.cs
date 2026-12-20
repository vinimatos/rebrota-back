using System.Collections.Concurrent;
using Rebrota.Api.Infrastructure.Push;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// O aviso com o app fechado nos testes: ligado, guarda o que "saiu" por endereço e pode fingir que a inscrição acabou
/// (<see cref="Sumidos"/>) ou que o serviço de push caiu (<see cref="Falhar"/>).
/// </summary>
public sealed class PushDeTeste : IEnvioDePush
{
    public const string Chave = "BChaveDosTestes";

    private readonly ConcurrentQueue<(string Endpoint, string Conteudo)> _enviados = new();

    public bool Ligado => true;

    public string? ChavePublica => Chave;

    public ConcurrentDictionary<string, bool> Sumidos { get; } = new(StringComparer.Ordinal);

    public ConcurrentDictionary<string, bool> Falhar { get; } = new(StringComparer.Ordinal);

    /// <summary>O que chegou ao endereço, na ordem.</summary>
    public IReadOnlyList<string> Para(string endpoint) => [.. _enviados.Where(e => e.Endpoint == endpoint).Select(e => e.Conteudo)];

    public Task<ResultadoDoPush> MandarAsync(AparelhoPush aparelho, string conteudo, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(aparelho);
        if (Sumidos.ContainsKey(aparelho.Endpoint)) return Task.FromResult(ResultadoDoPush.Sumiu);
        if (Falhar.ContainsKey(aparelho.Endpoint)) return Task.FromResult(ResultadoDoPush.Falhou);
        _enviados.Enqueue((aparelho.Endpoint, conteudo));
        return Task.FromResult(ResultadoDoPush.Entregue);
    }
}
