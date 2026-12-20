using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// O aviso com o app fechado (Web Push): os navegadores inscritos e os avisos do sino que falta mandar. Quem recebe é quem
/// vê o aviso no sino (o dono e a equipe ativa; o aviso de uma pessoa só, só ela, como em <see cref="RepositorioNotificacoes"/>)
/// e marcou "Receber avisos do app no celular".
/// </summary>
public sealed class RepositorioAparelhos(FabricaConexao fabrica)
{
    /// <summary>Navegadores por pessoa: o mais antigo sai quando passa disso (troca de celular, navegador reinstalado).</summary>
    public const int MaximoPorPessoa = 10;

    /// <summary>O aviso que não saiu nesse tempo (rotina parada, push desligado) não sai mais: chegaria velho.</summary>
    public const int HorasParaMandar = 6;

    /// <summary>Grava a inscrição do navegador. O mesmo navegador numa conta nova passa a ser dela.</summary>
    public async Task RegistrarAsync(Guid usuarioId, string endpoint, string p256dh, string auth, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO aparelho_push (usuario_id, endpoint, p256dh, auth) VALUES (@usuarioId, @endpoint, @p256dh, @auth)
            ON CONFLICT (endpoint) DO UPDATE SET usuario_id = excluded.usuario_id, p256dh = excluded.p256dh, auth = excluded.auth,
                                                 registrado_em = now()
            """, new { usuarioId, endpoint, p256dh, auth }, transacao);
        await conexao.ExecuteAsync("""
            DELETE FROM aparelho_push WHERE usuario_id = @usuarioId AND id NOT IN (
              SELECT id FROM aparelho_push WHERE usuario_id = @usuarioId ORDER BY registrado_em DESC, id DESC LIMIT @maximo)
            """, new { usuarioId, maximo = MaximoPorPessoa }, transacao);
        await transacao.CommitAsync(cancelamento);
    }

    /// <summary>Tira a inscrição do navegador da pessoa (desmarcou a preferência ou saiu da conta).</summary>
    public async Task<bool> RemoverAsync(Guid usuarioId, string endpoint, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("DELETE FROM aparelho_push WHERE usuario_id = @usuarioId AND endpoint = @endpoint",
            new { usuarioId, endpoint }) == 1;
    }

    /// <summary>Tira a inscrição que o serviço de push diz que não existe mais.</summary>
    public async Task RemoverAsync(long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("DELETE FROM aparelho_push WHERE id = @id", new { id });
    }

    /// <summary>Os navegadores da pessoa (para a tela e os testes).</summary>
    public async Task<IReadOnlyList<AparelhoPush>> DaPessoaAsync(Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<AparelhoPush>("""
            SELECT id AS Id, usuario_id AS UsuarioId, endpoint AS Endpoint, p256dh AS P256dh, auth AS Auth
            FROM aparelho_push WHERE usuario_id = @usuarioId ORDER BY id
            """, new { usuarioId })];
    }

    /// <summary>
    /// Os avisos que falta mandar, do mais velho para o mais novo. Antes, marca como mandado o que passou de
    /// <see cref="HorasParaMandar"/> sem sair.
    /// </summary>
    public async Task<IReadOnlyList<AvisoParaMandar>> ParaMandarAsync(int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            UPDATE notificacao SET push_em = now()
            WHERE push_em IS NULL AND criada_em < now() - make_interval(hours => @horas)
            """, new { horas = HorasParaMandar });
        return [.. await conexao.QueryAsync<AvisoParaMandar>("""
            SELECT n.id AS Id, n.fazenda_id AS FazendaId, f.nome AS Fazenda, n.titulo AS Titulo, n.texto AS Texto, n.link AS Link,
                   n.usuario_id AS UsuarioId
            FROM notificacao n JOIN fazenda f ON f.id = n.fazenda_id
            WHERE n.push_em IS NULL
            ORDER BY n.id
            LIMIT @limite
            """, new { limite })];
    }

    /// <summary>Os navegadores de quem vê o aviso no sino e quer o aviso no celular.</summary>
    public async Task<IReadOnlyList<AparelhoPush>> DestinosAsync(AvisoParaMandar aviso, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<AparelhoPush>("""
            SELECT a.id AS Id, a.usuario_id AS UsuarioId, a.endpoint AS Endpoint, a.p256dh AS P256dh, a.auth AS Auth
            FROM aparelho_push a
            JOIN usuario u ON u.id = a.usuario_id AND u.ativo AND u.notificacoes
            JOIN fazenda f ON f.id = @fazendaId
            WHERE (f.usuario_id = u.id
                   OR EXISTS (SELECT 1 FROM fazenda_acesso fa WHERE fa.fazenda_id = f.id AND fa.usuario_id = u.id AND fa.removido_em IS NULL))
              AND (@para::uuid IS NULL
                   OR (u.id = @para
                       AND (f.usuario_id = u.id
                            OR EXISTS (SELECT 1 FROM fazenda_acesso fa WHERE fa.fazenda_id = f.id AND fa.usuario_id = u.id
                                         AND fa.removido_em IS NULL AND fa.papel = 'gerente'))))
            ORDER BY a.id
            """, new { fazendaId = aviso.FazendaId, para = aviso.UsuarioId })];
    }

    /// <summary>
    /// Marca o aviso como mandado antes de mandar: se duas rodadas (ou duas instâncias) pegarem o mesmo aviso, só uma manda.
    /// Mesmo o que não chegar a algum aparelho conta como mandado: o sino guarda, e o celular não toca duas vezes.
    /// </summary>
    public async Task<bool> ReservarAsync(long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("UPDATE notificacao SET push_em = now() WHERE id = @id AND push_em IS NULL", new { id }) == 1;
    }
}
