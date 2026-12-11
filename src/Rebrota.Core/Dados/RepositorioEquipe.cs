using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>A equipe da fazenda (gerente, vaqueiro). Nada se apaga: quem sai fica com removido_em.</summary>
public sealed class RepositorioEquipe(FabricaConexao fabrica)
{
    public async Task<IReadOnlyList<MembroDaEquipe>> ListarAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(long Id, Guid UsuarioId, string Nome, string Login, string Papel)>("""
            SELECT fa.id, fa.usuario_id, u.nome, u.login, fa.papel
            FROM fazenda_acesso fa JOIN usuario u ON u.id = fa.usuario_id
            WHERE fa.fazenda_id = @fazendaId AND fa.removido_em IS NULL
            ORDER BY lower(u.nome)
            """, new { fazendaId });
        return [.. linhas.Select(l => new MembroDaEquipe(l.Id, l.UsuarioId, l.Nome, l.Login, ValoresBanco.DoBanco<PapelEquipe>(l.Papel)))];
    }

    /// <summary>
    /// O papel do usuário na fazenda do {id} da rota, que pode ser a fazenda, um lote, um animal ou uma área dela (nulo: não
    /// é da equipe dessa fazenda).
    /// </summary>
    public async Task<PapelEquipe?> PapelAsync(Guid usuarioId, Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var papel = await conexao.ExecuteScalarAsync<string?>("""
            SELECT fa.papel FROM fazenda_acesso fa
            WHERE fa.usuario_id = @usuarioId AND fa.removido_em IS NULL AND fa.fazenda_id IN (
              SELECT @id UNION ALL SELECT fazenda_id FROM lote WHERE id = @id UNION ALL SELECT fazenda_id FROM animal WHERE id = @id
              UNION ALL SELECT fazenda_id FROM area WHERE id = @id)
            LIMIT 1
            """, new { usuarioId, id });
        return papel is null ? null : ValoresBanco.DoBanco<PapelEquipe>(papel);
    }

    /// <summary>
    /// Põe o usuário na equipe. Falso quando ele já é da equipe; o banco recusa o dono, administradores e o suporte
    /// (<see cref="PostgresException"/> com check_violation).
    /// </summary>
    public async Task<bool> AdicionarAsync(Guid fazendaId, Guid usuarioId, PapelEquipe papel, Guid porQuem, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO fazenda_acesso (fazenda_id, usuario_id, papel, criado_por) VALUES (@fazendaId, @usuarioId, @papel, @porQuem)
            ON CONFLICT DO NOTHING
            """, new { fazendaId, usuarioId, papel = papel.Banco(), porQuem }) == 1;
    }

    /// <summary>
    /// As fazendas que o usuário usa, como dono ou na equipe (com o papel e desde quando), para o painel de suporte mostrar
    /// e mudar o vínculo a partir do acesso.
    /// </summary>
    public async Task<IReadOnlyList<FazendaDoUsuario>> FazendasDoUsuarioAsync(Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid FazendaId, string Nome, string Municipio, string Uf, long? AcessoId, string? Papel, DateTime? Desde)>("""
            SELECT id, nome, municipio, uf, acesso_id, papel, desde FROM (
              SELECT f.id, f.nome, f.municipio, f.uf, NULL::bigint AS acesso_id, NULL::text AS papel, NULL::timestamptz AS desde
              FROM fazenda f WHERE f.usuario_id = @usuarioId
              UNION ALL
              SELECT f.id, f.nome, f.municipio, f.uf, fa.id, fa.papel, fa.criado_em
              FROM fazenda_acesso fa JOIN fazenda f ON f.id = fa.fazenda_id
              WHERE fa.usuario_id = @usuarioId AND fa.removido_em IS NULL) v
            ORDER BY acesso_id IS NOT NULL, lower(nome)
            """, new { usuarioId });
        return [.. linhas.Select(l => new FazendaDoUsuario(l.FazendaId, l.Nome, l.Municipio, l.Uf, l.AcessoId,
            l.Papel is null ? null : ValoresBanco.DoBanco<PapelEquipe>(l.Papel),
            l.Desde is { } d ? new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)) : null))];
    }

    /// <summary>
    /// Troca o papel de quem já é da equipe. Nada se apaga: a linha de agora sai (removido_em) e entra uma nova com o outro
    /// papel, na mesma transação, e a tabela guarda desde quando era cada um. Falso quando o vínculo não está mais ativo ou o
    /// papel já é esse.
    /// </summary>
    public async Task<bool> TrocarPapelAsync(long id, PapelEquipe papel, Guid porQuem, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var atual = await conexao.QuerySingleOrDefaultAsync<(Guid FazendaId, Guid UsuarioId)?>("""
            UPDATE fazenda_acesso SET removido_em = now(), removido_por = @porQuem
            WHERE id = @id AND removido_em IS NULL AND papel <> @papel
            RETURNING fazenda_id, usuario_id
            """, new { id, papel = papel.Banco(), porQuem }, transacao);
        if (atual is not { } a) return false;
        await conexao.ExecuteAsync("""
            INSERT INTO fazenda_acesso (fazenda_id, usuario_id, papel, criado_por) VALUES (@FazendaId, @UsuarioId, @papel, @porQuem)
            """, new { a.FazendaId, a.UsuarioId, papel = papel.Banco(), porQuem }, transacao);
        await transacao.CommitAsync(cancelamento);
        return true;
    }

    /// <summary>Tira da equipe (a pessoa perde o acesso à fazenda; o que ela lançou fica, com ela como autora).</summary>
    public async Task<bool> RemoverAsync(Guid fazendaId, long id, Guid porQuem, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE fazenda_acesso SET removido_em = now(), removido_por = @porQuem
            WHERE id = @id AND fazenda_id = @fazendaId AND removido_em IS NULL
            """, new { fazendaId, id, porQuem }) == 1;
    }
}
