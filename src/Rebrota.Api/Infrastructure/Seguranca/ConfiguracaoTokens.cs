namespace Rebrota.Api.Infrastructure.Seguranca;

/// <summary>
/// Seção "Tokens" da configuração. A chave (Tokens__Chave) vem só do ambiente ou do user-secrets, nunca do
/// appsettings: sem ela a API não sobe.
/// </summary>
public sealed class ConfiguracaoTokens
{
    public const string Secao = "Tokens";

    public string Emissor { get; init; } = "rebrota-api";
    public string Publico { get; init; } = "rebrota";
    /// <summary>Chave HMAC-SHA256 do token de acesso: pelo menos 32 caracteres.</summary>
    public string Chave { get; init; } = "";
    /// <summary>Token de acesso curto: um token copiado vale pouco tempo (o app renova sozinho).</summary>
    public int MinutosAcesso { get; init; } = 30;
    /// <summary>Token de renovação: como o "lembrar de mim" do protótipo, 60 dias desde a última renovação.</summary>
    public int DiasRenovacao { get; init; } = 60;

    public const int TamanhoMinimoChave = 32;
}
