using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application;

/// <summary>Quem faz a requisição, lido do token (o equivalente do IUserContext do ClinicCloud).</summary>
public interface IUsuarioAtual
{
    bool Autenticado { get; }
    /// <summary>Guid.Empty fora de uma requisição autenticada.</summary>
    Guid Id { get; }
    string Nome { get; }
    bool Produtor { get; }
    bool Admin { get; }
    /// <summary>Responsável pela ferramenta: vê tudo e grava em nome do dono, com a trilha.</summary>
    bool Suporte { get; }
    /// <summary>Técnico de campo ou agente de crédito.</summary>
    bool Profissional { get; }
    bool AgenteDeCredito { get; }
    /// <summary>Para as regras de acesso do Core (<see cref="RegrasDeAcesso"/>).</summary>
    QuemPede QuemPede { get; }
    /// <summary>IP real (depois do proxy) e o aparelho (User-Agent), para o histórico de acessos.</summary>
    string? Ip { get; }
    string? Aparelho { get; }
}
