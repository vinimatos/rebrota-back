using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Rebrota.Api.Infrastructure.Email;

namespace Rebrota.Api.Tests;

/// <summary>
/// O e-mail dos testes: ligado (a verificação em duas etapas vale), guarda o que "saiu" e pode fingir que a Brevo
/// caiu (<see cref="Falhar"/>).
/// </summary>
public sealed partial class EmailDeTeste : IEnvioDeEmail
{
    private readonly ConcurrentQueue<MensagemDeEmail> _enviados = new();

    public bool Ligado => true;

    /// <summary>Endereços para os quais o envio "não sai".</summary>
    public ConcurrentDictionary<string, bool> Falhar { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<MensagemDeEmail> Para(string email) => [.. _enviados.Where(m => string.Equals(m.Para, email, StringComparison.OrdinalIgnoreCase))];

    /// <summary>O código do último e-mail de código mandado para o endereço (vai no assunto: "123456 é o seu código...").</summary>
    public string UltimoCodigo(string email) =>
        Para(email).Select(m => Codigo().Match(m.Assunto)).Last(m => m.Success).Value;

    public Task<bool> EnviarAsync(MensagemDeEmail mensagem, CancellationToken cancelamento = default)
    {
        if (Falhar.ContainsKey(mensagem.Para)) return Task.FromResult(false);
        _enviados.Enqueue(mensagem);
        return Task.FromResult(true);
    }

    [GeneratedRegex(@"^\d{6}\b")]
    private static partial Regex Codigo();
}
