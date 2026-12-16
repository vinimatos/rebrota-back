using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>A ficha da fonte (uma por dia), a medida do sal (sem duplicar, exclusão lógica), os lotes de cada fonte e os pastos longe da água.</summary>
public sealed class QualidadeAguaNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioQualidadeAgua Repositorio => new(banco.Fabrica);
    private static readonly DateOnly Dia = new(2026, 12, 16);

    private sealed record Fazenda(Guid Usuario, Guid Id, Guid Represa, long Cisterna, Guid PastoPerto, Guid PastoLonge);

    /// <summary>
    /// Fazenda de 2 × 2 km: uma represa pequena com um pasto do lado (tudo a menos de 300 m) e um pasto de 1 × 1 km com o
    /// bebedouro no canto (só o quarto de círculo de 300 m em volta dele fica perto).
    /// </summary>
    private async Task<Fazenda> CriarAsync(bool comAgua = true)
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Lia', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Tanque Novo', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        async Task<Guid> Area(string nome, string tipo, string wkt) => await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, @tipo, ST_GeomFromText(@wkt, 4674)) RETURNING id",
            new { fazenda, nome, tipo, wkt });
        var represa = comAgua
            ? await Area("Represa", "represa", "MULTIPOLYGON(((-41.695 -12.495,-41.694 -12.495,-41.694 -12.494,-41.695 -12.494,-41.695 -12.495)))")
            : Guid.Empty;
        var perto = await Area("Pasto da represa", "pasto", "MULTIPOLYGON(((-41.6965 -12.4965,-41.6955 -12.4965,-41.6955 -12.4955,-41.6965 -12.4955,-41.6965 -12.4965)))");
        var longe = await Area("Pasto grande", "pasto", "MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.50,-41.71 -12.50,-41.71 -12.51)))");
        var cisterna = await c.ExecuteScalarAsync<long>(
            "INSERT INTO estrutura (fazenda_id, tipo, nome, usuario_id) VALUES (@fazenda, 'cisterna', 'Cisterna', @usuario) RETURNING id", new { fazenda, usuario });
        if (comAgua)
            await c.ExecuteAsync("""
                INSERT INTO estrutura (fazenda_id, tipo, nome, usuario_id, ponto)
                VALUES (@fazenda, 'bebedouro', 'Bebedouro do canto', @usuario, ST_SetSRID(ST_MakePoint(-41.71, -12.51), 4674))
                """, new { fazenda, usuario });
        return new Fazenda(usuario, fazenda, represa, cisterna, perto, longe);
    }

    [FatoComBanco]
    public async Task Ficha_UmaPorDia_AUltimaVale_EFonteDeOutraFazendaRecusada()
    {
        var f = await CriarAsync();
        var outra = await CriarAsync();
        var primeira = new FichaFonte(Dia, true, CorAgua.Barrenta, false, EstadoBebedouro.NaoTem, null, false);
        await Repositorio.SalvarFichaAsync(f.Id, f.Represa, null, primeira, f.Usuario);
        await Repositorio.SalvarFichaAsync(f.Id, f.Represa, null, primeira with { Cor = CorAgua.Limpa }, f.Usuario);
        await Repositorio.SalvarFichaAsync(f.Id, null, f.Cisterna, new FichaFonte(Dia.AddDays(-3), null, null, null, EstadoBebedouro.Sujo, false, null), f.Usuario);
        await Repositorio.SalvarFichaAsync(f.Id, null, f.Cisterna, new FichaFonte(Dia, null, CorAgua.Limpa, null, EstadoBebedouro.Limpo, true, true), f.Usuario);

        var fichas = await Repositorio.FichasAsync(f.Id);
        Assert.Equal(2, fichas.Count);
        Assert.Equal(primeira with { Cor = CorAgua.Limpa }, fichas.Single(x => x.AreaId == f.Represa).Ficha);
        Assert.Equal(EstadoBebedouro.Limpo, fichas.Single(x => x.EstruturaId == f.Cisterna).Ficha.Bebedouro);
        await using var c = await banco.Fabrica.AbrirAsync();
        Assert.Equal(3, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM ficha_fonte_agua WHERE fazenda_id = @id", new { id = f.Id }));

        // Represa de outra fazenda, e o gado entrar na água só se pergunta da represa
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.SalvarFichaAsync(f.Id, outra.Represa, null, primeira, f.Usuario));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.SalvarFichaAsync(f.Id, null, f.Cisterna, primeira, f.Usuario));
    }

    [FatoComBanco]
    public async Task Medida_ReenvioNaoDuplica_ExcluiSemApagar_EValorAbsurdoRecusado()
    {
        var f = await CriarAsync();
        var envio = Guid.NewGuid();
        Assert.True(await Repositorio.RegistrarMedidaAsync(f.Id, null, f.Cisterna, Dia, 1200, UnidadeSal.UsCm, f.Usuario, envio));
        Assert.False(await Repositorio.RegistrarMedidaAsync(f.Id, null, f.Cisterna, Dia, 1200, UnidadeSal.UsCm, f.Usuario, envio));
        Assert.True(await Repositorio.RegistrarMedidaAsync(f.Id, f.Represa, null, Dia.AddDays(-1), 6.6m, UnidadeSal.MsCm, f.Usuario, null));
        var medidas = await Repositorio.MedidasAsync(f.Id);
        Assert.Equal([(1200m, UnidadeSal.UsCm), (6.6m, UnidadeSal.MsCm)], medidas.Select(m => (m.Valor, m.Unidade)));

        Assert.True(await Repositorio.ExcluirMedidaAsync(f.Id, medidas[0].Id, f.Usuario));
        Assert.False(await Repositorio.ExcluirMedidaAsync(f.Id, medidas[0].Id, f.Usuario));
        Assert.Single(await Repositorio.MedidasAsync(f.Id));
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM medida_sal_agua WHERE fazenda_id = @id", new { id = f.Id }));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.RegistrarMedidaAsync(f.Id, null, f.Cisterna, Dia, 500, UnidadeSal.MsCm, f.Usuario, null));
    }

    [FatoComBanco]
    public async Task Lotes_DaFontePrincipalEDasOutras()
    {
        var f = await CriarAsync();
        await using var c = await banco.Fabrica.AbrirAsync();
        var vacas = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO lote (fazenda_id, nome, categoria, quantidade, represa_id) VALUES (@fazenda, 'Vacas', 'vaca', 30, @represa) RETURNING id
            """, new { fazenda = f.Id, represa = f.Represa });
        await c.ExecuteAsync("INSERT INTO lote_agua_outra (lote_id, estrutura_id) VALUES (@vacas, @cisterna)", new { vacas, cisterna = f.Cisterna });
        await c.ExecuteAsync("INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Bois', 'boi', 10)", new { fazenda = f.Id });

        var lotes = await Repositorio.LotesAsync(f.Id);
        Assert.Equal(["Bois", "Vacas"], lotes.Select(l => l.Nome));
        Assert.Empty(lotes[0].Fontes);
        Assert.Equal([new FonteDoLote(f.Represa, null), new FonteDoLote(null, f.Cisterna)], lotes[1].Fontes);
    }

    [FatoComBanco]
    public async Task Longe_SoOPastoComParteAMaisDe300m_ESemAguaNoMapaENulo()
    {
        var f = await CriarAsync();
        var longe = Assert.Single((await Repositorio.PastosLongeDaAguaAsync(f.Id, RegraQualidadeAgua.DistanciaMaximaM))!);
        Assert.Equal(f.PastoLonge, longe.AreaId);
        // Pasto de cerca de 277 tarefas; perto do bebedouro do canto, um quarto de círculo de 300 m (cerca de 16 tarefas)
        Assert.InRange(longe.Tarefas, 270m, 285m);
        Assert.InRange(longe.Tarefas - longe.TarefasLonge, 14m, 18m);

        var seca = await CriarAsync(comAgua: false);
        Assert.Null(await Repositorio.PastosLongeDaAguaAsync(seca.Id, RegraQualidadeAgua.DistanciaMaximaM));
    }
}
