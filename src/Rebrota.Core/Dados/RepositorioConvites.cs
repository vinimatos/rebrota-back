using System.Data.Common;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// O que a conferência de um código achou: a recusa (nula quando serve), o e-mail a que o convite está preso e, no
/// convite que uma pessoa mandou, quem mandou e em nome de qual fazenda.
/// </summary>
public sealed record ConviteConferido(RecusaConvite? Recusa, string? Email, string? De = null, string? Fazenda = null)
{
    public bool Serve => Recusa is null;
}

/// <summary>Como terminou a conta criada com convite: o id, ou o convite recusado, ou o login já usado.</summary>
public sealed record ContaPorConvite(Guid? Id, RecusaConvite? Recusa, bool LoginEmUso);

/// <summary>De quem convida: o perfil, se é do suporte, a regra dela e o padrão do perfil (nulo = sem limite).</summary>
public sealed record RegraDaPessoa(Perfil Perfil, bool Suporte, RegraDeConvites Regra, int? Limite, int? Padrao)
{
    /// <summary>O limite que vale (nulo = sem limite). O suporte não tem limite.</summary>
    public int? Efetivo => Suporte ? null : LimiteDeConvites.Efetivo(Regra, Limite, Padrao);
}

/// <summary>Uma fazenda de que a pessoa é dona: o convite pode ir em nome dela.</summary>
public sealed record FazendaDoConvite(Guid Id, string Nome);

/// <summary>Os convites da pessoa que ocupam vaga (valendo ou aceitos) e os mandados nas últimas 24 horas.</summary>
public sealed record ContagemDeConvites(int Ocupados, int Hoje);

/// <summary>Os limites padrão: quantos convites o produtor e o administrador podem ter (nulo = sem limite).</summary>
public sealed record LimitesPadrao(int? Produtor, int? Admin);

/// <summary>O convite novo da tela "Convidar fazendeiros", já com o código em hash.</summary>
public sealed record NovoConvite(string CodigoHash, string Final, string Email, string? Para, Guid? FazendaId, DateTimeOffset ExpiraEm);

/// <summary>Como terminou o convite novo: o id, ou por que não foi.</summary>
public sealed record ConviteCriado(long? Id, RecusaNovoConvite? Recusa);

/// <summary>
/// Os convites do "Criar meu acesso" (migration 0098): só o SHA-256 do código fica no banco. O uso do convite e a conta
/// nova vão na mesma transação, com o convite travado: duas pessoas com o último uso ao mesmo tempo, só uma entra.
/// </summary>
public sealed class RepositorioConvites(FabricaConexao fabrica)
{
    private sealed record Gravado(long Id, Guid CriadoPor, string? Email, int Usos, int UsosMaximos, DateTimeOffset ExpiraEm, DateTimeOffset? RevogadoEm);
    private sealed record Origem(bool DePessoa, string De, string? Fazenda);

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
        var recusa = Recusa(convite, login, agora);
        if (convite is null || recusa is not null) return new ConviteConferido(recusa, convite?.Email);
        var origem = await conexao.QuerySingleAsync<Origem>(new CommandDefinition("""
            SELECT c.origem = 'pessoa' AS de_pessoa, g.nome AS de, f.nome AS fazenda
            FROM convite c JOIN usuario g ON g.id = c.criado_por LEFT JOIN fazenda f ON f.id = c.fazenda_id
            WHERE c.id = @id
            """, new { id = convite.Id }, cancellationToken: cancelamento));
        return origem.DePessoa ? new ConviteConferido(null, convite.Email, origem.De, origem.Fazenda) : new ConviteConferido(null, convite.Email);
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

    // ── Convites que as pessoas mandam (migration 0112) ─────────────────────────────────────────────────────────────

    /// <summary>A regra de convites da pessoa, com o padrão do perfil; nulo se a conta não existe.</summary>
    public async Task<RegraDaPessoa?> RegraAsync(Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<LinhaRegra>(new CommandDefinition("""
            SELECT u.perfil, u.suporte, u.convites_regra AS regra, u.convites_limite AS limite, p.limite AS padrao
            FROM usuario u LEFT JOIN convite_limite_padrao p ON p.perfil = u.perfil
            WHERE u.id = @usuarioId
            """, new { usuarioId }, cancellationToken: cancelamento));
        return linha is null ? null
            : new RegraDaPessoa(ValoresBanco.DoBanco<Perfil>(linha.Perfil), linha.Suporte, ValoresBanco.DoBanco<RegraDeConvites>(linha.Regra), linha.Limite, linha.Padrao);
    }

