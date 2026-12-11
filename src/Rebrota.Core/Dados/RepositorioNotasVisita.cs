using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Anotações da visita (consulta_car_nota). O banco confere que só quem fez a consulta anota e não deixa alterar nem
/// apagar; o código do envio faz o reenvio do celular gravar uma vez só.
/// </summary>
public sealed class RepositorioNotasVisita(FabricaConexao fabrica)
{
    /// <summary>Grava a anotação; nula quando o mesmo envio já tinha chegado.</summary>
    public async Task<long?> GravarAsync(Guid consultaId, Guid usuarioId, Guid envio, string? texto, FotoRetorno? foto,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO consulta_car_nota (consulta_id, usuario_id, envio, texto, foto_tipo, foto)
            VALUES (@consultaId, @usuarioId, @envio, @texto, @tipo, @conteudo)
            ON CONFLICT (usuario_id, envio) DO NOTHING RETURNING id
            """, new { consultaId, usuarioId, envio, texto, tipo = foto?.Tipo, conteudo = foto?.Conteudo });
    }

    /// <summary>As anotações do relatório, da mais nova para a mais velha (sem a foto).</summary>
    public async Task<IReadOnlyList<NotaVisita>> DaConsultaAsync(Guid consultaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<NotaVisita>("""
            SELECT id, consulta_id, texto, foto IS NOT NULL AS tem_foto, criado_em
            FROM consulta_car_nota WHERE consulta_id = @consultaId ORDER BY criado_em DESC, id DESC
            """, new { consultaId })];
    }

    /// <summary>A foto de uma anotação desta consulta (nula: 404).</summary>
    public async Task<FotoRetorno?> FotoAsync(Guid consultaId, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<(string? Tipo, byte[]? Conteudo)>(
            "SELECT foto_tipo, foto FROM consulta_car_nota WHERE id = @id AND consulta_id = @consultaId", new { id, consultaId });
        return linha is { Tipo: { } tipo, Conteudo: { } conteudo } ? new FotoRetorno(tipo, conteudo) : null;
    }
}
