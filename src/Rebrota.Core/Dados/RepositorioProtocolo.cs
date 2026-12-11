using System.Data.Common;
using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// Protocolos de adaptação da fazenda, com as semanas. A correção troca nome, fase e semanas juntos e grava o antes
/// e o depois no rastro, na mesma transação. Protocolo que algum lote já usou não se apaga (o histórico do lote
/// aponta para ele): só se corrige.
/// </summary>
public sealed class RepositorioProtocolo(FabricaConexao fabrica)
{
    public async Task<IReadOnlyList<Protocolo>> ListarAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var protocolos = await conexao.QueryAsync<(long Id, string Nome, string Fase)>(
            "SELECT id, nome, fase FROM protocolo WHERE fazenda_id = @fazendaId ORDER BY lower(nome)", new { fazendaId });
        var semanas = (await conexao.QueryAsync<(long ProtocoloId, int Semana, decimal PctMin, decimal PctMax)>("""
            SELECT s.protocolo_id, s.semana, s.pct_min, s.pct_max FROM protocolo_semana s JOIN protocolo p ON p.id = s.protocolo_id
            WHERE p.fazenda_id = @fazendaId ORDER BY s.semana
            """, new { fazendaId })).ToLookup(s => s.ProtocoloId);
        return [.. protocolos.Select(p => new Protocolo(p.Id, p.Nome, ValoresBanco.DoBanco<FaseProtocolo>(p.Fase),
            [.. semanas[p.Id].Select(s => new SemanaProtocolo(s.Semana, s.PctMin, s.PctMax))]))];
    }

    /// <summary>Um protocolo desta fazenda com quem cadastrou e quem corrigiu por último (nulo: não existe ou é de outra fazenda).</summary>
    public async Task<(Protocolo Protocolo, Rastro Rastro)?> ObterAsync(Guid fazendaId, long id, CancellationToken cancelamento = default)
    {
        var protocolo = (await ListarAsync(fazendaId, cancelamento)).FirstOrDefault(p => p.Id == id);
        if (protocolo is null) return null;
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var r = await conexao.QuerySingleAsync<(DateTimeOffset CriadoEm, string CriadoPor, DateTimeOffset? AtualizadoEm, string? AtualizadoPor)>("""
            SELECT x.criado_em, uc.nome, x.atualizado_em, ua.nome
            FROM protocolo x JOIN usuario uc ON uc.id = x.usuario_id LEFT JOIN usuario ua ON ua.id = x.atualizado_por
            WHERE x.id = @id
            """, new { id });
        return (protocolo, new Rastro(r.CriadoEm, r.CriadoPor, r.AtualizadoEm, r.AtualizadoPor, null, null));
    }

    /// <summary>
    /// Os lotes ativos que seguem cada protocolo hoje (o "O que ele come" em uso), e os protocolos que algum lote
    /// já usou, mesmo no passado (esses não se apagam).
    /// </summary>
    public async Task<(IReadOnlyDictionary<long, IReadOnlyList<string>> LotesHoje, IReadOnlySet<long> JaUsados)> UsoAsync(Guid fazendaId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = (await conexao.QueryAsync<(long ProtocoloId, string Lote, bool Hoje)>("""
            SELECT s.protocolo_id, l.nome, (s.ate IS NULL AND l.ativo)
            FROM suplemento s JOIN lote l ON l.id = s.lote_id
            WHERE l.fazenda_id = @fazendaId AND s.protocolo_id IS NOT NULL
            """, new { fazendaId })).ToList();
        var hoje = linhas.Where(l => l.Hoje).GroupBy(l => l.ProtocoloId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(l => l.Lote).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)]);
        return (hoje, linhas.Select(l => l.ProtocoloId).ToHashSet());
    }

    /// <summary>Nome e quando cada protocolo foi cadastrado, para o histórico da fazenda.</summary>
    public async Task<IReadOnlyList<ProtocoloNaLinha>> CadastrosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<(string Nome, DateTimeOffset CriadoEm)>(
            "SELECT nome, criado_em FROM protocolo WHERE fazenda_id = @fazendaId", new { fazendaId })).Select(p => new ProtocoloNaLinha(p.Nome, p.CriadoEm))];
    }

    /// <summary>
    /// Cadastra o protocolo. Nulo quando o mesmo formulário (<paramref name="envio"/>) já foi gravado: o reenvio do
    /// celular que estava sem sinal não cria outro.
    /// </summary>
    public async Task<long?> CriarAsync(Guid fazendaId, string nome, FaseProtocolo fase, IReadOnlyList<SemanaProtocolo> semanas, Guid usuarioId,
        Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var id = await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO protocolo (fazenda_id, nome, fase, usuario_id, envio) VALUES (@fazendaId, @nome, @fase, @usuarioId, @envio)
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
            RETURNING id
            """, new { fazendaId, nome = nome.Trim(), fase = fase.Banco(), usuarioId, envio }, transacao);
        if (id is null) return null;
        await GravarSemanasAsync(conexao, transacao, id.Value, semanas);
        await transacao.CommitAsync(cancelamento);
        return id;
    }

    /// <summary>Se o formulário (<paramref name="envio"/>) já virou protocolo: o reenvio não deve dar "nome já cadastrado".</summary>
    public async Task<bool> EnvioGravadoAsync(Guid fazendaId, Guid envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM protocolo WHERE fazenda_id = @fazendaId AND envio = @envio)", new { fazendaId, envio });
    }

    /// <summary>
    /// Corrige nome, fase e semanas. Os lotes que seguem o protocolo passam a ver a semana corrigida. Com
    /// <paramref name="versao"/>, recusa se outra pessoa corrigiu depois que o formulário abriu.
    /// </summary>
    public async Task<ResultadoCorrecao> CorrigirAsync(Guid fazendaId, long id, string nome, FaseProtocolo fase, IReadOnlyList<SemanaProtocolo> semanas,
        Guid usuarioId, DateTimeOffset? versao = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        if (await RetratoAsync(conexao, transacao, fazendaId, id, travar: true) is not { } antes) return ResultadoCorrecao.NaoEncontrado;
        if (versao is not null && !await conexao.ExecuteScalarAsync<bool>($"SELECT {Rastros.MesmaVersao} FROM protocolo WHERE id = @id",
                new { id, versao }, transacao))
            return ResultadoCorrecao.AlteradoPorOutro;
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        await conexao.ExecuteAsync("UPDATE protocolo SET nome = @nome, fase = @fase WHERE id = @id",
            new { id, nome = nome.Trim(), fase = fase.Banco() }, transacao);
        await conexao.ExecuteAsync("DELETE FROM protocolo_semana WHERE protocolo_id = @id", new { id }, transacao);
        await GravarSemanasAsync(conexao, transacao, id, semanas);
        var depois = await RetratoAsync(conexao, transacao, fazendaId, id, travar: false);
        await conexao.ExecuteAsync("""
            INSERT INTO alteracao (fazenda_id, registro, registro_id, operacao, antes, depois, usuario_id)
            SELECT @fazendaId, 'protocolo', @id, 'corrigiu', @antes::jsonb, @depois::jsonb, @usuarioId
            WHERE @antes::jsonb <> @depois::jsonb
            """, new { fazendaId, id, antes, depois, usuarioId }, transacao);
        await transacao.CommitAsync(cancelamento);
        return ResultadoCorrecao.Corrigido;
    }

    /// <summary>Apaga o protocolo que nenhum lote usou (o retrato fica no rastro).</summary>
    public async Task<ResultadoApagarProtocolo> ApagarAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        if (await RetratoAsync(conexao, transacao, fazendaId, id, travar: true) is not { } antes) return ResultadoApagarProtocolo.NaoEncontrado;
        if (await conexao.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM suplemento WHERE protocolo_id = @id)", new { id }, transacao))
            return ResultadoApagarProtocolo.EmUso;
        await conexao.ExecuteAsync("DELETE FROM protocolo WHERE id = @id", new { id }, transacao);
        await conexao.ExecuteAsync("""
            INSERT INTO alteracao (fazenda_id, registro, registro_id, operacao, antes, usuario_id)
            VALUES (@fazendaId, 'protocolo', @id, 'excluiu', @antes::jsonb, @usuarioId)
            """, new { fazendaId, id, antes, usuarioId }, transacao);
        await transacao.CommitAsync(cancelamento);
        return ResultadoApagarProtocolo.Apagado;
    }

    private static async Task GravarSemanasAsync(DbConnection conexao, DbTransaction transacao, long id, IReadOnlyList<SemanaProtocolo> semanas)
    {
        foreach (var s in semanas)
            await conexao.ExecuteAsync("INSERT INTO protocolo_semana (protocolo_id, semana, pct_min, pct_max) VALUES (@id, @Semana, @PctMin, @PctMax)",
                new { id, s.Semana, s.PctMin, s.PctMax }, transacao);
    }

    /// <summary>O protocolo em JSON (nome, fase e semanas), para o rastro. Nulo se não é desta fazenda.</summary>
    private static Task<string?> RetratoAsync(DbConnection conexao, DbTransaction transacao, Guid fazendaId, long id, bool travar) =>
        conexao.QuerySingleOrDefaultAsync<string?>($"""
            SELECT jsonb_build_object('id', p.id, 'nome', p.nome, 'fase', p.fase, 'semanas', coalesce((
                     SELECT jsonb_agg(jsonb_build_object('semana', s.semana, 'pct_min', s.pct_min, 'pct_max', s.pct_max) ORDER BY s.semana)
                     FROM protocolo_semana s WHERE s.protocolo_id = p.id), '[]'::jsonb))::text
            FROM protocolo p WHERE p.id = @id AND p.fazenda_id = @fazendaId {(travar ? "FOR UPDATE" : "")}
            """, new { id, fazendaId }, transacao);
}

public enum ResultadoApagarProtocolo { Apagado, EmUso, NaoEncontrado }
