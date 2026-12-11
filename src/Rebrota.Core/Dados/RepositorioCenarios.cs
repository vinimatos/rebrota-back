using Dapper;

namespace Rebrota.Core.Dados;

/// <summary>Um cenário guardado: as premissas (o endereço da simulação) e o resumo do que a conta disse no dia.</summary>
public sealed record CenarioGuardado(long Id, string Consulta, string Resumo, DateTimeOffset CriadoEm);

public sealed class RepositorioCenarios(FabricaConexao fabrica)
{
    public async Task<IReadOnlyList<CenarioGuardado>> ListarAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<CenarioGuardado>("""
            SELECT id, consulta, resumo, criado_em AS CriadoEm FROM cenario
            WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL ORDER BY criado_em DESC LIMIT 30
            """, new { fazendaId })];
    }

    public async Task GuardarAsync(Guid fazendaId, string consulta, string resumo, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("INSERT INTO cenario (fazenda_id, consulta, resumo, usuario_id) VALUES (@fazendaId, @consulta, @resumo, @usuarioId)",
            new { fazendaId, consulta, resumo, usuarioId });
    }

    public async Task<bool> TirarAsync(Guid fazendaId, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("UPDATE cenario SET cancelado_em = now() WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL",
            new { id, fazendaId }) == 1;
    }
}
