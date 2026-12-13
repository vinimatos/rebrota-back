namespace Rebrota.Api.Infrastructure.Email;

/// <summary>
/// Seção "Email": o envio pela Brevo (e-mail transacional). A chave (<c>Email__BrevoChave</c>) vem só do ambiente, nunca
/// do appsettings. Sem ela, nada sai: os avisos ficam só no log e a verificação em duas etapas fica desligada (não dá
/// para pedir um código que não chega).
/// </summary>
public sealed class ConfiguracaoEmail
{
    public const string Secao = "Email";

    public string? BrevoChave { get; init; }
    /// <summary>Endereço da API de envio (troca só em teste).</summary>
    public string Endereco { get; init; } = "https://api.brevo.com/v3/smtp/email";
    /// <summary>Remetente: um endereço do domínio autenticado na Brevo.</summary>
    public string Remetente { get; init; } = "nao-responda@rebrota.app";
    public string NomeRemetente { get; init; } = "Rebrota";
    /// <summary>Endereço do app, para o botão "Abrir o Rebrota" dos avisos. Vazio: o e-mail vai sem o botão.</summary>
    public string? EnderecoDoApp { get; init; }
    /// <summary>Tempo máximo de cada envio: o login espera o código sair.</summary>
    public int SegundosLimite { get; init; } = 10;

    public bool Ligado => !string.IsNullOrWhiteSpace(BrevoChave) && !string.IsNullOrWhiteSpace(Remetente);
}
