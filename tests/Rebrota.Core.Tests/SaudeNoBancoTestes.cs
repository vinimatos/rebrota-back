using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>Saúde do rebanho no banco: a morte mexe no lote, o envio repetido não duplica e nada se apaga.</summary>
public sealed class SaudeNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioSaude Repositorio => new(banco.Fabrica);
    private static readonly DateOnly Dia = new(2026, 11, 17);

    private async Task<(Guid Usuario, Guid Fazenda, Guid Lote)> CriarAsync(int quantidade = 40)
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        var lote = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', @quantidade) RETURNING id", new { fazenda, quantidade });
        await c.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, NULL, '2026-10-01')", new { lote });
        return (usuario, fazenda, lote);
    }

    [FatoComBanco]
    public async Task Morte_BaixaAQuantidadeERegistraNoLote()
    {
        var (usuario, fazenda, lote) = await CriarAsync();
        Assert.Equal(ResultadoSaude.Gravado, await Repositorio.RegistrarAsync(fazenda, lote, TipoSaude.Morte, Dia, "Picada de cobra", null, 2, null, null, null, usuario));
        await using var c = await banco.Fabrica.AbrirAsync();
        Assert.Equal(38, await c.ExecuteScalarAsync<int>("SELECT quantidade FROM lote WHERE id = @lote", new { lote }));
        Assert.Equal(("40", "38"), await c.QuerySingleAsync<(string, string)>("SELECT antes, depois FROM lote_alteracao WHERE lote_id = @lote", new { lote }));
        // A morte não se exclui pelo app nem pelo banco
        var id = (await Repositorio.EventosAsync(fazenda)).Single().Id;
        Assert.False(await Repositorio.ExcluirAsync(fazenda, id, usuario));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE evento_saude SET cancelado_em = now(), cancelado_por = @usuario WHERE id = @id", new { id, usuario }));
    }

    [FatoComBanco]
    public async Task MorteDeTodos_EncerraOLote()
    {
        var (usuario, fazenda, lote) = await CriarAsync(quantidade: 3);
        Assert.Equal(ResultadoSaude.LoteEncerrado, await Repositorio.RegistrarAsync(fazenda, lote, TipoSaude.Morte, Dia, null, null, 3, null, null, null, usuario));
        await using var c = await banco.Fabrica.AbrirAsync();
        Assert.Equal(("morreram", false), await c.QuerySingleAsync<(string, bool)>("SELECT motivo_encerramento, ativo FROM lote WHERE id = @lote", new { lote }));
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM lote_local WHERE lote_id = @lote AND ate IS NULL", new { lote }));
    }

    [FatoComBanco]
    public async Task MesmoEnvio_GravaUmaVez_EExclusaoSoMarca()
    {
        var (usuario, fazenda, lote) = await CriarAsync();
        var envio = Guid.NewGuid();
        Assert.Equal(ResultadoSaude.Gravado, await Repositorio.RegistrarAsync(fazenda, lote, TipoSaude.Vacina, Dia, "Aftosa", "5 ml", null, 180, null, Dia.AddDays(30), usuario, envio));
        Assert.Equal(ResultadoSaude.JaRegistrado, await Repositorio.RegistrarAsync(fazenda, lote, TipoSaude.Vacina, Dia, "Aftosa", "5 ml", null, 180, null, Dia.AddDays(30), usuario, envio));
        var evento = Assert.Single(await Repositorio.EventosAsync(fazenda));
        Assert.Equal((Dia.AddDays(30), 180m), (evento.ProximaDose!.Value, evento.Custo!.Value));
        Assert.True(await Repositorio.ExcluirAsync(fazenda, evento.Id, usuario));
        Assert.Empty(await Repositorio.EventosAsync(fazenda));
        await using var c = await banco.Fabrica.AbrirAsync();
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM evento_saude WHERE lote_id = @lote", new { lote }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM evento_saude WHERE lote_id = @lote", new { lote }));
    }

    [FatoComBanco]
    public async Task Remedio_GuardaOrdenaPelaValidadeEAcaba()
    {
        var (usuario, fazenda, _) = await CriarAsync();
        var envio = Guid.NewGuid();
        Assert.True(await Repositorio.RegistrarRemedioAsync(fazenda, " Ivermectina ", "2 frascos", new DateOnly(2027, 3, 1), usuario, envio));
        Assert.False(await Repositorio.RegistrarRemedioAsync(fazenda, "Ivermectina", "2 frascos", new DateOnly(2027, 3, 1), usuario, envio));
        Assert.True(await Repositorio.RegistrarRemedioAsync(fazenda, "Soro", null, null, usuario));
        Assert.True(await Repositorio.RegistrarRemedioAsync(fazenda, "Aftosa", null, new DateOnly(2026, 12, 1), usuario));
        var lista = await Repositorio.RemediosAsync(fazenda);
        Assert.Equal(["Aftosa", "Ivermectina", "Soro"], lista.Select(r => r.Nome));
        Assert.True(await Repositorio.RemedioAcabouAsync(fazenda, lista[0].Id, usuario));
        Assert.Equal(2, (await Repositorio.RemediosAsync(fazenda)).Count);
    }

    [FatoComBanco]
    public async Task Carencia_GravaNoRemedio_ENuncaNaDoenca()
    {
        var (usuario, fazenda, lote) = await CriarAsync();
        Assert.Equal(ResultadoSaude.Gravado, await Repositorio.RegistrarAsync(fazenda, lote, TipoSaude.Vermifugo, Dia, "Ivermectina", null, null, null, null,
            null, usuario, carenciaDias: 35));
        var evento = Assert.Single(await Repositorio.EventosAsync(fazenda));
        Assert.Equal((35, Dia.AddDays(35)), (evento.CarenciaDias!.Value, evento.LiberaEm!.Value));

        // O banco recusa carência fora de 1 a 365 e em doença, morte ou veterinário
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.RegistrarAsync(fazenda, lote, TipoSaude.Doenca, Dia, "Diarreia", null, null, null,
            null, null, usuario, carenciaDias: 10));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.RegistrarAsync(fazenda, lote, TipoSaude.Tratamento, Dia, "Antibiótico", null, null,
            null, null, null, usuario, carenciaDias: 400));
        Assert.Single(await Repositorio.EventosAsync(fazenda));
    }
}
