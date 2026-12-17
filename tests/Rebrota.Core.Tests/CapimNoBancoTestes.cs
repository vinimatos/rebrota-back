using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>Altura do capim e corte de 1 m² no banco: foto guardada, só da própria área, e as travas.</summary>
public sealed class CapimNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioCapim Repositorio => new(banco.Fabrica);

    private async Task<(Guid Usuario, Guid Area, Guid Outra)> CriarAsync()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        async Task<Guid> Area(string nome, string wkt) => await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, 'pasto', ST_GeomFromText(@wkt, 4674)) RETURNING id",
            new { fazenda, nome, wkt });
        return (usuario, await Area("Pasto de Cima", "MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.49,-41.71 -12.49,-41.71 -12.51)))"),
            await Area("Pasto de Baixo", "MULTIPOLYGON(((-41.70 -12.51,-41.69 -12.51,-41.69 -12.49,-41.70 -12.49,-41.70 -12.51)))"));
    }

    [FatoComBanco]
    public async Task Medida_ComFotoSoAbreNaPropriaArea()
    {
        var (usuario, area, outra) = await CriarAsync();
        var id = (await Repositorio.RegistrarMedidaAsync(area, new DateOnly(2026, 11, 17), AlturaCapim.Joelho, null,
            new FotoRetorno("image/jpeg", [1, 2, 3]), usuario))!.Value;
        await Repositorio.RegistrarMedidaAsync(area, new DateOnly(2026, 11, 2), AlturaCapim.Cintura, null, null, usuario);

        var medidas = await Repositorio.MedidasAsync(area, 4);
        Assert.Equal([new MedidaCapim(id, new DateOnly(2026, 11, 17), AlturaCapim.Joelho, true)], medidas.Take(1));
        Assert.False(medidas[1].TemFoto);
        Assert.Equal([1, 2, 3], (await Repositorio.FotoAsync("medida", id, area))!.Conteudo);
        Assert.Null(await Repositorio.FotoAsync("medida", id, outra));
        Assert.Null(await Repositorio.FotoAsync("qualquer", id, area));
    }

    [FatoComBanco]
    public async Task MedidaECorte_MesmoEnvioGravaUmaVezSo()
    {
        var (usuario, area, _) = await CriarAsync();
        var envio = Guid.NewGuid();
        Assert.NotNull(await Repositorio.RegistrarMedidaAsync(area, new DateOnly(2026, 11, 17), AlturaCapim.Joelho, null, null, usuario, envio));
        Assert.Null(await Repositorio.RegistrarMedidaAsync(area, new DateOnly(2026, 11, 17), AlturaCapim.Joelho, null, null, usuario, envio));
        Assert.NotNull(await Repositorio.RegistrarCorteAsync(area, new DateOnly(2026, 11, 17), 1.1m, null, null, usuario, envio));
        Assert.Null(await Repositorio.RegistrarCorteAsync(area, new DateOnly(2026, 11, 17), 1.1m, null, null, usuario, envio));
        // Sem código (formulário antigo), cada envio grava
        Assert.NotNull(await Repositorio.RegistrarMedidaAsync(area, new DateOnly(2026, 11, 17), AlturaCapim.Joelho, null, null, usuario));
        Assert.Equal(2, (await Repositorio.MedidasAsync(area, 10)).Count);
        Assert.Single(await Repositorio.CortesAsync(area, 10));
    }

    [FatoComBanco]
    public async Task Corte_GuardaEOBancoRecusaPesoForaDaFaixa()
    {
        var (usuario, area, _) = await CriarAsync();
        await Repositorio.RegistrarCorteAsync(area, new DateOnly(2026, 11, 17), 1.25m, "  perto da aguada ", null, usuario);

        var corte = Assert.Single(await Repositorio.CortesAsync(area, 3));
        Assert.Equal(1.25m, corte.PesoKg);
        Assert.Equal("perto da aguada", corte.Observacao);
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.RegistrarCorteAsync(area, new DateOnly(2026, 11, 17), 25m, null, null, usuario));
        await using var conexao = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO medida_capim (area_id, data, altura, usuario_id) VALUES (@area, '2026-11-17', 'pescoco', @usuario)", new { area, usuario }));
        // A cobertura sem o estado (as duas vêm juntas, ou nenhuma nas medidas de antes da escala única)
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO medida_capim (area_id, data, altura, cobertura, usuario_id) VALUES (@area, '2026-11-17', 'tornozelo', 'pouca', @usuario)",
            new { area, usuario }));
    }
}
