using Dapper;
using Npgsql;
using Rebrota.Core.Dados;

namespace Rebrota.Core.Tests;

/// <summary>Vedação no banco: uma aberta por pasto, envio repetido, lote que entra libera sozinho, represa recusada e nada se apaga.</summary>
public sealed class VedacaoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioVedacao Repositorio => new(banco.Fabrica);

    private sealed record Cenario(Guid UsuarioId, Guid FazendaId, Guid PastoId, Guid OutroId, Guid RepresaId, Guid LoteId);

    private async Task<Cenario> CriarAsync()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        async Task<Guid> Area(string nome, string tipo, string wkt) => await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, @tipo, ST_GeomFromText(@wkt, 4674)) RETURNING id
            """, new { fazenda, nome, tipo, wkt });
        var pasto = await Area("Pasto de Cima", "pasto", "MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.50,-41.71 -12.50,-41.71 -12.51)))");
        var outro = await Area("Pasto de Baixo", "pasto", "MULTIPOLYGON(((-41.70 -12.51,-41.69 -12.51,-41.69 -12.50,-41.70 -12.50,-41.70 -12.51)))");
        var represa = await Area("Açude", "represa", "MULTIPOLYGON(((-41.705 -12.495,-41.704 -12.495,-41.704 -12.494,-41.705 -12.494,-41.705 -12.495)))");
        var lote = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', 40) RETURNING id", new { fazenda });
        await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, @outro, '2026-01-10')", new { lote, outro });
        return new(usuario, fazenda, pasto, outro, represa, lote);
    }

    [FatoComBanco]
    public async Task Vedar_UmaAbertaPorPasto_EMesmoEnvioNaoGravaDeNovo()
    {
        var c = await CriarAsync();
        var envio = Guid.NewGuid();
        var id = await Repositorio.VedarAsync(c.FazendaId, c.PastoId, new DateOnly(2026, 3, 5), 60, c.UsuarioId, envio);
        Assert.NotNull(id);
        Assert.Null(await Repositorio.VedarAsync(c.FazendaId, c.PastoId, new DateOnly(2026, 3, 5), 60, c.UsuarioId, envio));
        // Outra vedação aberta no mesmo pasto: o índice único recusa (sem gravar)
        Assert.Null(await Repositorio.VedarAsync(c.FazendaId, c.PastoId, new DateOnly(2026, 3, 6), null, c.UsuarioId, Guid.NewGuid()));

        var v = Assert.Single(await Repositorio.AbertasAsync(c.FazendaId));
        Assert.Equal((id!.Value, "Pasto de Cima", new DateOnly(2026, 3, 5), (int?)60, true), (v.Id, v.AreaNome, v.Desde, v.Dias, v.Aberta));
        Assert.Equal(new DateOnly(2026, 5, 4), v.ProntaEm);
    }

    [FatoComBanco]
    public async Task LoteQueEntra_LiberaAVedacaoNoDiaEmQueEntrou()
    {
        var c = await CriarAsync();
        await Repositorio.VedarAsync(c.FazendaId, c.PastoId, new DateOnly(2026, 3, 5), null, c.UsuarioId);

        await using var conexao = await banco.Fabrica.AbrirAsync();
        await conexao.ExecuteAsync("UPDATE lote_local SET ate = '2026-06-10' WHERE lote_id = @LoteId AND ate IS NULL", c);
        await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@LoteId, @PastoId, '2026-06-10')", c);

        Assert.Empty(await Repositorio.AbertasAsync(c.FazendaId));
        var v = Assert.Single(await Repositorio.DaAreaAsync(c.PastoId, 5));
        Assert.Equal((new DateOnly(2026, 6, 10), true), (v.LiberadaEm, v.LiberadaPorLote));
        // Liberada, o pasto pode ser vedado de novo
        Assert.NotNull(await Repositorio.VedarAsync(c.FazendaId, c.PastoId, new DateOnly(2026, 7, 1), null, c.UsuarioId));
    }

    [FatoComBanco]
    public async Task Liberar_ECancelar_SoAAberta_ENadaSeApaga()
    {
        var c = await CriarAsync();
        var id = (await Repositorio.VedarAsync(c.FazendaId, c.PastoId, new DateOnly(2026, 3, 5), null, c.UsuarioId))!.Value;
        // Antes do começo não libera
        Assert.False(await Repositorio.LiberarAsync(c.PastoId, id, new DateOnly(2026, 3, 1)));
        Assert.True(await Repositorio.LiberarAsync(c.PastoId, id, new DateOnly(2026, 5, 20)));
        Assert.False(await Repositorio.LiberarAsync(c.PastoId, id, new DateOnly(2026, 5, 21)));
        var v = Assert.Single(await Repositorio.DaAreaAsync(c.PastoId, 5));
        Assert.Equal((new DateOnly(2026, 5, 20), false), (v.LiberadaEm, v.LiberadaPorLote));

        Assert.True(await Repositorio.CancelarAsync(c.PastoId, id, c.UsuarioId));
        Assert.False(await Repositorio.CancelarAsync(c.PastoId, id, c.UsuarioId));
        Assert.Empty(await Repositorio.DaAreaAsync(c.PastoId, 5));
        await using var conexao = await banco.Fabrica.AbrirAsync();
        Assert.Equal(1, await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM vedacao WHERE area_id = @PastoId", c));
    }

    [FatoComBanco]
    public async Task Represa_EAreaDeOutraFazenda_SaoRecusadas()
    {
        var c = await CriarAsync();
        var outra = await CriarAsync();
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.VedarAsync(c.FazendaId, c.RepresaId, new DateOnly(2026, 3, 5), null, c.UsuarioId));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.VedarAsync(c.FazendaId, outra.PastoId, new DateOnly(2026, 3, 5), null, c.UsuarioId));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.VedarAsync(c.FazendaId, c.PastoId, new DateOnly(2026, 3, 5), 0, c.UsuarioId));
    }
}
