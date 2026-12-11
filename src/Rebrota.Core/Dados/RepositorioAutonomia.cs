using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>A autonomia mostrada em cada dia (uma por dia e por fazenda), para comparar depois com o que aconteceu.</summary>
public sealed record EstimativaAutonomia(DateOnly Data, DateOnly? ComidaDe, DateOnly? ComidaAte, string? ComidaPrimeiro,
    DateOnly? AguaDe, DateOnly? AguaAte, string? AguaPrimeiro);

public sealed class RepositorioAutonomia(FabricaConexao fabrica)
{
    /// <summary>Guarda a autonomia de hoje (se a conta mudar no mesmo dia, fica a última).</summary>
    public async Task GravarAsync(Guid fazendaId, DateOnly hoje, AutonomiaDaFazenda a, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO estimativa_autonomia (fazenda_id, data, comida_de, comida_ate, comida_primeiro, agua_de, agua_ate, agua_primeiro)
            VALUES (@fazendaId, @hoje, @comidaDe, @comidaAte, @comidaPrimeiro, @aguaDe, @aguaAte, @aguaPrimeiro)
            ON CONFLICT (fazenda_id, data) DO UPDATE SET comida_de = excluded.comida_de, comida_ate = excluded.comida_ate,
              comida_primeiro = excluded.comida_primeiro, agua_de = excluded.agua_de, agua_ate = excluded.agua_ate,
              agua_primeiro = excluded.agua_primeiro, gravado_em = now()
            """, new
        {
            fazendaId, hoje, comidaDe = a.Comida?.De, comidaAte = a.Comida?.Ate, comidaPrimeiro = a.Comida?.Nome,
            aguaDe = a.Agua?.De, aguaAte = a.Agua?.Ate, aguaPrimeiro = a.Agua?.Nome,
        });
    }

    /// <summary>As últimas estimativas guardadas, da mais nova para a mais antiga.</summary>
    public async Task<IReadOnlyList<EstimativaAutonomia>> UltimasAsync(Guid fazendaId, int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<EstimativaAutonomia>("""
            SELECT data, comida_de AS ComidaDe, comida_ate AS ComidaAte, comida_primeiro AS ComidaPrimeiro, agua_de AS AguaDe, agua_ate AS AguaAte,
                   agua_primeiro AS AguaPrimeiro
            FROM estimativa_autonomia WHERE fazenda_id = @fazendaId ORDER BY data DESC LIMIT @limite
            """, new { fazendaId, limite })];
    }
}
