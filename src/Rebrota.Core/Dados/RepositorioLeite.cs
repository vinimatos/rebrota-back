using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>O que aconteceu ao lançar o leite do dia: gravado, o mesmo formulário já gravado, ou o dia já tem leite lançado.</summary>
public enum ResultadoLeite { Gravado, JaRegistrado, DiaOcupado }

/// <summary>Um lote de leite ativo, para as listas.</summary>
public sealed record LoteDeLeite(Guid Id, string Nome, CategoriaLote Categoria, int Quantidade);

/// <summary>
/// O leite do dia de cada lote (<c>leite_producao</c>) e as vendas do leite da fazenda (<c>leite_venda</c>). Como os outros
/// lançamentos: corrige-se no lugar ou exclui-se (sai das contas e fica guardado), com o antes e o depois no rastro, e o
/// mesmo formulário enviado duas vezes grava uma só. Um leite por lote e por dia (índice único no banco).
/// </summary>
public sealed class RepositorioLeite(FabricaConexao fabrica)
{
    // ------------------------------------------------------------------ leite do dia

    /// <summary>Os lançamentos do lote, os excluídos também, do dia mais novo para o mais antigo.</summary>
    public async Task<IReadOnlyList<ProducaoLancada>> DoLoteAsync(Guid loteId, int limite = 60, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<LinhaProducao>(SqlProducao("x.lote_id = @loteId") + " ORDER BY x.data DESC, x.id DESC LIMIT @limite",
            new { loteId, limite })).Select(l => l.ParaDominio())];
    }

    /// <summary>O leite que vale (sem os excluídos) dos lotes da fazenda, a partir de <paramref name="desde"/>.</summary>
    public async Task<IReadOnlyList<ProducaoLeite>> DaFazendaAsync(Guid fazendaId, DateOnly desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<LinhaProducao>(SqlProducao("x.fazenda_id = @fazendaId AND x.data >= @desde AND x.cancelado_em IS NULL")
            + " ORDER BY x.data DESC", new { fazendaId, desde })).Select(l => l.ParaDominio().Producao)];
    }

    public async Task<ProducaoLancada?> ObterAsync(Guid fazendaId, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QuerySingleOrDefaultAsync<LinhaProducao>(SqlProducao("x.fazenda_id = @fazendaId AND x.id = @id"), new { fazendaId, id }))
            ?.ParaDominio();
    }

    /// <summary>O leite que vale do lote num dia (nulo: o dia está livre).</summary>
    public async Task<ProducaoLeite?> DoDiaAsync(Guid loteId, DateOnly data, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QuerySingleOrDefaultAsync<LinhaProducao>(SqlProducao("x.lote_id = @loteId AND x.data = @data AND x.cancelado_em IS NULL"),
            new { loteId, data }))?.ParaDominio().Producao;
    }

    /// <summary>Os lotes de leite ativos da fazenda, pelo nome.</summary>
    public async Task<IReadOnlyList<LoteDeLeite>> LotesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid Id, string Nome, string Categoria, int Quantidade)>("""
            SELECT id, nome, categoria, quantidade FROM lote
            WHERE fazenda_id = @fazendaId AND ativo AND finalidade = 'leite'
            ORDER BY lower(nome)
            """, new { fazendaId });
        return [.. linhas.Select(l => new LoteDeLeite(l.Id, l.Nome, ValoresBanco.DoBanco<CategoriaLote>(l.Categoria), l.Quantidade))];
    }

    /// <summary>
    /// Grava o leite do dia. <see cref="ResultadoLeite.JaRegistrado"/>: o mesmo formulário (<paramref name="envio"/>) já foi
    /// gravado; <see cref="ResultadoLeite.DiaOcupado"/>: outro lançamento já tem o leite deste lote neste dia.
    /// </summary>
    public async Task<ResultadoLeite> LancarAsync(Guid fazendaId, Guid loteId, DateOnly data, decimal litros, int animais, Guid usuarioId,
        Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var gravou = await conexao.ExecuteAsync("""
            INSERT INTO leite_producao (fazenda_id, lote_id, data, litros, animais, usuario_id, envio)
            VALUES (@fazendaId, @loteId, @data, @litros, @animais, @usuarioId, @envio)
            ON CONFLICT DO NOTHING
            """, new { fazendaId, loteId, data, litros, animais, usuarioId, envio }) == 1;
        if (gravou) return ResultadoLeite.Gravado;
        return envio is not null && await conexao.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM leite_producao WHERE fazenda_id = @fazendaId AND envio = @envio)", new { fazendaId, envio })
            ? ResultadoLeite.JaRegistrado : ResultadoLeite.DiaOcupado;
    }

    /// <summary>
    /// Corrige no lugar. Com <paramref name="versao"/>, recusa se outra pessoa corrigiu depois que o formulário abriu (e também
    /// se, nesse meio-tempo, o novo dia passou a ter leite lançado).
    /// </summary>
    public async Task<ResultadoCorrecao> CorrigirAsync(Guid fazendaId, long id, DateOnly data, decimal litros, int animais, Guid usuarioId,
        DateTimeOffset? versao = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        await conexao.ExecuteAsync("SAVEPOINT corrigir", transaction: transacao);
        bool feito;
        try
        {
            feito = await conexao.ExecuteAsync($"""
                UPDATE leite_producao SET data = @data, litros = @litros, animais = @animais
                WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND {Rastros.MesmaVersao}
                """, new { id, fazendaId, data, litros, animais, versao }, transacao) == 1;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await conexao.ExecuteAsync("ROLLBACK TO SAVEPOINT corrigir", transaction: transacao);
            await transacao.CommitAsync(cancelamento);
            return ResultadoCorrecao.AlteradoPorOutro;
        }
        var resultado = feito ? ResultadoCorrecao.Corrigido : await Rastros.PorQueNaoCorrigiuAsync(conexao, transacao, "leite_producao", fazendaId, id);
        await transacao.CommitAsync(cancelamento);
        return resultado;
    }

    /// <summary>Exclui: sai das contas, mas fica guardado e no rastro.</summary>
    public Task<bool> ExcluirAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default) =>
        ExcluirAsync("leite_producao", fazendaId, id, usuarioId, cancelamento);

    // ------------------------------------------------------------------ venda do leite

    /// <summary>Todas as vendas do leite, as excluídas também, do dia mais novo para o mais antigo.</summary>
    public async Task<IReadOnlyList<VendaLeiteLancada>> VendasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<LinhaVenda>(SqlVenda("x.fazenda_id = @fazendaId") + " ORDER BY x.data DESC, x.id DESC", new { fazendaId }))
            .Select(l => l.ParaDominio())];
    }

    /// <summary>As vendas que valem (sem as excluídas), para as contas.</summary>
    public async Task<IReadOnlyList<VendaLeite>> VendasValendoAsync(Guid fazendaId, CancellationToken cancelamento = default) =>
        [.. (await VendasAsync(fazendaId, cancelamento)).Where(v => !v.Rastro.Excluido).Select(v => v.Venda)];

    public async Task<VendaLeiteLancada?> ObterVendaAsync(Guid fazendaId, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QuerySingleOrDefaultAsync<LinhaVenda>(SqlVenda("x.fazenda_id = @fazendaId AND x.id = @id"), new { fazendaId, id }))?.ParaDominio();
    }

    /// <summary>Grava a venda do leite. Falso quando o mesmo formulário (<paramref name="envio"/>) já foi gravado: não duplica.</summary>
    public async Task<bool> LancarVendaAsync(Guid fazendaId, DateOnly data, decimal litros, decimal valor, string? comprador, Guid usuarioId,
        Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO leite_venda (fazenda_id, data, litros, valor, comprador, usuario_id, envio)
            VALUES (@fazendaId, @data, @litros, @valor, @comprador, @usuarioId, @envio)
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, new { fazendaId, data, litros, valor, comprador = Texto(comprador), usuarioId, envio }) == 1;
    }

    /// <summary>Corrige no lugar. Com <paramref name="versao"/>, recusa se outra pessoa corrigiu depois que o formulário abriu.</summary>
    public async Task<ResultadoCorrecao> CorrigirVendaAsync(Guid fazendaId, long id, DateOnly data, decimal litros, decimal valor, string? comprador,
        Guid usuarioId, DateTimeOffset? versao = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync($"""
            UPDATE leite_venda SET data = @data, litros = @litros, valor = @valor, comprador = @comprador
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND {Rastros.MesmaVersao}
            """, new { id, fazendaId, data, litros, valor, comprador = Texto(comprador), versao }, transacao) == 1;
        var resultado = feito ? ResultadoCorrecao.Corrigido : await Rastros.PorQueNaoCorrigiuAsync(conexao, transacao, "leite_venda", fazendaId, id);
        await transacao.CommitAsync(cancelamento);
        return resultado;
    }

    /// <summary>Exclui: sai das contas, mas fica guardada e no rastro.</summary>
    public Task<bool> ExcluirVendaAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default) =>
        ExcluirAsync("leite_venda", fazendaId, id, usuarioId, cancelamento);

    // ------------------------------------------------------------------ comum

    private async Task<bool> ExcluirAsync(string tabela, Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync(
            $"UPDATE {tabela} SET cancelado_em = now() WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL",
            new { id, fazendaId }, transacao) == 1;
        await transacao.CommitAsync(cancelamento);
        return feito;
    }

    private static string? Texto(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static string SqlProducao(string filtro) => $"""
        SELECT x.id, x.lote_id AS "LoteId", x.data, x.litros, x.animais, {Rastros.Colunas}
        FROM leite_producao x {Rastros.Juncoes}
        WHERE {filtro}
        """;

    private static string SqlVenda(string filtro) => $"""
        SELECT x.id, x.data, x.litros, x.valor, x.comprador, {Rastros.Colunas}
        FROM leite_venda x {Rastros.Juncoes}
        WHERE {filtro}
        """;

    private sealed class LinhaProducao : LinhaComRastro
    {
        public long Id { get; set; }
        public Guid LoteId { get; set; }
        public DateOnly Data { get; set; }
        public decimal Litros { get; set; }
        public int Animais { get; set; }

        public ProducaoLancada ParaDominio() => new(new ProducaoLeite(Id, LoteId, Data, Litros, Animais), Rastro);
    }

    private sealed class LinhaVenda : LinhaComRastro
    {
        public long Id { get; set; }
        public DateOnly Data { get; set; }
        public decimal Litros { get; set; }
        public decimal Valor { get; set; }
        public string? Comprador { get; set; }

        public VendaLeiteLancada ParaDominio() => new(new VendaLeite(Id, Data, Litros, Valor, Comprador), Rastro);
    }
}
