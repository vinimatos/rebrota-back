using Dapper;
using Npgsql;
using Rebrota.Core.Dados;

namespace Rebrota.Core.Tests;

/// <summary>
/// A faixa normal recalculada pela aplicação depois do job diário do satélite: só as áreas que ganharam leitura válida
/// depois da última conta, e todas na virada do ano; desenho trocado zera a marca.
/// </summary>
public sealed class FaixaNormalNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private const string Fuso = "America/Bahia";

    private static async Task<Guid> AreaComHistoricoAsync(NpgsqlConnection c)
    {
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Produtor', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Itaberaba', 'BA', @usuario, ST_Multi(ST_Buffer(ST_SetSRID(ST_MakePoint(-39.73, -11.71), 4674), 0.01)))
            RETURNING id
            """, new { usuario });
        var area = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, 'Manga', 'Manga', 'pasto', ST_Multi(ST_Buffer(ST_SetSRID(ST_MakePoint(-39.73, -11.71), 4674), 0.005)))
            RETURNING id
            """, new { fazenda });
        // Uma leitura válida em novembro de 2021 a 2025, como o job grava
        for (var ano = 2021; ano <= 2025; ano++)
            await GravarLeituraAsync(c, area, new DateOnly(ano, 11, 10), 0.3 + (ano - 2021) * 0.01);
        return area;
    }

    private static async Task GravarLeituraAsync(NpgsqlConnection c, Guid area, DateOnly dia, double ndvi)
    {
        var cena = $"S2B_24LUM_{dia:yyyyMMdd}_{Guid.NewGuid():N}";
        var imagem = await c.ExecuteScalarAsync<long>(
            "INSERT INTO imagem (data, satelite, cena_id) VALUES (@dia, 'sentinel-2b', @cena) RETURNING id", new { dia, cena });
        await c.ExecuteAsync("""
            INSERT INTO leitura (area_id, imagem_id, ndvi, ndti, pct_limpa, valida) VALUES (@area, @imagem, @ndvi, 0.1, 95, true)
            """, new { area, imagem, ndvi });
    }

    [FatoComBanco]
    public async Task LeituraNova_RecalculaUmaVez_EAnoNovoRecalculaDeNovo()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var area = await AreaComHistoricoAsync(c);
        var faixas = new RepositorioFaixaNormal(banco.Fabrica);

        Assert.Contains(area, await faixas.AreasParaRecalcularAsync(2026, Fuso));
        await faixas.RecalcularAsync([area], 2026);
        Assert.Equal(5, await c.ExecuteScalarAsync<int>(
            "SELECT anos_usados FROM faixa_normal WHERE area_id = @area AND indice = 'ndvi' AND mes = 11", new { area }));
        Assert.DoesNotContain(area, await faixas.AreasParaRecalcularAsync(2026, Fuso));

        // Leitura nova do job: entra na próxima rodada
        await GravarLeituraAsync(c, area, new DateOnly(2026, 12, 1), 0.4);
        Assert.Contains(area, await faixas.AreasParaRecalcularAsync(2026, Fuso));
        await faixas.RecalcularAsync([area], 2026);
        Assert.DoesNotContain(area, await faixas.AreasParaRecalcularAsync(2026, Fuso));

        // Virada do ano: 2026 passa a contar na faixa
        Assert.Contains(area, await faixas.AreasParaRecalcularAsync(2027, Fuso));
    }

    [FatoComBanco]
    public async Task DesenhoTrocado_ZeraAMarcaDoJobEDaFaixa()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var area = await AreaComHistoricoAsync(c);
        await new RepositorioFaixaNormal(banco.Fabrica).RecalcularAsync([area], 2026);
        await c.ExecuteAsync("UPDATE area SET satelite_lido_ate = '2026-12-10' WHERE id = @area", new { area });

        await c.ExecuteAsync("""
            UPDATE area SET geom = ST_Multi(ST_Buffer(ST_SetSRID(ST_MakePoint(-39.73, -11.71), 4674), 0.004)) WHERE id = @area
            """, new { area });

        var (lido, faixa) = await c.QuerySingleAsync<(DateOnly?, DateTime?)>(
            "SELECT satelite_lido_ate, faixa_calculada_em FROM area WHERE id = @area", new { area });
        Assert.Null(lido);
        Assert.Null(faixa);
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM faixa_normal WHERE area_id = @area", new { area }));
    }
}
