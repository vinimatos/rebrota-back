using Dapper;

namespace Rebrota.Core.Dados;

/// <summary>Como terminou um pedido de renovação do login (<see cref="RepositorioSessoesApi.RenovarAsync"/>).</summary>
public enum DesfechoRenovacao
{
    Renovada,
    /// <summary>Token que nunca foi emitido (ou de outro banco).</summary>
    Desconhecida,
    /// <summary>A pessoa saiu, ou a sessão terminou por reuso ou troca do carimbo.</summary>
    Encerrada,
    Vencida,
    /// <summary>Token já usado que voltou: alguém o copiou. Todas as sessões da mesma entrada terminam.</summary>
    Reusada,
    /// <summary>Senha trocada, acesso desativado ou "encerrar as sessões": o carimbo do usuário mudou.</summary>
    CarimboTrocado,
}

/// <summary>
/// Resultado da renovação. O usuário vem quando renovou e, só para o log, no reuso; nos dois casos de recusa a API não
/// abre sessão.
/// </summary>
public sealed record RenovacaoDaSessao(DesfechoRenovacao Desfecho, Guid? UsuarioId = null);

/// <summary>
/// Sessões da API (tabela <c>sessao_api</c>, migration 0096): o token de renovação, gravado só como hash, com rotação a
/// cada uso. O token de acesso (JWT) não passa por aqui.
/// </summary>
public sealed class RepositorioSessoesApi(FabricaConexao fabrica)
{
    /// <summary>Abre uma sessão nova (uma entrada com login e senha): família nova.</summary>
    public async Task CriarAsync(Guid usuarioId, Guid carimbo, byte[] tokenHash, DateTimeOffset agora, DateTimeOffset expiraEm, string? ip,
        string? aparelho, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync(new CommandDefinition("""
            INSERT INTO sessao_api (usuario_id, token_hash, carimbo, familia, criada_em, expira_em, ip, aparelho)
            VALUES (@usuarioId, @tokenHash, @carimbo, gen_random_uuid(), @agora, @expiraEm, @ip, @aparelho)
            """, new { usuarioId, tokenHash, carimbo, agora, expiraEm, ip = Cortar(ip, 64), aparelho = Cortar(aparelho, 300) },
            cancellationToken: cancelamento));
    }

    /// <summary>
    /// Troca o token de renovação por um novo, na mesma família. O antigo fica marcado como usado; se ele voltar,
    /// a família inteira termina (<see cref="DesfechoRenovacao.Reusada"/>). Tudo numa transação, com a linha travada,
    /// para dois pedidos ao mesmo tempo com o mesmo token não renovarem os dois.
    /// </summary>
    public async Task<RenovacaoDaSessao> RenovarAsync(byte[] tokenHash, byte[] novoHash, DateTimeOffset agora, DateTimeOffset novaExpiracao,
        string? ip, string? aparelho, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var sessao = await conexao.QuerySingleOrDefaultAsync<SessaoGravada>(new CommandDefinition("""
            SELECT s.id, s.usuario_id, s.carimbo, s.familia, s.expira_em, s.usada_em, s.encerrada_em,
                   (u.carimbo = s.carimbo AND u.ativo AND u.acesso = 'aprovado') AS usuario_valido
            FROM sessao_api s JOIN usuario u ON u.id = s.usuario_id
            WHERE s.token_hash = @tokenHash
            FOR UPDATE OF s
            """, new { tokenHash }, transacao, cancellationToken: cancelamento));

        RenovacaoDaSessao desfecho;
        if (sessao is null)
            desfecho = new(DesfechoRenovacao.Desconhecida);
        else if (sessao.EncerradaEm is not null)
            desfecho = new(DesfechoRenovacao.Encerrada);
        else if (sessao.UsadaEm is not null)
        {
            await EncerrarFamiliaAsync(conexao, transacao, sessao.Familia, agora, cancelamento);
            desfecho = new(DesfechoRenovacao.Reusada, sessao.UsuarioId);
        }
        else if (sessao.ExpiraEm <= agora)
            desfecho = new(DesfechoRenovacao.Vencida);
        else if (!sessao.UsuarioValido)
        {
            await EncerrarFamiliaAsync(conexao, transacao, sessao.Familia, agora, cancelamento);
            desfecho = new(DesfechoRenovacao.CarimboTrocado);
        }
        else
        {
            await conexao.ExecuteAsync(new CommandDefinition(
                "UPDATE sessao_api SET usada_em = @agora WHERE id = @id", new { agora, sessao.Id }, transacao, cancellationToken: cancelamento));
            await conexao.ExecuteAsync(new CommandDefinition("""
                INSERT INTO sessao_api (usuario_id, token_hash, carimbo, familia, criada_em, expira_em, ip, aparelho)
                VALUES (@UsuarioId, @novoHash, @Carimbo, @Familia, @agora, @novaExpiracao, @ip, @aparelho)
                """, new
            {
                sessao.UsuarioId, novoHash, sessao.Carimbo, sessao.Familia, agora, novaExpiracao,
                ip = Cortar(ip, 64), aparelho = Cortar(aparelho, 300),
            }, transacao, cancellationToken: cancelamento));
            desfecho = new(DesfechoRenovacao.Renovada, sessao.UsuarioId);
        }

        await transacao.CommitAsync(cancelamento);
        return desfecho;
    }

