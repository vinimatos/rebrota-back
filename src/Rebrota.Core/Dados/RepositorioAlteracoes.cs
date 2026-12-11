using System.Data.Common;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// O rastro das correções e exclusões (tabela <c>alteracao</c>). Quem grava nos lançamentos é o gatilho do banco;
/// aqui só se lê e se diz ao banco quem está alterando (<see cref="DefinirResponsavelAsync"/>).
/// </summary>
public sealed class RepositorioAlteracoes(FabricaConexao fabrica)
{
    /// <summary>
    /// As alterações da fazenda, das mais novas para as mais antigas: de um registro só, de uns tipos de registro
    /// ou todas.
    /// </summary>
    public async Task<IReadOnlyList<Alteracao>> ListarAsync(Guid fazendaId, IReadOnlyCollection<RegistroAlterado>? registros = null,
        long? registroId = null, int limite = 50, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var tipos = registros?.Select(r => r.Banco()).ToArray();
        var linhas = await conexao.QueryAsync<LinhaAlteracao>("""
            SELECT a.id, a.registro, a.registro_id AS "RegistroId", a.operacao, a.antes::text AS antes, a.depois::text AS depois,
                   u.nome AS usuario, a.em
            FROM alteracao a JOIN usuario u ON u.id = a.usuario_id
            WHERE a.fazenda_id = @fazendaId
              AND (@tipos::text[] IS NULL OR a.registro = ANY(@tipos))
              AND (@registroId::bigint IS NULL OR a.registro_id = @registroId)
            ORDER BY a.em DESC, a.id DESC
            LIMIT @limite
            """, new { fazendaId, tipos, registroId, limite });
        return [.. linhas.Select(l => new Alteracao(l.Id, ValoresBanco.DoBanco<RegistroAlterado>(l.Registro), l.RegistroId,
            ValoresBanco.DoBanco<OperacaoAlteracao>(l.Operacao), l.Antes, l.Depois, l.Usuario, l.Em))];
    }

    /// <summary>A alteração mais recente de um registro (nula: nunca foi corrigido nem excluído).</summary>
    public async Task<Alteracao?> UltimaAsync(Guid fazendaId, RegistroAlterado registro, long registroId, CancellationToken cancelamento = default) =>
        (await ListarAsync(fazendaId, [registro], registroId, limite: 1, cancelamento)) is [var ultima, ..] ? ultima : null;

    /// <summary>Diz ao banco quem está alterando, só nesta transação (o gatilho recusa a mudança sem isso).</summary>
    public static Task DefinirResponsavelAsync(DbConnection conexao, DbTransaction transacao, Guid usuarioId) =>
        conexao.ExecuteAsync("SELECT set_config('rebrota.usuario', @usuario, true)", new { usuario = usuarioId.ToString() }, transacao);

    private sealed class LinhaAlteracao
    {
        public long Id { get; set; }
        public string Registro { get; set; } = "";
        public long RegistroId { get; set; }
        public string Operacao { get; set; } = "";
        public string Antes { get; set; } = "";
        public string? Depois { get; set; }
        public string Usuario { get; set; } = "";
        public DateTimeOffset Em { get; set; }
    }
}

/// <summary>As colunas de rastro de um lançamento, lidas junto com ele, e a conferência da versão na correção.</summary>
internal static class Rastros
{
    /// <summary>Colunas e junções para o lançamento de apelido <c>x</c>.</summary>
    public const string Colunas = """
        x.criado_em AS "CriadoEm", uc.nome AS "CriadoPor", x.atualizado_em AS "AtualizadoEm", ua.nome AS "AtualizadoPor",
        x.cancelado_em AS "ExcluidoEm", ux.nome AS "ExcluidoPor"
        """;

    /// <summary>Filtro do UPDATE: a versão que o formulário abriu ainda é a gravada (nula: não confere).</summary>
    public const string MesmaVersao = "(@versao::timestamptz IS NULL OR coalesce(atualizado_em, criado_em) = @versao)";

    /// <summary>Depois de um UPDATE que não mudou nada: o lançamento existe (e vale)? Então outra pessoa corrigiu antes.</summary>
    public static async Task<ResultadoCorrecao> PorQueNaoCorrigiuAsync(System.Data.Common.DbConnection conexao, System.Data.Common.DbTransaction transacao,
        string tabela, Guid fazendaId, long id) =>
        await conexao.ExecuteScalarAsync<bool>($"SELECT EXISTS (SELECT 1 FROM {tabela} WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL)",
            new { id, fazendaId }, transacao)
            ? ResultadoCorrecao.AlteradoPorOutro : ResultadoCorrecao.NaoEncontrado;

    public const string Juncoes = """
        JOIN usuario uc ON uc.id = x.usuario_id
        LEFT JOIN usuario ua ON ua.id = x.atualizado_por
        LEFT JOIN usuario ux ON ux.id = x.cancelado_por
        """;
}

/// <summary>Base das linhas lidas com <see cref="Rastros.Colunas"/>.</summary>
internal abstract class LinhaComRastro
{
    public DateTimeOffset CriadoEm { get; set; }
    public string CriadoPor { get; set; } = "";
    public DateTimeOffset? AtualizadoEm { get; set; }
    public string? AtualizadoPor { get; set; }
    public DateTimeOffset? ExcluidoEm { get; set; }
    public string? ExcluidoPor { get; set; }

    public Rastro Rastro => new(CriadoEm, CriadoPor, AtualizadoEm, AtualizadoPor, ExcluidoEm, ExcluidoPor);
}
