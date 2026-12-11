using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>Notas do clima na região (tabela nota_clima), cadastradas na área técnica.</summary>
public sealed class RepositorioClima(FabricaConexao fabrica)
{
    private const string Colunas = "id, fenomeno, texto, fonte, inicio, fim, ufs";

    /// <summary>Notas que valem em algum dia do período na UF (as sem UF valem para todas).</summary>
    public async Task<IReadOnlyList<NotaClima>> DoPeriodoAsync(string uf, DateOnly de, DateOnly ate, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT {Colunas} FROM nota_clima
            WHERE inicio <= @ate AND (fim IS NULL OR fim >= @de) AND (cardinality(ufs) = 0 OR @uf = ANY (ufs))
            ORDER BY inicio DESC, id DESC
            """, new { uf = uf.Trim().ToUpperInvariant(), de, ate });
        return [.. linhas.Select(l => l.Nota())];
    }

    /// <summary>Todas, da mais nova para a mais antiga (área técnica).</summary>
    public async Task<IReadOnlyList<NotaClima>> ListarAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<Linha>($"SELECT {Colunas} FROM nota_clima ORDER BY inicio DESC, id DESC")).Select(l => l.Nota())];
    }

    public async Task<NotaClima?> ObterAsync(long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QuerySingleOrDefaultAsync<Linha>($"SELECT {Colunas} FROM nota_clima WHERE id = @id", new { id }))?.Nota();
    }

    /// <summary>Cria (id nulo) ou corrige uma nota.</summary>
    public async Task<long> GravarAsync(long? id, FenomenoClima fenomeno, string texto, string fonte, DateOnly inicio, DateOnly? fim,
        IReadOnlyList<string> ufs, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var parametros = new { id, fenomeno = fenomeno.Banco(), texto = texto.Trim(), fonte = fonte.Trim(), inicio, fim, ufs = ufs.ToArray(), usuarioId };
        return id is null
            ? await conexao.ExecuteScalarAsync<long>("""
                INSERT INTO nota_clima (fenomeno, texto, fonte, inicio, fim, ufs, atualizado_por)
                VALUES (@fenomeno, @texto, @fonte, @inicio, @fim, @ufs, @usuarioId) RETURNING id
                """, parametros)
            : await conexao.ExecuteScalarAsync<long?>("""
                UPDATE nota_clima SET fenomeno = @fenomeno, texto = @texto, fonte = @fonte, inicio = @inicio, fim = @fim, ufs = @ufs,
                       atualizado_por = @usuarioId, atualizado_em = now()
                WHERE id = @id RETURNING id
                """, parametros) ?? 0;
    }

    public async Task<bool> ApagarAsync(long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("DELETE FROM nota_clima WHERE id = @id", new { id }) == 1;
    }

    private sealed class Linha
    {
        public long Id { get; init; }
        public string Fenomeno { get; init; } = "";
        public string Texto { get; init; } = "";
        public string Fonte { get; init; } = "";
        public DateOnly Inicio { get; init; }
        public DateOnly? Fim { get; init; }
        public string[] Ufs { get; init; } = [];

        public NotaClima Nota() => new(Id, ValoresBanco.DoBanco<FenomenoClima>(Fenomeno), Texto, Fonte, Inicio, Fim, Ufs);
    }
}
