using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>O que a conferência de um código achou: a recusa (nula quando serve) e o e-mail a que o convite está preso.</summary>
public sealed record ConviteConferido(RecusaConvite? Recusa, string? Email)
{
    public bool Serve => Recusa is null;
}

/// <summary>Como terminou a conta criada com convite: o id, ou o convite recusado, ou o login já usado.</summary>
public sealed record ContaPorConvite(Guid? Id, RecusaConvite? Recusa, bool LoginEmUso);

/// <summary>
/// Os convites do "Criar meu acesso" (migration 0098): só o SHA-256 do código fica no banco. O uso do convite e a conta
/// nova vão na mesma transação, com o convite travado: duas pessoas com o último uso ao mesmo tempo, só uma entra.
/// </summary>
public sealed class RepositorioConvites(FabricaConexao fabrica)
{
    private sealed record Gravado(long Id, Guid CriadoPor, string? Email, int Usos, int UsosMaximos, DateTimeOffset ExpiraEm, DateTimeOffset? RevogadoEm);

    /// <summary>Grava o convite (o código já em hash). Devolve o id.</summary>
    public async Task<long> CriarAsync(string codigoHash, string final, string? para, string? email, int usosMaximos, DateTimeOffset expiraEm,
        Guid criadoPor, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<long>(new CommandDefinition("""
            INSERT INTO convite (codigo_hash, final, para, email, usos_maximos, expira_em, criado_em, criado_por)
            VALUES (@codigoHash, @final, @para, @email, @usosMaximos, @expiraEm, @agora, @criadoPor)
            RETURNING id
            """, new { codigoHash, final, para, email, usosMaximos, expiraEm, agora, criadoPor }, cancellationToken: cancelamento));
    }

    /// <summary>Os convites mais novos primeiro, com quem gerou e quem já criou a conta com cada um.</summary>
    public async Task<IReadOnlyList<Convite>> ListarAsync(int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Convite>(new CommandDefinition("""
            SELECT c.id, c.final, c.para, c.email, c.usos_maximos, c.usos, c.expira_em, c.criado_em, g.nome AS criado_por_nome, c.revogado_em,
                   (SELECT string_agg(u.nome, ';' ORDER BY u.criado_em) FROM usuario u WHERE u.convite_id = c.id) AS usado_por
            FROM convite c JOIN usuario g ON g.id = c.criado_por
            ORDER BY c.criado_em DESC, c.id DESC
            LIMIT @limite
            """, new { limite }, cancellationToken: cancelamento))];
    }

    public async Task<Convite?> ObterAsync(long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<Convite>(new CommandDefinition("""
            SELECT c.id, c.final, c.para, c.email, c.usos_maximos, c.usos, c.expira_em, c.criado_em, g.nome AS criado_por_nome, c.revogado_em,
                   (SELECT string_agg(u.nome, ';' ORDER BY u.criado_em) FROM usuario u WHERE u.convite_id = c.id) AS usado_por
            FROM convite c JOIN usuario g ON g.id = c.criado_por
            WHERE c.id = @id
            """, new { id }, cancellationToken: cancelamento));
    }

    /// <summary>Revoga o convite (ninguém mais cria conta com ele). Falso se já estava revogado ou não existe.</summary>
    public async Task<bool> RevogarAsync(long id, Guid revogadoPor, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(new CommandDefinition("""
            UPDATE convite SET revogado_em = @agora, revogado_por = @revogadoPor WHERE id = @id AND revogado_em IS NULL
            """, new { id, revogadoPor, agora }, cancellationToken: cancelamento)) == 1;
    }

    /// <summary>
    /// Confere o código (sem gastar o uso), para a tela liberar o formulário. Com <paramref name="login"/>, confere
    /// também se o convite é para aquele e-mail.
    /// </summary>
    public async Task<ConviteConferido> ConferirAsync(string codigoHash, string? login, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var convite = await conexao.QuerySingleOrDefaultAsync<Gravado>(new CommandDefinition(
            "SELECT id, criado_por, email, usos, usos_maximos, expira_em, revogado_em FROM convite WHERE codigo_hash = @codigoHash",
            new { codigoHash }, cancellationToken: cancelamento));
        return new ConviteConferido(Recusa(convite, login, agora), convite?.Email);
    }

    /// <summary>
    /// A conta do "Criar meu acesso" com convite: produtor, já aprovada (o convite é a aprovação, registrada em nome de
    /// quem gerou o convite), presa ao convite. Tudo numa transação com o convite travado: código recusado ou login já
    /// usado não gastam o uso.
    /// </summary>
    public async Task<ContaPorConvite> CriarContaAsync(string codigoHash, string nome, string login, string senhaHash, IReadOnlyCollection<Criacao> cria,
        DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var convite = await conexao.QuerySingleOrDefaultAsync<Gravado>(new CommandDefinition("""
            SELECT id, criado_por, email, usos, usos_maximos, expira_em, revogado_em FROM convite WHERE codigo_hash = @codigoHash FOR UPDATE
            """, new { codigoHash }, transacao, cancellationToken: cancelamento));
        if (Recusa(convite, login, agora) is { } recusa) return new ContaPorConvite(null, recusa, false);

        var id = await conexao.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            INSERT INTO usuario (nome, login, perfil, senha_hash, trocar_senha, acesso, acesso_decidido_em, acesso_decidido_por, cria, email, convite_id)
            VALUES (@nome, @login, 'produtor', @senhaHash, false, 'aprovado', @agora, @criadoPor, @cria, @email, @conviteId)
            ON CONFLICT DO NOTHING
            RETURNING id
            """, new
        {
            nome = nome.Trim(), login, senhaHash, agora, criadoPor = convite!.CriadoPor,
            cria = cria.Distinct().Select(c => c.Banco()).ToArray(),
            email = login.Contains('@', StringComparison.Ordinal) ? login.ToLowerInvariant() : null,
            conviteId = convite.Id,
        }, transacao, cancellationToken: cancelamento));
        if (id is null)
        {
            await transacao.RollbackAsync(cancelamento);
            return new ContaPorConvite(null, null, true);
        }
        await conexao.ExecuteAsync(new CommandDefinition("UPDATE convite SET usos = usos + 1 WHERE id = @id",
            new { id = convite.Id }, transacao, cancellationToken: cancelamento));
        await transacao.CommitAsync(cancelamento);
        return new ContaPorConvite(id, null, false);
    }

    private static RecusaConvite? Recusa(Gravado? convite, string? login, DateTimeOffset agora)
    {
        if (convite is null) return RecusaConvite.NaoExiste;
        switch (RegrasConvite.Situacao(convite.RevogadoEm, convite.ExpiraEm, convite.Usos, convite.UsosMaximos, agora))
        {
            case SituacaoConvite.Revogado: return RecusaConvite.Revogado;
            case SituacaoConvite.Usado: return RecusaConvite.Usado;
            case SituacaoConvite.Vencido: return RecusaConvite.Vencido;
        }
        return convite.Email is { } email && login is not null && !string.Equals(email, login.Trim(), StringComparison.OrdinalIgnoreCase)
            ? RecusaConvite.OutroEmail
            : null;
    }
}
