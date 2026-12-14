using Dapper;

namespace Rebrota.Core.Dados;

/// <summary>Quem recebe por e-mail um aviso do estoque: o nome (o e-mail fala pelo primeiro nome) e o endereço.</summary>
public sealed record DestinoDoAviso(Guid UsuarioId, string Nome, string Email);

/// <summary>
/// Os avisos do estoque por e-mail (<c>estoque_aviso_email</c>): cada pessoa pede para si, por fazenda; parar grava a
/// data. Recebe só quem pediu, ainda é o dono ou da equipe ativa da fazenda e tem e-mail na conta.
/// </summary>
public sealed class RepositorioAvisosDoEstoque(FabricaConexao fabrica)
{
    /// <summary>O pedido que vale: não parado e de quem ainda é da fazenda.</summary>
    private const string PedidoQueVale = """
        p.parado_em IS NULL
        AND (EXISTS (SELECT 1 FROM fazenda f WHERE f.id = p.fazenda_id AND f.usuario_id = p.usuario_id)
             OR EXISTS (SELECT 1 FROM fazenda_acesso fa WHERE fa.fazenda_id = p.fazenda_id AND fa.usuario_id = p.usuario_id
                          AND fa.removido_em IS NULL))
        """;

    /// <summary>Se a pessoa recebe os avisos do estoque da fazenda por e-mail.</summary>
    public async Task<bool> PediuAsync(Guid fazendaId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>($"""
            SELECT EXISTS (SELECT 1 FROM estoque_aviso_email p WHERE p.fazenda_id = @fazendaId AND p.usuario_id = @usuarioId AND {PedidoQueVale})
            """, new { fazendaId, usuarioId });
    }

    /// <summary>Grava o pedido (falso: já pedido, ou a pessoa não é da fazenda).</summary>
    public async Task<bool> PedirAsync(Guid fazendaId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO estoque_aviso_email (fazenda_id, usuario_id)
            SELECT @fazendaId, @usuarioId
            WHERE EXISTS (SELECT 1 FROM fazenda f WHERE f.id = @fazendaId AND f.usuario_id = @usuarioId)
               OR EXISTS (SELECT 1 FROM fazenda_acesso fa WHERE fa.fazenda_id = @fazendaId AND fa.usuario_id = @usuarioId AND fa.removido_em IS NULL)
            ON CONFLICT (fazenda_id, usuario_id) WHERE parado_em IS NULL DO NOTHING
            """, new { fazendaId, usuarioId }) > 0;
    }

    /// <summary>Para os e-mails da pessoa na fazenda (falso: ela não recebia).</summary>
    public async Task<bool> PararAsync(Guid fazendaId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE estoque_aviso_email SET parado_em = now()
            WHERE fazenda_id = @fazendaId AND usuario_id = @usuarioId AND parado_em IS NULL
            """, new { fazendaId, usuarioId }) > 0;
    }

    /// <summary>Quem recebe os avisos da fazenda por e-mail agora (com e-mail na conta e a conta ativa).</summary>
    public async Task<IReadOnlyList<DestinoDoAviso>> DestinatariosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<DestinoDoAviso>($"""
            SELECT u.id AS usuario_id, u.nome, u.email FROM estoque_aviso_email p JOIN usuario u ON u.id = p.usuario_id
            WHERE p.fazenda_id = @fazendaId AND {PedidoQueVale} AND u.ativo AND u.email IS NOT NULL
            ORDER BY p.pedido_em
            """, new { fazendaId })];
    }
}
