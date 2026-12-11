using System.Text;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Sentinel-2 e Landsat no mesmo dia: no banco vale o Sentinel-2, nas fotos e na faixa normal, como no script.</summary>
public sealed class LandsatNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    [FatoComBanco]
    public async Task MesmoDia_SentinelAntesDoLandsat_NasFotosENaFaixa()
    {
        Guid usuario, fazenda, area;
        await using (var c = await banco.Fabrica.AbrirAsync())
        {
            usuario = await c.ExecuteScalarAsync<Guid>(
                "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
                new { login = Guid.NewGuid().ToString("N") });
            fazenda = await c.ExecuteScalarAsync<Guid>(
                "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
            area = await c.ExecuteScalarAsync<Guid>("""
                INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
                VALUES (@fazenda, 'Caatinga', 'Caatinga', 'caatinga',
                        ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
                RETURNING id
                """, new { fazenda });
        }
        // 10/9/2025: o Landsat 100% limpo e o Sentinel-2 85%; vale o Sentinel-2 (0,30). Em 2026, só o Landsat.
        var csv = """
            data,item,satelite,nuvem_cena_pct,zona,pixels_zona,pixels_validos_pct,ndvi,ndti,ndvi_p25,ndvi_p75
            2025-09-10,LC08_L2SP_216068_20250910_02_T1,landsat-8,1,caatinga,180,100,0.50,0.20,,
            2025-09-10,S2B_24LVN_20250910_0_L2A,sentinel-2b,20,caatinga,1600,85,0.30,0.10,,
            2026-09-13,LC09_L2SP_216068_20260913_02_T1,landsat-9,1,caatinga,180,100,0.25,0.09,,
            """;
        var plano = ResultadoDoScript.Planejar(ResultadoDoScript.Ler(new MemoryStream(Encoding.UTF8.GetBytes(csv))), [(area, "Caatinga")]);

        var leituras = new RepositorioLeituras(banco.Fabrica);
        Assert.False(await leituras.TemFotoDoLandsatAsync(fazenda));
        await new RepositorioImportacao(banco.Fabrica).GravarAsync(fazenda, "serie_cenas.csv", plano, usuario, 2026);
        Assert.True(await leituras.TemFotoDoLandsatAsync(fazenda));

        var fotos = (await leituras.ValidasAsync([area], new DateOnly(2018, 1, 1)))[area];
        Assert.Equal([new DateOnly(2025, 9, 10), new DateOnly(2026, 9, 13)], fotos.Select(f => f.Data));
        Assert.Equal(0.30, fotos[0].Ndvi);
        var setembro = (await leituras.FaixasAsync([area]))[area].Single(f => f.Indice == Indice.Ndvi && f.Mes == 9);
        Assert.Equal(new Dictionary<int, double> { [2025] = 0.30 }, setembro.ValoresAnuais);
        await using var conexao = await banco.Fabrica.AbrirAsync();
        Assert.Equal(["landsat-8", "landsat-9", "sentinel-2b"],
            (await conexao.QueryAsync<string>("SELECT satelite FROM imagem ORDER BY satelite")).ToList());
    }

    [FatoComBanco]
    public async Task AvisoDosDoisSatelites_GravaUmaVezEAbrirMarcaComoVisto()
    {
        Guid usuario, fazenda;
        await using (var c = await banco.Fabrica.AbrirAsync())
        {
            usuario = await c.ExecuteScalarAsync<Guid>(
                "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
                new { login = Guid.NewGuid().ToString("N") });
            fazenda = await c.ExecuteScalarAsync<Guid>(
                "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        }
        var regra = new ServicoMudancaDoPasto();
        var repositorio = new RepositorioNotificacoes(banco.Fabrica);
        var hoje = new DateOnly(2026, 12, 2);

        Assert.Equal(1, await repositorio.GravarAsync(fazenda, regra.NotificacaoDoisSatelites(fazenda, true, hoje)));
        Assert.Equal(0, await repositorio.GravarAsync(fazenda, regra.NotificacaoDoisSatelites(fazenda, true, hoje.AddDays(1))));

        var aviso = Assert.Single(await repositorio.DoUsuarioAsync(usuario, fazenda));
        Assert.Equal(TipoNotificacao.DoisSatelites, aviso.Tipo);
        Assert.False(aviso.Lida);
        Assert.Equal((true, $"/fazenda/{fazenda}"), await repositorio.AbrirAsync(aviso.Id, usuario));
        Assert.True(Assert.Single(await repositorio.DoUsuarioAsync(usuario, fazenda)).Lida);
    }
}
