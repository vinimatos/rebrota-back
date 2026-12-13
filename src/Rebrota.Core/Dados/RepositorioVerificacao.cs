using System.Security.Cryptography;
using Dapper;

namespace Rebrota.Core.Dados;

/// <summary>Como terminou a conferência de um código (<see cref="RepositorioVerificacao.ConferirCodigoAsync"/>).</summary>
public enum DesfechoCodigo
{
    Certo,
    Errado,
    /// <summary>Errado, e foi a última tentativa deste código: só um código novo serve.</summary>
    Esgotado,
    /// <summary>Não há código valendo: venceu, já foi usado, foi anulado por um mais novo ou nunca foi pedido.</summary>
    SemCodigo,
}

/// <summary>
/// Os envios de código recentes de uma pessoa: para o intervalo entre um e outro e o limite por janela.
/// <see cref="UltimoValendo"/>: o último ainda serve (nem usado, nem anulado, nem vencido).
/// </summary>
public sealed record EnviosRecentes(int Quantos, DateTimeOffset? Ultimo, bool UltimoValendo);

/// <summary>
/// Verificação em duas etapas (migration 0097): o código mandado por e-mail (tabela <c>codigo_verificacao</c>, só o
/// HMAC) e o aparelho confiável (tabela <c>aparelho_confiavel</c>, só o SHA-256 do token).
/// </summary>
public sealed class RepositorioVerificacao(FabricaConexao fabrica)
{
    public const string FinalidadeLogin = "login";

    /// <summary>Quantos códigos saíram desde <paramref name="desde"/> e quando saiu o último.</summary>
    public async Task<EnviosRecentes> EnviosDesdeAsync(Guid usuarioId, string finalidade, DateTimeOffset desde, DateTimeOffset agora,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var envios = await conexao.QuerySingleAsync<EnviosGravados>(new CommandDefinition("""
            SELECT count(*)::int AS quantos, max(criado_em) AS ultimo,
                   coalesce(bool_or(usado_em IS NULL AND anulado_em IS NULL AND expira_em > @agora)
                            FILTER (WHERE criado_em = (SELECT max(criado_em) FROM codigo_verificacao
                                                       WHERE usuario_id = @usuarioId AND finalidade = @finalidade)), false) AS ultimo_valendo
            FROM codigo_verificacao WHERE usuario_id = @usuarioId AND finalidade = @finalidade AND criado_em >= @desde
            """, new { usuarioId, finalidade, desde, agora }, cancellationToken: cancelamento));
        return new EnviosRecentes(envios.Quantos, envios.Ultimo, envios.UltimoValendo);
    }

    /// <summary>Grava o código novo e anula os anteriores que ainda valiam (só o último serve). Devolve o id.</summary>
    public async Task<Guid> CriarCodigoAsync(Guid usuarioId, string finalidade, string destino, byte[] codigoHash, DateTimeOffset agora,
        DateTimeOffset expiraEm, string? ip, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync(new CommandDefinition("""
            UPDATE codigo_verificacao SET anulado_em = @agora
            WHERE usuario_id = @usuarioId AND finalidade = @finalidade AND usado_em IS NULL AND anulado_em IS NULL
            """, new { usuarioId, finalidade, agora }, transacao, cancellationToken: cancelamento));
        var id = await conexao.ExecuteScalarAsync<Guid>(new CommandDefinition("""
            INSERT INTO codigo_verificacao (usuario_id, finalidade, destino, codigo_hash, criado_em, expira_em, ip)
            VALUES (@usuarioId, @finalidade, @destino, @codigoHash, @agora, @expiraEm, @ip)
            RETURNING id
            """, new { usuarioId, finalidade, destino, codigoHash, agora, expiraEm, ip = Cortar(ip, 64) }, transacao, cancellationToken: cancelamento));
        await transacao.CommitAsync(cancelamento);
        return id;
    }

