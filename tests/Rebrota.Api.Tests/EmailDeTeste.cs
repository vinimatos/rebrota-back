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

    /// <summary>
    /// O código do último e-mail de código mandado para o endereço. Ele vai só no corpo ("Código de acesso: 123456"),
    /// nunca no assunto.
    /// </summary>
    public string UltimoCodigo(string email) =>
        Para(email).Where(m => m.Assunto == Rebrota.Core.Servicos.Frases.Padrao.Emails.CodigoAssunto)
            .Select(m => Codigo().Match(m.Texto)).Last(m => m.Success).Groups[1].Value;

    public Task<bool> EnviarAsync(MensagemDeEmail mensagem, CancellationToken cancelamento = default)
    {
        if (Falhar.ContainsKey(mensagem.Para)) return Task.FromResult(false);
        _enviados.Enqueue(mensagem);
        return Task.FromResult(true);
    }

    [GeneratedRegex(@": (\d{6})\r?$", RegexOptions.Multiline)]
    private static partial Regex Codigo();
}
