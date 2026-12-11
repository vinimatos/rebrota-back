using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>Nota do corpo no banco: envio repetido, notas de meia em meia, lote de outra fazenda, as duas últimas por lote e nada se apaga.</summary>
public sealed class EscoreNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioEscore Repositorio => new(banco.Fabrica);

    private async Task<(Guid Usuario, Guid Fazenda, Guid Lote)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        var lote = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Vacas paridas', 'vaca', 30) RETURNING id", new { fazenda });
        return (usuario, fazenda, lote);
    }

    [FatoComBanco]
    public async Task Registrar_EnvioRepetido_EAsDuasUltimasPorLote()
    {
        var (usuario, fazenda, lote) = await CriarAsync();
        var envio = Guid.NewGuid();
        Assert.NotNull(await Repositorio.RegistrarAsync(fazenda, lote, new DateOnly(2026, 9, 1), 3.5m, 30, " todas ", usuario, envio));
        Assert.Null(await Repositorio.RegistrarAsync(fazenda, lote, new DateOnly(2026, 9, 1), 3.5m, 30, null, usuario, envio));
        await Repositorio.RegistrarAsync(fazenda, lote, new DateOnly(2026, 10, 1), 3, null, null, usuario);
        await Repositorio.RegistrarAsync(fazenda, lote, new DateOnly(2026, 11, 1), 2.5m, null, null, usuario);

        var notas = await Repositorio.DoLoteAsync(lote, 10);
        Assert.Equal([2.5m, 3m, 3.5m], notas.Select(n => n.Nota));
        Assert.Equal(("todas", (int?)30), (notas[2].Observacao, notas[2].Animais));

        var l = Assert.Single(await Repositorio.UltimasDaFazendaAsync(fazenda));
        Assert.Equal(("Vacas paridas", CategoriaLote.Vaca), (l.Nome, l.Categoria));
        Assert.Equal([2.5m, 3m], l.Notas.Select(n => n.Nota));
    }

    [FatoComBanco]
    public async Task NotaForaDaEscala_ELoteDeOutraFazenda_SaoRecusados_EAnularGuarda()
    {
        var (usuario, fazenda, lote) = await CriarAsync();
        var outra = await CriarAsync();
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.RegistrarAsync(fazenda, lote, new DateOnly(2026, 9, 1), 3.2m, null, null, usuario));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.RegistrarAsync(fazenda, lote, new DateOnly(2026, 9, 1), 5.5m, null, null, usuario));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.RegistrarAsync(fazenda, outra.Lote, new DateOnly(2026, 9, 1), 3, null, null, usuario));

        var id = (await Repositorio.RegistrarAsync(fazenda, lote, new DateOnly(2026, 9, 1), 3, null, null, usuario))!.Value;
        Assert.True(await Repositorio.AnularAsync(lote, id, usuario));
        Assert.False(await Repositorio.AnularAsync(lote, id, usuario));
        Assert.Empty(await Repositorio.DoLoteAsync(lote, 10));
        Assert.Empty(await Repositorio.UltimasDaFazendaAsync(fazenda));
        await using var c = await banco.Fabrica.AbrirAsync();
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM escore_corporal WHERE lote_id = @lote", new { lote }));
    }

    [FatoComBanco]
    public async Task LoteApagadoDeVez_LevaAsNotas()
    {
        var (usuario, fazenda, lote) = await CriarAsync();
        await Repositorio.RegistrarAsync(fazenda, lote, new DateOnly(2026, 9, 1), 3, null, null, usuario);
        await using var c = await banco.Fabrica.AbrirAsync();
        await c.ExecuteAsync("SELECT * FROM apagar_lote_de_vez(@lote)", new { lote });
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM escore_corporal WHERE lote_id = @lote", new { lote }));
    }
}
