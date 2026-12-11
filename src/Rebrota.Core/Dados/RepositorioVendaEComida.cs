using System.Globalization;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>Vendas, reservas no campo (palma, capineira) e análises da água. Nada se apaga: sai com cancelado_em.</summary>
public sealed class RepositorioVendaEComida(FabricaConexao fabrica)
{
    // ------------------------------------------------------------------ vendas

    public async Task<IReadOnlyList<Venda>> VendasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Venda>("""
            SELECT v.id, v.lote_id AS LoteId, l.nome AS LoteNome, v.data, v.animais, v.peso_medio_kg AS PesoMedioKg, v.preco_arroba AS PrecoArroba,
                   v.valor, v.comprador, v.encerrou_lote AS EncerrouLote
            FROM venda v JOIN lote l ON l.id = v.lote_id
            WHERE v.fazenda_id = @fazendaId AND v.cancelado_em IS NULL
            ORDER BY v.data DESC, v.id DESC
            """, new { fazendaId })];
    }

    /// <summary>
    /// Grava a venda com o lote travado: vender todos encerra o lote ("vendido", fechando o lugar e o que ele come); vender
    /// parte baixa a quantidade (registrada como a edição do lote). O mesmo envio de novo não grava.
    /// </summary>
    /// <returns>Gravado, LoteEncerrado (vendeu todos), JaRegistrado ou LoteMudou (encerrado ou com menos animais no meio-tempo).</returns>
    public async Task<ResultadoSaude> RegistrarVendaAsync(Guid fazendaId, Guid loteId, DateOnly data, int animais, decimal? pesoMedioKg, decimal? precoArroba,
        decimal valor, string? comprador, Guid usuarioId, Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var quantidade = await conexao.QuerySingleOrDefaultAsync<int?>(
            "SELECT quantidade FROM lote WHERE id = @loteId AND fazenda_id = @fazendaId AND ativo FOR UPDATE", new { loteId, fazendaId }, transacao);
        if (envio is not null && await conexao.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM venda WHERE lote_id = @loteId AND envio = @envio)",
                new { loteId, envio }, transacao))
            return ResultadoSaude.JaRegistrado;
        if (quantidade is not { } qtd || animais > qtd) return ResultadoSaude.LoteMudou;
        var todos = animais == qtd;
        await conexao.ExecuteAsync("""
            INSERT INTO venda (fazenda_id, lote_id, data, animais, peso_medio_kg, preco_arroba, valor, comprador, encerrou_lote, usuario_id, envio)
            VALUES (@fazendaId, @loteId, @data, @animais, @pesoMedioKg, @precoArroba, @valor, @comprador, @todos, @usuarioId, @envio)
            """, new
        {
            fazendaId, loteId, data, animais, pesoMedioKg, precoArroba, valor,
            comprador = string.IsNullOrWhiteSpace(comprador) ? null : comprador.Trim(), todos, usuarioId, envio,
        }, transacao);
        if (todos)
        {
            await conexao.ExecuteAsync("UPDATE lote_local SET ate = greatest(@data, desde) WHERE lote_id = @loteId AND ate IS NULL", new { loteId, data }, transacao);
            await conexao.ExecuteAsync("UPDATE suplemento SET ate = greatest(@data, desde) WHERE lote_id = @loteId AND ate IS NULL", new { loteId, data }, transacao);
            await conexao.ExecuteAsync("UPDATE lote SET ativo = false, encerrado_em = @data, motivo_encerramento = 'vendido' WHERE id = @loteId",
                new { loteId, data }, transacao);
        }
        else
        {
            await conexao.ExecuteAsync("UPDATE lote SET quantidade = quantidade - @animais WHERE id = @loteId", new { loteId, animais }, transacao);
            await conexao.ExecuteAsync("""
                INSERT INTO lote_alteracao (lote_id, campo, antes, depois, data, usuario_id) VALUES (@loteId, 'quantidade', @antes, @depois, @data, @usuarioId)
                """, new
            {
                loteId, antes = qtd.ToString(CultureInfo.InvariantCulture), depois = (qtd - animais).ToString(CultureInfo.InvariantCulture), data, usuarioId,
            }, transacao);
        }
        await transacao.CommitAsync(cancelamento);
        return todos ? ResultadoSaude.LoteEncerrado : ResultadoSaude.Gravado;
    }

    // ------------------------------------------------------------------ reservas no campo

    /// <summary>As reservas ativas, com o que foi cortado desde a última estimativa.</summary>
    public async Task<IReadOnlyList<ReservaNoCampo>> ReservasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(long Id, string Tipo, string Nome, Guid? AreaId, string? AreaNome, decimal Toneladas, DateOnly EstimadoEm, decimal Cortado)>("""
            SELECT r.id, r.tipo, r.nome, r.area_id, a.nome, r.toneladas, r.estimado_em,
                   coalesce((SELECT sum(c.kg) FROM corte_reserva c WHERE c.reserva_id = r.id AND c.cancelado_em IS NULL AND c.data >= r.estimado_em), 0)
            FROM reserva_campo r LEFT JOIN area a ON a.id = r.area_id
            WHERE r.fazenda_id = @fazendaId AND r.cancelado_em IS NULL
            ORDER BY lower(r.nome)
            """, new { fazendaId });
        return [.. linhas.Select(l => new ReservaNoCampo(l.Id, ValoresBanco.DoBanco<TipoReserva>(l.Tipo), l.Nome, l.AreaId, l.AreaNome, l.Toneladas,
            l.EstimadoEm, l.Cortado))];
    }

    /// <summary>Os cortes que valem (para o estoque: cada corte é uma entrada sem custo).</summary>
    public async Task<IReadOnlyList<CorteDaReserva>> CortesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(long Id, long ReservaId, string Tipo, DateOnly Data, decimal Kg)>("""
            SELECT c.id, c.reserva_id, r.tipo, c.data, c.kg FROM corte_reserva c JOIN reserva_campo r ON r.id = c.reserva_id
            WHERE c.fazenda_id = @fazendaId AND c.cancelado_em IS NULL ORDER BY c.data DESC, c.id DESC
            """, new { fazendaId });
        return [.. linhas.Select(l => new CorteDaReserva(l.Id, l.ReservaId, ValoresBanco.DoBanco<TipoReserva>(l.Tipo), l.Data, l.Kg))];
    }

    public async Task<bool> CriarReservaAsync(Guid fazendaId, TipoReserva tipo, string nome, Guid? areaId, decimal toneladas, DateOnly estimadoEm, Guid usuarioId,
        Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO reserva_campo (fazenda_id, tipo, nome, area_id, toneladas, estimado_em, usuario_id, envio)
            VALUES (@fazendaId, @tipo, @nome, @areaId, @toneladas, @estimadoEm, @usuarioId, @envio)
            ON CONFLICT DO NOTHING
            """, new { fazendaId, tipo = tipo.Banco(), nome = nome.Trim(), areaId, toneladas, estimadoEm, usuarioId, envio }) == 1;
    }

    /// <summary>Nova estimativa: troca as toneladas e a data (os cortes de antes saem da conta da reserva).</summary>
    public async Task<bool> EstimarAsync(Guid fazendaId, long id, decimal toneladas, DateOnly estimadoEm, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE reserva_campo SET toneladas = @toneladas, estimado_em = @estimadoEm WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { id, fazendaId, toneladas, estimadoEm }) == 1;
    }

    /// <summary>Corte: baixa a reserva e entra no estoque. Falso quando este envio já tinha sido gravado.</summary>
    public async Task<bool> CortarAsync(Guid fazendaId, long reservaId, DateOnly data, decimal kg, Guid usuarioId, Guid? envio = null,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO corte_reserva (fazenda_id, reserva_id, data, kg, usuario_id, envio)
            SELECT @fazendaId, id, @data, @kg, @usuarioId, @envio FROM reserva_campo WHERE id = @reservaId AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            ON CONFLICT DO NOTHING
            """, new { fazendaId, reservaId, data, kg, usuarioId, envio }) == 1;
    }

    public async Task<bool> TirarReservaAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE reserva_campo SET cancelado_em = now(), cancelado_por = @usuarioId WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { id, fazendaId, usuarioId }) == 1;
    }

    // ------------------------------------------------------------------ análise da água

    public async Task<IReadOnlyList<AnaliseAgua>> AnalisesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(long Id, Guid? AreaId, long? EstruturaId, string Fonte, DateOnly Data, string? Laboratorio, string? Salinidade,
            decimal? Ph, decimal? Solidos, string Conclusao, string? Observacao)>("""
            SELECT n.id, n.area_id, n.estrutura_id, coalesce(a.nome, e.nome), n.data, n.laboratorio, n.salinidade, n.ph, n.solidos_mg_l, n.conclusao, n.observacao
            FROM analise_agua n LEFT JOIN area a ON a.id = n.area_id LEFT JOIN estrutura e ON e.id = n.estrutura_id
            WHERE n.fazenda_id = @fazendaId AND n.cancelado_em IS NULL
            ORDER BY n.data DESC, n.id DESC
            """, new { fazendaId });
        return [.. linhas.Select(l => new AnaliseAgua(l.Id, l.AreaId, l.EstruturaId, l.Fonte, l.Data, l.Laboratorio, l.Salinidade, l.Ph, l.Solidos,
            ValoresBanco.DoBanco<ConclusaoAgua>(l.Conclusao), l.Observacao))];
    }

    public async Task<bool> RegistrarAnaliseAsync(Guid fazendaId, Guid? areaId, long? estruturaId, DateOnly data, string? laboratorio, string? salinidade,
        decimal? ph, decimal? solidos, ConclusaoAgua conclusao, string? observacao, Guid usuarioId, Guid? envio = null, CancellationToken cancelamento = default)
    {
        static string? Limpo(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO analise_agua (fazenda_id, area_id, estrutura_id, data, laboratorio, salinidade, ph, solidos_mg_l, conclusao, observacao, usuario_id, envio)
            VALUES (@fazendaId, @areaId, @estruturaId, @data, @laboratorio, @salinidade, @ph, @solidos, @conclusao, @observacao, @usuarioId, @envio)
            ON CONFLICT DO NOTHING
            """, new
        {
            fazendaId, areaId, estruturaId, data, laboratorio = Limpo(laboratorio), salinidade = Limpo(salinidade), ph, solidos,
            conclusao = conclusao.Banco(), observacao = Limpo(observacao), usuarioId, envio,
        }) == 1;
    }

    public async Task<bool> ExcluirAnaliseAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE analise_agua SET cancelado_em = now(), cancelado_por = @usuarioId WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { id, fazendaId, usuarioId }) == 1;
    }
}
