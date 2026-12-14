using Dapper;
using Npgsql;
using Rebrota.Core.Dados;

namespace Rebrota.Core.Tests;

/// <summary>
/// A função do banco <c>apagar_lote_de_vez</c> (o app não a chama mais: só quem mexe direto no banco): sai tudo do lote e
/// só dele; fora da função, o histórico continua travado.
/// </summary>
public sealed class ApagarLoteNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private sealed record Lotes(Guid Teste, Guid Outro);

    private async Task<Lotes> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        async Task<Guid> Lote(string nome)
        {
            var id = await c.ExecuteScalarAsync<Guid>(
                "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, @nome, 'garrote', 20) RETURNING id", new { fazenda, nome });
            // Dois lugares (um fechado), pesagem com correção, ração encerrada e uma edição
            await c.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@id, NULL, '2026-10-01')", new { id });
            await c.ExecuteAsync("UPDATE lote_local SET ate = '2026-11-01' WHERE lote_id = @id", new { id });
            await c.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@id, NULL, '2026-11-01')", new { id });
            var pesagem = await c.ExecuteScalarAsync<long>(
                "INSERT INTO pesagem (lote_id, data, peso_medio_kg, qtd_animais, usuario_id) VALUES (@id, '2026-11-02', 300, 20, @usuario) RETURNING id",
                new { id, usuario });
            await c.ExecuteAsync(
                "INSERT INTO pesagem (lote_id, data, peso_medio_kg, qtd_animais, usuario_id, corrige_id) VALUES (@id, '2026-11-02', 310, 20, @usuario, @pesagem)",
                new { id, usuario, pesagem });
            await c.ExecuteAsync("INSERT INTO suplemento (lote_id, tipo, kg_dia_por_animal, desde) VALUES (@id, 'sal_mineral', 0.1, '2026-11-01')", new { id });
            await c.ExecuteAsync("UPDATE suplemento SET ate = '2026-11-05' WHERE lote_id = @id", new { id });
            await c.ExecuteAsync("""
                INSERT INTO lote_alteracao (lote_id, campo, antes, depois, data, usuario_id) VALUES (@id, 'quantidade', '19', '20', '2026-11-03', @usuario)
                """, new { id, usuario });
            return id;
        }
        return new Lotes(await Lote("Teste gado"), await Lote("Garrotes"));
    }

    private async Task<int> ContarAsync(Guid lote)
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        return await c.ExecuteScalarAsync<int>("""
            SELECT ((SELECT count(*) FROM lote WHERE id = @lote) + (SELECT count(*) FROM lote_local WHERE lote_id = @lote)
                  + (SELECT count(*) FROM pesagem WHERE lote_id = @lote) + (SELECT count(*) FROM suplemento WHERE lote_id = @lote)
                  + (SELECT count(*) FROM lote_alteracao WHERE lote_id = @lote))::int
            """, new { lote });
    }

    private sealed record LoteApagado(int Locais, int Pesagens, int Suplementos, int Alteracoes);

    private async Task<LoteApagado?> ApagarAsync(Guid lote)
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        return await c.QuerySingleOrDefaultAsync<LoteApagado>(
            "SELECT locais, pesagens, suplementos, alteracoes FROM apagar_lote_de_vez(@lote)", new { lote });
    }

    [FatoComBanco]
    public async Task ApagarDeVez_TiraOLoteETudoDele_SoDele()
    {
        var lotes = await CriarAsync();

        var apagado = await ApagarAsync(lotes.Teste);

        Assert.Equal(new LoteApagado(Locais: 2, Pesagens: 2, Suplementos: 1, Alteracoes: 1), apagado);
        Assert.Equal(0, await ContarAsync(lotes.Teste));
        Assert.Equal(7, await ContarAsync(lotes.Outro));
        // Lote que não existe (ou já apagado)
        Assert.Null(await ApagarAsync(lotes.Teste));
    }

    [FatoComBanco]
    public async Task ForaDaFuncao_HistoricoContinuaTravado()
    {
        var lotes = await CriarAsync();
        await using var c = await banco.Fabrica.AbrirAsync();
        foreach (var tabela in new[] { "lote_local", "pesagem", "suplemento" })
            await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync($"DELETE FROM {tabela} WHERE lote_id = @Outro", lotes));
        // Marcar outro lote na transação não libera este
        await using var t = await c.BeginTransactionAsync();
        await c.ExecuteAsync("SELECT set_config('rebrota.apagar_lote', @Teste::text, true)", lotes, t);
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM pesagem WHERE lote_id = @Outro", lotes, t));
    }
}
