using Dapper;

namespace Rebrota.Core.Dados;

/// <summary>
/// As situações que o sino já avisou e ainda não passaram (pasto seco, represa baixa: <c>ServicoAvisosDoSino</c>). Enquanto o
/// item está aberto, a rodada de hora em hora não avisa de novo; ele fecha quando a situação passa de verdade.
/// </summary>
public sealed class RepositorioAvisosEmAberto(FabricaConexao fabrica)
{
    /// <summary>Os itens em aberto da fazenda.</summary>
    public async Task<IReadOnlyList<string>> AbertosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<string>("SELECT item FROM aviso_em_aberto WHERE fazenda_id = @fazendaId", new { fazendaId })];
    }

    /// <summary>Abre os itens avisados agora e fecha os que passaram, numa transação só.</summary>
    public async Task AtualizarAsync(Guid fazendaId, IEnumerable<string> abrir, IEnumerable<string> fechar, DateOnly desde,
        CancellationToken cancelamento = default)
    {
        var abertos = abrir.ToArray();
        var fechados = fechar.ToArray();
        if (abertos.Length == 0 && fechados.Length == 0) return;
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        if (fechados.Length > 0)
            await conexao.ExecuteAsync("DELETE FROM aviso_em_aberto WHERE fazenda_id = @fazendaId AND item = ANY(@fechados::text[])",
                new { fazendaId, fechados }, transacao);
        if (abertos.Length > 0)
            await conexao.ExecuteAsync("""
                INSERT INTO aviso_em_aberto (fazenda_id, item, desde)
                SELECT @fazendaId, i, @desde FROM unnest(@abertos::text[]) AS i
                ON CONFLICT (fazenda_id, item) DO NOTHING
                """, new { fazendaId, abertos, desde }, transacao);
        await transacao.CommitAsync(cancelamento);
    }
}
