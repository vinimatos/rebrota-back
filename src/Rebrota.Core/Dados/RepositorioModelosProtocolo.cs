using System.Data.Common;
using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>O que a área técnica preenche num modelo do catálogo (as semanas vão à parte).</summary>
public sealed record DadosModeloProtocolo(string Nome, FaseProtocolo Fase, IReadOnlyList<Criacao> Para, string ComoDar, string? Cuidados,
    string? AvisoRegiao, string Fonte, string? FonteLink, bool AValidar, string? Nota, bool Publicado, int Ordem);

/// <summary>
/// Catálogo de protocolos e orientações da área técnica (protocolo_modelo). Corrige-se no lugar, com quem e quando;
/// nada se apaga (o que sai do ar fica não publicado). As cópias que as fazendas já fizeram não mudam.
/// </summary>
public sealed class RepositorioModelosProtocolo(FabricaConexao fabrica)
{
    // Propriedades (não construtor): o Dapper converte timestamptz e text[] por elas
    private sealed class Linha
    {
        public long Id { get; init; }
        public string Nome { get; init; } = "";
        public string Fase { get; init; } = "";
        public string[] Para { get; init; } = [];
        public string ComoDar { get; init; } = "";
        public string? Cuidados { get; init; }
        public string? AvisoRegiao { get; init; }
        public string Fonte { get; init; } = "";
        public string? FonteLink { get; init; }
        public bool AValidar { get; init; }
        public string? Nota { get; init; }
        public bool Publicado { get; init; }
        public int Ordem { get; init; }
        public DateTimeOffset? AtualizadoEm { get; init; }
    }

    /// <summary>Os modelos na ordem do catálogo; <paramref name="soPublicados"/> para o produtor.</summary>
    public async Task<IReadOnlyList<ModeloProtocolo>> ListarAsync(bool soPublicados, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT id, nome, fase, para, como_dar, cuidados, aviso_regiao, fonte, fonte_link, a_validar, nota, publicado, ordem, atualizado_em
            FROM protocolo_modelo {(soPublicados ? "WHERE publicado" : "")}
            ORDER BY ordem, lower(nome)
            """);
        var semanas = (await conexao.QueryAsync<(long ModeloId, int Semana, decimal PctMin, decimal PctMax)>(
            "SELECT modelo_id, semana, pct_min, pct_max FROM protocolo_modelo_semana ORDER BY semana")).ToLookup(s => s.ModeloId);
        return [.. linhas.Select(l => new ModeloProtocolo(l.Id, l.Nome, ValoresBanco.DoBanco<FaseProtocolo>(l.Fase),
            [.. l.Para.Select(ValoresBanco.DoBanco<Criacao>)], [.. semanas[l.Id].Select(s => new SemanaProtocolo(s.Semana, s.PctMin, s.PctMax))],
            l.ComoDar, l.Cuidados, l.AvisoRegiao, l.Fonte, l.FonteLink, l.AValidar, l.Nota, l.Publicado, l.Ordem, l.AtualizadoEm))];
    }

    public async Task<ModeloProtocolo?> ObterAsync(long id, CancellationToken cancelamento = default) =>
        (await ListarAsync(soPublicados: false, cancelamento)).FirstOrDefault(m => m.Id == id);

    /// <summary>Cadastra o modelo com as semanas (nenhuma: orientação). Nulo quando o nome já é de outro modelo.</summary>
    public async Task<long?> CriarAsync(DadosModeloProtocolo dados, IReadOnlyList<SemanaProtocolo> semanas, Guid usuarioId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        try
        {
            var id = await conexao.ExecuteScalarAsync<long>("""
                INSERT INTO protocolo_modelo (nome, fase, para, como_dar, cuidados, aviso_regiao, fonte, fonte_link, a_validar, nota, publicado, ordem, criado_por)
                VALUES (@Nome, @fase, @para, @ComoDar, @Cuidados, @AvisoRegiao, @Fonte, @FonteLink, @AValidar, @Nota, @Publicado, @Ordem, @usuarioId)
                RETURNING id
                """, Parametros(dados, usuarioId), transacao);
            await GravarSemanasAsync(conexao, transacao, id, semanas);
            await transacao.CommitAsync(cancelamento);
            return id;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return null;
        }
    }

    /// <summary>Corrige tudo, semanas inclusive. Falso quando o nome já é de outro modelo ou o modelo não existe.</summary>
    public async Task<bool> CorrigirAsync(long id, DadosModeloProtocolo dados, IReadOnlyList<SemanaProtocolo> semanas, Guid usuarioId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        try
        {
            var mudou = await conexao.ExecuteAsync("""
                UPDATE protocolo_modelo SET nome = @Nome, fase = @fase, para = @para, como_dar = @ComoDar, cuidados = @Cuidados,
                       aviso_regiao = @AvisoRegiao, fonte = @Fonte, fonte_link = @FonteLink, a_validar = @AValidar, nota = @Nota,
                       publicado = @Publicado, ordem = @Ordem, atualizado_em = now(), atualizado_por = @usuarioId
                WHERE id = @id
                """, new DynamicParameters(Parametros(dados, usuarioId)).Com("id", id), transacao);
            if (mudou == 0) return false;
            await conexao.ExecuteAsync("DELETE FROM protocolo_modelo_semana WHERE modelo_id = @id", new { id }, transacao);
            await GravarSemanasAsync(conexao, transacao, id, semanas);
            await transacao.CommitAsync(cancelamento);
            return true;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    private static object Parametros(DadosModeloProtocolo d, Guid usuarioId) => new
    {
        Nome = d.Nome.Trim(),
        fase = d.Fase.Banco(),
        para = d.Para.Distinct().Select(c => c.Banco()).ToArray(),
        ComoDar = d.ComoDar.Trim(),
        Cuidados = Limpo(d.Cuidados),
        AvisoRegiao = Limpo(d.AvisoRegiao),
        Fonte = d.Fonte.Trim(),
        FonteLink = Limpo(d.FonteLink),
        d.AValidar,
        Nota = Limpo(d.Nota),
        d.Publicado,
        d.Ordem,
        usuarioId,
    };

    private static string? Limpo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static async Task GravarSemanasAsync(DbConnection conexao, DbTransaction transacao, long id, IReadOnlyList<SemanaProtocolo> semanas)
    {
        foreach (var s in semanas)
            await conexao.ExecuteAsync(
                "INSERT INTO protocolo_modelo_semana (modelo_id, semana, pct_min, pct_max) VALUES (@id, @Semana, @PctMin, @PctMax)",
                new { id, s.Semana, s.PctMin, s.PctMax }, transacao);
    }
}

internal static class ParametrosDapper
{
    /// <summary>Acrescenta um parâmetro e devolve os mesmos parâmetros (para encadear).</summary>
    public static DynamicParameters Com(this DynamicParameters parametros, string nome, object? valor)
    {
        parametros.Add(nome, valor);
        return parametros;
    }
}
