using Dapper;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// Avisos do mercado: quem pediu (<c>mercado_aviso_pedido</c>, por pessoa e fazenda; parar grava a data) e o preço
/// guardado de cada lote (<c>mercado_aviso_lote</c>). Recebe só quem pediu e ainda é o dono ou gerente da fazenda.
/// </summary>
public sealed class RepositorioAvisosDoMercado(FabricaConexao fabrica)
{
    /// <summary>O pedido que vale e ainda é de quem pode receber (o dono ou um gerente ativo).</summary>
    private const string PedidoQueVale = """
        p.parado_em IS NULL
        AND (EXISTS (SELECT 1 FROM fazenda f WHERE f.id = p.fazenda_id AND f.usuario_id = p.usuario_id)
             OR EXISTS (SELECT 1 FROM fazenda_acesso fa WHERE fa.fazenda_id = p.fazenda_id AND fa.usuario_id = p.usuario_id
                          AND fa.removido_em IS NULL AND fa.papel = 'gerente'))
        """;

    /// <summary>Desde quando a pessoa recebe os avisos da fazenda (nulo: não pediu, parou ou não pode receber).</summary>
    public async Task<DateTimeOffset?> PedidoEmAsync(Guid fazendaId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<DateTimeOffset?>($"""
            SELECT p.pedido_em FROM mercado_aviso_pedido p
            WHERE p.fazenda_id = @fazendaId AND p.usuario_id = @usuarioId AND {PedidoQueVale}
            """, new { fazendaId, usuarioId });
    }

    /// <summary>
    /// Grava o pedido (falso: já pedido, ou a pessoa não é o dono nem gerente). Se ninguém mais recebe os avisos da
    /// fazenda, os preços guardados dos lotes saem: o primeiro aviso compara com o preço de agora, não com o de meses atrás.
    /// </summary>
    public async Task<bool> PedirAsync(Guid fazendaId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync("SELECT 1 FROM fazenda WHERE id = @fazendaId FOR UPDATE", new { fazendaId }, transacao);
        var outros = await conexao.ExecuteScalarAsync<bool>($"""
            SELECT EXISTS (SELECT 1 FROM mercado_aviso_pedido p WHERE p.fazenda_id = @fazendaId AND {PedidoQueVale})
            """, new { fazendaId }, transacao);
        var gravou = await conexao.ExecuteAsync("""
            INSERT INTO mercado_aviso_pedido (fazenda_id, usuario_id)
            SELECT @fazendaId, @usuarioId
            WHERE EXISTS (SELECT 1 FROM fazenda f WHERE f.id = @fazendaId AND f.usuario_id = @usuarioId)
               OR EXISTS (SELECT 1 FROM fazenda_acesso fa WHERE fa.fazenda_id = @fazendaId AND fa.usuario_id = @usuarioId
                            AND fa.removido_em IS NULL AND fa.papel = 'gerente')
            ON CONFLICT (fazenda_id, usuario_id) WHERE parado_em IS NULL DO NOTHING
            """, new { fazendaId, usuarioId }, transacao) > 0;
        if (gravou && !outros)
            await conexao.ExecuteAsync("DELETE FROM mercado_aviso_lote WHERE fazenda_id = @fazendaId", new { fazendaId }, transacao);
        await transacao.CommitAsync(cancelamento);
        return gravou;
    }

    /// <summary>Para os avisos da pessoa na fazenda (falso: ela não recebia).</summary>
    public async Task<bool> PararAsync(Guid fazendaId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE mercado_aviso_pedido SET parado_em = now()
            WHERE fazenda_id = @fazendaId AND usuario_id = @usuarioId AND parado_em IS NULL
            """, new { fazendaId, usuarioId }) > 0;
    }

    /// <summary>As fazendas com alguém para receber os avisos.</summary>
    public async Task<IReadOnlyList<Guid>> FazendasAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Guid>($"""
            SELECT DISTINCT p.fazenda_id FROM mercado_aviso_pedido p WHERE {PedidoQueVale}
            """)];
    }

    /// <summary>Quem recebe os avisos da fazenda.</summary>
    public async Task<IReadOnlyList<Guid>> DestinatariosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Guid>($"""
            SELECT p.usuario_id FROM mercado_aviso_pedido p WHERE p.fazenda_id = @fazendaId AND {PedidoQueVale} ORDER BY p.pedido_em
            """, new { fazendaId })];
    }

    /// <summary>O preço guardado de cada lote da fazenda.</summary>
    public async Task<IReadOnlyDictionary<Guid, BaseDoLote>> BasesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<BaseDoLote>("""
            SELECT lote_id, preco_base AS preco, base_em AS desde, avisado_em FROM mercado_aviso_lote WHERE fazenda_id = @fazendaId
            """, new { fazendaId });
        return linhas.ToDictionary(b => b.LoteId);
    }

    /// <summary>Grava a rodada: os lotes novos ganham a primeira base; os avisados, o preço de hoje e a data do aviso.</summary>
    public async Task GravarRodadaAsync(Guid fazendaId, RodadaDosAvisos rodada, DateOnly hoje, CancellationToken cancelamento = default)
    {
        if (rodada.Bases.Count == 0 && rodada.Avisos.Count == 0) return;
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        foreach (var (loteId, preco) in rodada.Bases)
            await conexao.ExecuteAsync("""
                INSERT INTO mercado_aviso_lote (lote_id, fazenda_id, preco_base, base_em)
                SELECT @loteId, @fazendaId, @preco, @hoje WHERE EXISTS (SELECT 1 FROM lote WHERE id = @loteId AND fazenda_id = @fazendaId)
                ON CONFLICT (lote_id) DO NOTHING
                """, new { loteId, fazendaId, preco, hoje }, transacao);
        foreach (var a in rodada.Avisos)
            await conexao.ExecuteAsync("""
                UPDATE mercado_aviso_lote SET preco_base = @preco, base_em = @hoje, avisado_em = @hoje
                WHERE lote_id = @loteId AND fazenda_id = @fazendaId
                """, new { loteId = a.LoteId, fazendaId, preco = a.Preco, hoje }, transacao);
        await transacao.CommitAsync(cancelamento);
    }
}
