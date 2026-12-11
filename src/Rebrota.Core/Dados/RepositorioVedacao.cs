using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>Vedação de pasto. Uma aberta por área (índice único); lote que entra libera sozinho (gatilho); nada se apaga.</summary>
public sealed class RepositorioVedacao(FabricaConexao fabrica)
{
    private const string Colunas = """
        v.id, v.area_id AS AreaId, a.nome AS AreaNome, v.desde, v.dias, v.liberada_em AS LiberadaEm, v.liberada_por_lote AS LiberadaPorLote
        """;

    /// <summary>As vedações da área (a aberta primeiro, depois as mais recentes), sem as lançadas por engano.</summary>
    public async Task<IReadOnlyList<Vedacao>> DaAreaAsync(Guid areaId, int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Vedacao>($"""
            SELECT {Colunas} FROM vedacao v JOIN area a ON a.id = v.area_id
            WHERE v.area_id = @areaId AND v.cancelado_em IS NULL
            ORDER BY v.liberada_em IS NULL DESC, v.desde DESC, v.id DESC LIMIT @limite
            """, new { areaId, limite })];
    }

    /// <summary>As vedações abertas da fazenda, nas áreas ativas.</summary>
    public async Task<IReadOnlyList<Vedacao>> AbertasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Vedacao>($"""
            SELECT {Colunas} FROM vedacao v JOIN area a ON a.id = v.area_id
            WHERE v.fazenda_id = @fazendaId AND a.ativa AND v.liberada_em IS NULL AND v.cancelado_em IS NULL
            ORDER BY v.desde, a.nome
            """, new { fazendaId })];
    }

    /// <param name="envio">Código do formulário: enviado de novo, não grava outra vez.</param>
    /// <returns>O número da vedação; nulo quando este envio já tinha sido gravado ou a área já está vedada.</returns>
    public async Task<long?> VedarAsync(Guid fazendaId, Guid areaId, DateOnly desde, int? dias, Guid usuarioId, Guid? envio = null,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO vedacao (fazenda_id, area_id, desde, dias, usuario_id, envio)
            VALUES (@fazendaId, @areaId, @desde, @dias, @usuarioId, @envio)
            ON CONFLICT DO NOTHING RETURNING id
            """, new { fazendaId, areaId, desde, dias, usuarioId, envio });
    }

    /// <summary>Libera a vedação aberta da área no dia informado; falso se ela não estava aberta.</summary>
    public async Task<bool> LiberarAsync(Guid areaId, long id, DateOnly data, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE vedacao SET liberada_em = @data
            WHERE id = @id AND area_id = @areaId AND liberada_em IS NULL AND cancelado_em IS NULL AND desde <= @data
            """, new { areaId, id, data }) == 1;
    }

    /// <summary>Lançada por engano: sai da tela e da conta, e fica no banco.</summary>
    public async Task<bool> CancelarAsync(Guid areaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE vedacao SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE id = @id AND area_id = @areaId AND cancelado_em IS NULL
            """, new { areaId, id, usuarioId }) == 1;
    }
}
