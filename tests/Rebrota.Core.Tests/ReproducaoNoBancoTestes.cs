using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>
/// A estação de monta e o diagnóstico de prenhez no banco: estações que não se cruzam, exame só 30 dias depois do
/// começo da estação, os terços somando as prenhes, o reenvio que não grava duas vezes e nada se apaga.
/// </summary>
public sealed class ReproducaoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Inicio = new(2025, 11, 1);
    private static readonly DateOnly Fim = new(2026, 1, 29);

    private static async Task<(Guid Fazenda, Guid Usuario, Guid Vacas, Guid Bois)> FazendaAsync(NpgsqlConnection c)
    {
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Produtor', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Cria', 'Itaberaba', 'BA', @usuario, ST_Multi(ST_Buffer(ST_SetSRID(ST_MakePoint(-39.73, -11.71), 4674), 0.01)))
            RETURNING id
            """, new { usuario });
        var vacas = await c.ExecuteScalarAsync<Guid>("INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Vacas', 'vaca', 200) RETURNING id",
            new { fazenda });
        var bois = await c.ExecuteScalarAsync<Guid>("INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Bois', 'boi', 30) RETURNING id",
            new { fazenda });
        return (fazenda, usuario, vacas, bois);
    }

    [FatoComBanco]
    public async Task Estacao_NaoCruza_EReenvioGravaUmaVez()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (fazenda, usuario, _, _) = await FazendaAsync(c);
        var repositorio = new RepositorioReproducao(banco.Fabrica);
        var envio = Guid.NewGuid();

        var id = await repositorio.RegistrarEstacaoAsync(fazenda, Inicio, Fim, usuario, envio);
        Assert.NotNull(id);
        Assert.Null(await repositorio.RegistrarEstacaoAsync(fazenda, Inicio, Fim, usuario, envio));
        // Cruza com a primeira: recusada
        Assert.Null(await repositorio.RegistrarEstacaoAsync(fazenda, Fim.AddDays(-10), Fim.AddDays(60), usuario, null));
        var proxima = await repositorio.RegistrarEstacaoAsync(fazenda, Inicio.AddYears(1), Fim.AddYears(1), usuario, null);
        Assert.NotNull(proxima);
        Assert.False(await repositorio.CorrigirEstacaoAsync(fazenda, proxima!.Value, Fim.AddDays(-5), Fim.AddDays(60)));
        Assert.True(await repositorio.CorrigirEstacaoAsync(fazenda, id!.Value, Inicio, Fim.AddDays(10)));

        Assert.Equal([Fim.AddYears(1), Fim.AddDays(10)], (await repositorio.EstacoesAsync(fazenda)).Select(e => e.Fim));
        // Estação curta demais: o banco também recusa
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "INSERT INTO estacao_monta (fazenda_id, inicio, fim, usuario_id) VALUES (@fazenda, '2030-01-01', '2030-01-10', @usuario)", new { fazenda, usuario }));
    }

    [FatoComBanco]
    public async Task Exame_Depois30Dias_TercosSomam_ENadaSeApaga()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (fazenda, usuario, vacas, _) = await FazendaAsync(c);
        var repositorio = new RepositorioReproducao(banco.Fabrica);
        var estacao = (await repositorio.RegistrarEstacaoAsync(fazenda, Inicio, Fim, usuario, null))!.Value;
        var dia = Fim.AddDays(40);
        var envio = Guid.NewGuid();

        var id = await repositorio.RegistrarExameAsync(fazenda, vacas, estacao, dia, 200, 170, 120, 40, 10, usuario, envio);
        Assert.NotNull(id);
        Assert.Null(await repositorio.RegistrarExameAsync(fazenda, vacas, estacao, dia, 200, 170, 120, 40, 10, usuario, envio));
        var exame = Assert.Single(await repositorio.ExamesAsync(fazenda));
        Assert.Equal((170, 30, true), (exame.Prenhes, exame.Vazias, exame.TemTercos));

        // Antes de 30 dias da estação, terços que não somam, mais prenhes que examinadas: o banco recusa
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.RegistrarExameAsync(fazenda, vacas, estacao, Inicio.AddDays(20), 200, 170, null, null, null,
            usuario, null));
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.RegistrarExameAsync(fazenda, vacas, estacao, dia, 200, 170, 100, 40, 10, usuario, null));
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.RegistrarExameAsync(fazenda, vacas, estacao, dia, 200, 210, null, null, null, usuario, null));

        // Com exame, a estação não sai nem muda o começo para depois do exame
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "UPDATE estacao_monta SET cancelado_em = now(), cancelado_por = @usuario WHERE id = @estacao", new { usuario, estacao }));
        Assert.False(await repositorio.CorrigirEstacaoAsync(fazenda, estacao, dia.AddDays(-20), dia.AddDays(40)));

        // O lote de bois só entra com exame; tirado o exame, sai da conta e fica no banco
        Assert.Equal(["Vacas"], (await repositorio.LotesAsync(fazenda)).Select(l => l.Nome));
        Assert.True(await repositorio.AnularExameAsync(fazenda, id!.Value, usuario));
        Assert.Empty(await repositorio.ExamesAsync(fazenda));
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM diagnostico_prenhez WHERE fazenda_id = @fazenda", new { fazenda }));
    }
}
