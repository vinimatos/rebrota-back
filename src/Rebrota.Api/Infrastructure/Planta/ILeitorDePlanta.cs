using Rebrota.Core.Dominio;

namespace Rebrota.Api.Infrastructure.Planta;

/// <summary>
/// Como a leitura terminou: o JSON (no formato de <c>esquema-planta.json</c>) ou a falha. <c>Passageira</c>: o serviço
/// não respondeu agora (sobrecarga, limite, rede) e vale tentar de novo.
/// </summary>
public sealed record ResultadoDaLeitura(string? Json, FalhaPlanta? Falha, bool Passageira = false, string? Modelo = null)
{
    public static ResultadoDaLeitura Lida(string json, string? modelo) => new(json, null, false, modelo);
    public static ResultadoDaLeitura Falhou(FalhaPlanta falha, bool passageira = false) => new(null, falha, passageira);
}

/// <summary>Quem lê a planta (a API do Claude; nos testes, um leitor de mentira).</summary>
public interface ILeitorDePlanta
{
    bool Ligado { get; }

    /// <summary>Lê a foto (JPG, PNG, WebP) ou o PDF da planta.</summary>
    Task<ResultadoDaLeitura> LerAsync(string tipo, byte[] conteudo, CancellationToken cancelamento);
}

/// <summary>Sem a chave: não lê (o botão nem aparece).</summary>
public sealed class LeitorDePlantaDesligado : ILeitorDePlanta
{
    public bool Ligado => false;

    public Task<ResultadoDaLeitura> LerAsync(string tipo, byte[] conteudo, CancellationToken cancelamento) =>
        Task.FromResult(ResultadoDaLeitura.Falhou(FalhaPlanta.Indisponivel));
}