    /// <summary>"Sair" no aparelho: termina a família do token (as renovações dele param de valer). Falso se não existe.</summary>
    public async Task<bool> EncerrarAsync(byte[] tokenHash, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(new CommandDefinition("""
            UPDATE sessao_api SET encerrada_em = @agora
            WHERE familia = (SELECT familia FROM sessao_api WHERE token_hash = @tokenHash) AND encerrada_em IS NULL
            """, new { tokenHash, agora }, cancellationToken: cancelamento)) > 0;
    }

    /// <summary>Sessões que ainda renovam: abertas, no prazo e com o carimbo atual do usuário.</summary>
    public async Task<int> AbertasAsync(Guid usuarioId, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT count(*) FROM sessao_api s JOIN usuario u ON u.id = s.usuario_id AND u.carimbo = s.carimbo
            WHERE s.usuario_id = @usuarioId AND s.usada_em IS NULL AND s.encerrada_em IS NULL AND s.expira_em > @agora
            """, new { usuarioId, agora }, cancellationToken: cancelamento));
    }

    /// <summary>
    /// Apaga as sessões vencidas há mais de 6 meses (como o histórico de acessos); devolve quantas saíram. Um token tão
    /// antigo já é recusado pelo prazo, então apagar não abre brecha para reuso.
    /// </summary>
    public async Task<int> ApagarVencidasAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(new CommandDefinition(
            "DELETE FROM sessao_api WHERE expira_em < now() - interval '6 months'", cancellationToken: cancelamento));
    }

    private static Task<int> EncerrarFamiliaAsync(System.Data.IDbConnection conexao, System.Data.IDbTransaction transacao, Guid familia,
        DateTimeOffset agora, CancellationToken cancelamento) =>
        conexao.ExecuteAsync(new CommandDefinition(
            "UPDATE sessao_api SET encerrada_em = @agora WHERE familia = @familia AND encerrada_em IS NULL",
            new { familia, agora }, transacao, cancellationToken: cancelamento));

    private static string? Cortar(string? valor, int tamanho) => valor is { Length: > 0 } v && v.Length > tamanho ? v[..tamanho] : valor;

    private sealed class SessaoGravada
    {
        public Guid Id { get; init; }
        public Guid UsuarioId { get; init; }
        public Guid Carimbo { get; init; }
        public Guid Familia { get; init; }
        public DateTimeOffset ExpiraEm { get; init; }
        public DateTimeOffset? UsadaEm { get; init; }
        public DateTimeOffset? EncerradaEm { get; init; }
        public bool UsuarioValido { get; init; }
    }
}