    /// <summary>O e-mail não saiu: o código some (não conta no limite de envios nem fica valendo).</summary>
    public async Task ApagarCodigoAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync(new CommandDefinition("DELETE FROM codigo_verificacao WHERE id = @id", new { id }, cancellationToken: cancelamento));
    }

    /// <summary>
    /// Confere o código digitado com o último que vale. Certo: fica usado (uma vez só). Errado: conta a tentativa e, na
    /// última, anula o código. Tudo com a linha travada, para dois pedidos ao mesmo tempo não usarem o mesmo código.
    /// </summary>
    public async Task<(DesfechoCodigo Desfecho, string? Destino)> ConferirCodigoAsync(Guid usuarioId, string finalidade, byte[] codigoHash,
        DateTimeOffset agora, int maximoTentativas, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var codigo = await conexao.QuerySingleOrDefaultAsync<CodigoGravado>(new CommandDefinition("""
            SELECT id, codigo_hash, tentativas, destino FROM codigo_verificacao
            WHERE usuario_id = @usuarioId AND finalidade = @finalidade AND usado_em IS NULL AND anulado_em IS NULL AND expira_em > @agora
            ORDER BY criado_em DESC LIMIT 1
            FOR UPDATE
            """, new { usuarioId, finalidade, agora }, transacao, cancellationToken: cancelamento));

        (DesfechoCodigo, string?) desfecho;
        if (codigo is null)
            desfecho = (DesfechoCodigo.SemCodigo, null);
        else if (CryptographicOperations.FixedTimeEquals(codigo.CodigoHash, codigoHash))
        {
            await conexao.ExecuteAsync(new CommandDefinition("UPDATE codigo_verificacao SET usado_em = @agora WHERE id = @Id",
                new { agora, codigo.Id }, transacao, cancellationToken: cancelamento));
            desfecho = (DesfechoCodigo.Certo, codigo.Destino);
        }
        else
        {
            var esgotou = codigo.Tentativas + 1 >= maximoTentativas;
            await conexao.ExecuteAsync(new CommandDefinition("""
                UPDATE codigo_verificacao SET tentativas = tentativas + 1, anulado_em = CASE WHEN @esgotou THEN @agora END WHERE id = @Id
                """, new { agora, esgotou, codigo.Id }, transacao, cancellationToken: cancelamento));
            desfecho = (esgotou ? DesfechoCodigo.Esgotado : DesfechoCodigo.Errado, null);
        }

        await transacao.CommitAsync(cancelamento);
        return desfecho;
    }

    /// <summary>"Não pedir o código neste aparelho": grava o aparelho com o carimbo atual da pessoa.</summary>
    public async Task LembrarAparelhoAsync(Guid usuarioId, Guid carimbo, byte[] tokenHash, byte[] assinatura, DateTimeOffset agora,
        DateTimeOffset expiraEm, string? ip, string? aparelho, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync(new CommandDefinition("""
            INSERT INTO aparelho_confiavel (usuario_id, token_hash, carimbo, assinatura, criado_em, expira_em, ip, aparelho)
            VALUES (@usuarioId, @tokenHash, @carimbo, @assinatura, @agora, @expiraEm, @ip, @aparelho)
            """, new { usuarioId, tokenHash, carimbo, assinatura, agora, expiraEm, ip = Cortar(ip, 64), aparelho = Cortar(aparelho, 300) },
            cancellationToken: cancelamento));
    }

    /// <summary>
    /// O aparelho é confiável para esta pessoa: o token é dela, não venceu nem foi revogado, o navegador é o mesmo e o
    /// carimbo não mudou (senha trocada ou "encerrar as sessões" derruba todos). Marca o uso.
    /// </summary>
    public async Task<bool> AparelhoConfiavelAsync(Guid usuarioId, byte[] tokenHash, byte[] assinatura, DateTimeOffset agora,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(new CommandDefinition("""
            UPDATE aparelho_confiavel a SET ultimo_uso_em = @agora
            FROM usuario u
            WHERE a.token_hash = @tokenHash AND a.usuario_id = @usuarioId AND u.id = a.usuario_id AND u.carimbo = a.carimbo
              AND a.assinatura = @assinatura AND a.revogado_em IS NULL AND a.expira_em > @agora
            """, new { usuarioId, tokenHash, assinatura, agora }, cancellationToken: cancelamento)) == 1;
    }

    /// <summary>Apaga os códigos com mais de 30 dias e os aparelhos vencidos há mais de 6 meses; devolve quantos saíram.</summary>
    public async Task<int> ApagarAntigosAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(new CommandDefinition(
            "DELETE FROM codigo_verificacao WHERE criado_em < now() - interval '30 days'", cancellationToken: cancelamento))
            + await conexao.ExecuteAsync(new CommandDefinition(
                "DELETE FROM aparelho_confiavel WHERE expira_em < now() - interval '6 months'", cancellationToken: cancelamento));
    }

    private static string? Cortar(string? valor, int tamanho) => valor is { Length: > 0 } v && v.Length > tamanho ? v[..tamanho] : valor;

    private sealed class EnviosGravados
    {
        public int Quantos { get; init; }
        public DateTimeOffset? Ultimo { get; init; }
        public bool UltimoValendo { get; init; }
    }

    private sealed class CodigoGravado
    {
        public Guid Id { get; init; }
        public byte[] CodigoHash { get; init; } = [];
        public int Tentativas { get; init; }
        public string Destino { get; init; } = "";
    }
}
