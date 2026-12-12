using System.Threading.RateLimiting;

namespace Rebrota.Api.Infrastructure;

/// <summary>
/// Freio do cadastro aberto (pedir acesso não pede login): poucas contas novas por IP a cada hora, e poucas buscas no
/// SICAR por produtor (o servidor é do governo). Na memória do servidor: reiniciar zera a contagem. Cópia do protótipo.
/// </summary>
public sealed class LimiteCadastro : IDisposable
{
    public const int ContasPorHora = 5;
    public const int BuscasPorHora = 30;

    private readonly PartitionedRateLimiter<string> limitador = PartitionedRateLimiter.Create<string, string>(chave =>
        RateLimitPartition.GetFixedWindowLimiter(chave, c => new FixedWindowRateLimiterOptions
        {
            PermitLimit = c.StartsWith("conta:", StringComparison.Ordinal) ? ContasPorHora : BuscasPorHora,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0,
        }));

    /// <summary>Mais uma conta nova deste IP (falso: chegou ao limite da hora).</summary>
    public bool Conta(string? ip) => Permitir("conta:" + (ip ?? "sem-ip"));

    /// <summary>Mais uma busca no SICAR deste usuário (falso: chegou ao limite da hora).</summary>
    public bool Busca(Guid usuarioId) => Permitir("busca:" + usuarioId);

    private bool Permitir(string chave)
    {
        using var permissao = limitador.AttemptAcquire(chave);
        return permissao.IsAcquired;
    }

    public void Dispose() => limitador.Dispose();
}
