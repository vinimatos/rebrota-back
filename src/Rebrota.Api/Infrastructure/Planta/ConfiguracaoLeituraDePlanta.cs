namespace Rebrota.Api.Infrastructure.Planta;

/// <summary>
/// Seção "LeituraDePlanta": a leitura da planta do projeto pela API do Claude. A chave (<c>LeituraDePlanta__Chave</c>) vem
/// só do ambiente, nunca do appsettings. Sem ela, o botão "Pela planta do projeto" não aparece e a rota responde que a
/// leitura não está ligada.
/// </summary>
public sealed class ConfiguracaoLeituraDePlanta
{
    public const string Secao = "LeituraDePlanta";

    public string? Chave { get; init; }
    /// <summary>Endereço da API de mensagens (troca só em teste).</summary>
    public string Endereco { get; init; } = "https://api.anthropic.com/v1/messages";
    public string Modelo { get; init; } = "claude-opus-5-5";
    /// <summary>Quanto o modelo pensa antes de responder (low, medium, high, xhigh, max). A planta pede atenção: high.</summary>
    public string Esforco { get; init; } = "high";
    /// <summary>Teto da resposta (a leitura de um curral grande passa de 20 mil).</summary>
    public int MaximoDeTokens { get; init; } = 64000;
    /// <summary>Tempo máximo de uma leitura.</summary>
    public int MinutosLimite { get; init; } = 15;
    /// <summary>Quantas plantas são lidas ao mesmo tempo.</summary>
    public int AoMesmoTempo { get; init; } = 2;

    public bool Ligado => !string.IsNullOrWhiteSpace(Chave);
}
