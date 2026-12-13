namespace Rebrota.Api.Infrastructure.Email;

/// <summary>Uma mensagem pronta: o HTML e o texto puro (para quem lê sem HTML), já com as frases preenchidas.</summary>
public sealed record MensagemDeEmail(string Para, string? NomePara, string Assunto, string Html, string Texto);

/// <summary>
/// Manda e-mail. Nunca lança: devolve se a mensagem saiu (o login apaga o código que não saiu; os avisos só vão para o
/// log). Em produção é a Brevo (<see cref="EmailBrevo"/>); sem a chave, <see cref="EmailDesligado"/>.
/// </summary>
public interface IEnvioDeEmail
{
    /// <summary>Se dá para mandar e-mail. Desligado: a verificação em duas etapas também fica desligada.</summary>
    bool Ligado { get; }

    Task<bool> EnviarAsync(MensagemDeEmail mensagem, CancellationToken cancelamento = default);
}
