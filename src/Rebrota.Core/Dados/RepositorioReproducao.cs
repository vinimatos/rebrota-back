using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// A estação de monta e o diagnóstico de prenhez. Lançado por engano sai com cancelado_em (nunca se apaga); o mesmo
/// envio grava uma vez só. O banco recusa estação que cruza com outra e exame antes de 30 dias da estação.
/// </summary>
public sealed class RepositorioReproducao(FabricaConexao fabrica)
{
    /// <summary>As estações que valem, a mais nova primeiro.</summary>
    public async Task<IReadOnlyList<EstacaoMonta>> EstacoesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<EstacaoMonta>("""
            SELECT id, inicio, fim FROM estacao_monta WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL ORDER BY inicio DESC
            """, new { fazendaId })];
    }

    /// <summary>Os exames que valem da fazenda.</summary>
    public async Task<IReadOnlyList<DiagnosticoPrenhez>> ExamesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<DiagnosticoPrenhez>("""
            SELECT id, lote_id AS LoteId, estacao_id AS EstacaoId, data, examinadas, prenhes, prenhes_cedo AS Cedo, prenhes_meio AS Meio,
                   prenhes_tarde AS Tarde
            FROM diagnostico_prenhez WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL ORDER BY data, id
            """, new { fazendaId })];
    }

    /// <summary>Os lotes de vacas e novilhas ativos e os que têm exame que vale (mesmo encerrados ou de outra categoria).</summary>
    public async Task<IReadOnlyList<LoteDeMatrizes>> LotesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<LoteDeMatrizes>("""
            SELECT l.id, l.nome, CASE WHEN l.ativo THEN l.quantidade ELSE 0 END AS Quantidade
            FROM lote l
            WHERE l.fazenda_id = @fazendaId
              AND ((l.ativo AND l.categoria IN ('vaca', 'novilha'))
                OR EXISTS (SELECT 1 FROM diagnostico_prenhez d WHERE d.lote_id = l.id AND d.cancelado_em IS NULL))
            ORDER BY l.nome
            """, new { fazendaId })];
    }

    /// <returns>O número da estação; nulo quando este envio já tinha sido gravado ou ela cruza com outra.</returns>
    public async Task<long?> RegistrarEstacaoAsync(Guid fazendaId, DateOnly inicio, DateOnly fim, Guid usuarioId, Guid? envio,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            return await conexao.ExecuteScalarAsync<long?>("""
                INSERT INTO estacao_monta (fazenda_id, inicio, fim, usuario_id, envio) VALUES (@fazendaId, @inicio, @fim, @usuarioId, @envio)
                ON CONFLICT DO NOTHING RETURNING id
                """, new { fazendaId, inicio, fim, usuarioId, envio });
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return null;
        }
    }

    /// <summary>Este envio já marcou uma estação (o reenvio do celular é conferido antes, para não cruzar com ela mesma).</summary>
    public async Task<bool> EstacaoJaGravadaAsync(Guid fazendaId, Guid envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM estacao_monta WHERE fazenda_id = @fazendaId AND envio = @envio)", new { fazendaId, envio });
    }

    /// <summary>Corrige as datas no lugar. Falso: não é da fazenda, cruza com outra ou deixaria um exame antes do tempo.</summary>
    public async Task<bool> CorrigirEstacaoAsync(Guid fazendaId, long id, DateOnly inicio, DateOnly fim, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            return await conexao.ExecuteAsync("""
                UPDATE estacao_monta SET inicio = @inicio, fim = @fim WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
                """, new { fazendaId, id, inicio, fim }) == 1;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return false;
        }
    }

    /// <returns>O número do exame; nulo quando este envio já tinha sido gravado.</returns>
    public async Task<long?> RegistrarExameAsync(Guid fazendaId, Guid loteId, long estacaoId, DateOnly data, int examinadas, int prenhes, int? cedo,
        int? meio, int? tarde, Guid usuarioId, Guid? envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO diagnostico_prenhez (fazenda_id, lote_id, estacao_id, data, examinadas, prenhes, prenhes_cedo, prenhes_meio, prenhes_tarde,
                                             usuario_id, envio)
            VALUES (@fazendaId, @loteId, @estacaoId, @data, @examinadas, @prenhes, @cedo, @meio, @tarde, @usuarioId, @envio)
            ON CONFLICT DO NOTHING RETURNING id
            """, new { fazendaId, loteId, estacaoId, data, examinadas, prenhes, cedo, meio, tarde, usuarioId, envio });
    }

    /// <summary>Lançado por engano: sai da tela e da conta, e fica no banco.</summary>
    public async Task<bool> AnularExameAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE diagnostico_prenhez SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { fazendaId, id, usuarioId }) == 1;
    }
}