    /// <summary>As fazendas de que a pessoa é dona (em nome delas vai o convite), em ordem de nome.</summary>
    public async Task<IReadOnlyList<FazendaDoConvite>> FazendasDoDonoAsync(Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<FazendaDoConvite>(new CommandDefinition(
            "SELECT id, nome FROM fazenda WHERE usuario_id = @usuarioId ORDER BY lower(nome), id",
            new { usuarioId }, cancellationToken: cancelamento))];
    }

    /// <summary>Quantos convites da pessoa ocupam vaga e quantos ela mandou nas últimas 24 horas.</summary>
    public async Task<ContagemDeConvites> ContarAsync(Guid usuarioId, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await Contar(conexao, null, usuarioId, agora, cancelamento);
    }

    /// <summary>
    /// Os convites que a pessoa mandou, mais novos primeiro. O reenviado some da lista: fica o mais novo para aquele
    /// e-mail (o aceito fica sempre, porque é a conta que entrou).
    /// </summary>
    public async Task<IReadOnlyList<ConviteDaPessoa>> ListarDaPessoaAsync(Guid usuarioId, int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<ConviteDaPessoa>(new CommandDefinition($"""
            {SelectDaPessoa}
            WHERE c.criado_por = @usuarioId AND c.origem = 'pessoa'
              AND (c.usos > 0 OR NOT EXISTS (SELECT 1 FROM convite n WHERE n.criado_por = c.criado_por AND n.origem = 'pessoa'
                                             AND n.email = c.email AND (n.criado_em, n.id) > (c.criado_em, c.id)))
            ORDER BY c.criado_em DESC, c.id DESC
            LIMIT @limite
            """, new { usuarioId, limite }, cancellationToken: cancelamento))];
    }

    /// <summary>Um convite que a pessoa mandou; nulo se não existe ou é de outra pessoa.</summary>
    public async Task<ConviteDaPessoa?> ObterDaPessoaAsync(long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<ConviteDaPessoa>(new CommandDefinition($"""
            {SelectDaPessoa}
            WHERE c.id = @id AND c.criado_por = @usuarioId AND c.origem = 'pessoa'
            """, new { id, usuarioId }, cancellationToken: cancelamento));
    }

    /// <summary>
    /// Grava o convite da tela "Convidar fazendeiros". Tudo numa transação com a conta de quem convida travada (dois
    /// cliques ao mesmo tempo não passam do limite): o e-mail não pode ter conta nem outro convite valendo, o limite
    /// (nulo = sem limite) e o freio do dia valem. Com <paramref name="substitui"/> (reenviar), o convite antigo é
    /// cancelado antes de contar a vaga; se o novo for recusado, o antigo continua como estava.
    /// </summary>
    public async Task<ConviteCriado> CriarDaPessoaAsync(Guid usuarioId, NovoConvite novo, int? limite, long? substitui, DateTimeOffset agora,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync(new CommandDefinition("SELECT 1 FROM usuario WHERE id = @usuarioId FOR UPDATE",
            new { usuarioId }, transacao, cancellationToken: cancelamento));

        if (substitui is { } antigo)
        {
            await conexao.ExecuteAsync(new CommandDefinition("""
                UPDATE convite SET revogado_em = @agora, revogado_por = @usuarioId
                WHERE id = @antigo AND criado_por = @usuarioId AND revogado_em IS NULL AND usos < usos_maximos
                """, new { antigo, usuarioId, agora }, transacao, cancellationToken: cancelamento));
        }

        var email = novo.Email.Trim().ToLowerInvariant();
        var recusa = await RecusaDoNovo(conexao, transacao, usuarioId, email, limite, agora, cancelamento);
        if (recusa is not null)
        {
            await transacao.RollbackAsync(cancelamento);
            return new ConviteCriado(null, recusa);
        }

        var id = await conexao.ExecuteScalarAsync<long>(new CommandDefinition("""
            INSERT INTO convite (codigo_hash, final, para, email, usos_maximos, expira_em, criado_em, criado_por, origem, fazenda_id)
            VALUES (@codigoHash, @final, @para, @email, 1, @expiraEm, @agora, @usuarioId, 'pessoa', @fazendaId)
            RETURNING id
            """, new { novo.CodigoHash, novo.Final, para = novo.Para?.Trim(), email, novo.ExpiraEm, agora, usuarioId, novo.FazendaId },
            transacao, cancellationToken: cancelamento));
        await transacao.CommitAsync(cancelamento);
        return new ConviteCriado(id, null);
    }

    /// <summary>Anota que o e-mail do convite saiu.</summary>
    public async Task MarcarEmailEnviadoAsync(long id, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync(new CommandDefinition("UPDATE convite SET email_enviado_em = @agora WHERE id = @id",
            new { id, agora }, cancellationToken: cancelamento));
    }

    /// <summary>Cancela um convite que a pessoa mandou e que ainda vale. Falso se não é dela, já foi usado ou já estava cancelado.</summary>
    public async Task<bool> CancelarDaPessoaAsync(long id, Guid usuarioId, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(new CommandDefinition("""
            UPDATE convite SET revogado_em = @agora, revogado_por = @usuarioId
            WHERE id = @id AND criado_por = @usuarioId AND origem = 'pessoa' AND revogado_em IS NULL AND usos < usos_maximos
            """, new { id, usuarioId, agora }, cancellationToken: cancelamento)) == 1;
    }

    public async Task<LimitesPadrao> PadroesAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = (await conexao.QueryAsync<LinhaPadrao>(new CommandDefinition(
            "SELECT perfil, limite FROM convite_limite_padrao", cancellationToken: cancelamento))).ToList();
        return new LimitesPadrao(linhas.FirstOrDefault(l => l.Perfil == "produtor")?.Limite, linhas.FirstOrDefault(l => l.Perfil == "admin")?.Limite);
    }

    /// <summary>Troca os limites padrão (nulo = sem limite).</summary>
    public async Task GravarPadroesAsync(LimitesPadrao padroes, Guid quem, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync(new CommandDefinition("""
            UPDATE convite_limite_padrao SET limite = CASE perfil WHEN 'produtor' THEN @produtor ELSE @admin END,
                   atualizado_em = @agora, atualizado_por = @quem
            """, new { produtor = padroes.Produtor, admin = padroes.Admin, agora, quem }, cancellationToken: cancelamento));
    }

    /// <summary>A regra de convites de uma pessoa (o limite só com <see cref="RegraDeConvites.Limite"/>). Falso se a conta não existe.</summary>
    public async Task<bool> GravarRegraAsync(Guid usuarioId, RegraDeConvites regra, int? limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(new CommandDefinition(
            "UPDATE usuario SET convites_regra = @regra, convites_limite = @limite WHERE id = @usuarioId",
            new { usuarioId, regra = regra.Banco(), limite = regra == RegraDeConvites.Limite ? limite : null },
            cancellationToken: cancelamento)) == 1;
    }

    private const string SelectDaPessoa = """
        SELECT c.id, c.email, c.para, c.fazenda_id, f.nome AS fazenda_nome, c.usos, c.usos_maximos, c.expira_em, c.criado_em, c.revogado_em,
               c.email_enviado_em, e.nome AS entrou_nome, e.criado_em AS entrou_em
        FROM convite c
        LEFT JOIN fazenda f ON f.id = c.fazenda_id
        LEFT JOIN LATERAL (SELECT u.nome, u.criado_em FROM usuario u WHERE u.convite_id = c.id ORDER BY u.criado_em LIMIT 1) e ON true
        """;

    private static async Task<ContagemDeConvites> Contar(DbConnection conexao, DbTransaction? transacao,
        Guid usuarioId, DateTimeOffset agora, CancellationToken cancelamento) =>
        await conexao.QuerySingleAsync<ContagemDeConvites>(new CommandDefinition("""
            SELECT count(*) FILTER (WHERE usos >= usos_maximos OR (revogado_em IS NULL AND expira_em > @agora))::int AS ocupados,
                   count(*) FILTER (WHERE criado_em > @agora - interval '24 hours')::int AS hoje
            FROM convite WHERE criado_por = @usuarioId AND origem = 'pessoa'
            """, new { usuarioId, agora }, transacao, cancellationToken: cancelamento));

    private static async Task<RecusaNovoConvite?> RecusaDoNovo(DbConnection conexao, DbTransaction transacao,
        Guid usuarioId, string email, int? limite, DateTimeOffset agora, CancellationToken cancelamento)
    {
        var temConta = await conexao.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM usuario WHERE email = @email OR lower(login) = @email)",
            new { email }, transacao, cancellationToken: cancelamento));
        if (temConta) return RecusaNovoConvite.EmailComConta;

        var deQuem = await conexao.QueryFirstOrDefaultAsync<Guid?>(new CommandDefinition("""
            SELECT criado_por FROM convite
            WHERE email = @email AND revogado_em IS NULL AND usos < usos_maximos AND expira_em > @agora
            ORDER BY (criado_por = @usuarioId) DESC
            LIMIT 1
            """, new { email, agora, usuarioId }, transacao, cancellationToken: cancelamento));
        if (deQuem is { } outro)
            return outro == usuarioId ? RecusaNovoConvite.EmailJaConvidadoPorVoce : RecusaNovoConvite.EmailJaConvidado;

        var contagem = await Contar(conexao, transacao, usuarioId, agora, cancelamento);
        if (limite is { } l && contagem.Ocupados >= l) return RecusaNovoConvite.LimiteAtingido;
        return contagem.Hoje >= LimiteDeConvites.PorDia ? RecusaNovoConvite.MuitosHoje : null;
    }

    private sealed record LinhaRegra(string Perfil, bool Suporte, string Regra, int? Limite, int? Padrao);
    private sealed record LinhaPadrao(string Perfil, int? Limite);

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
