using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// As duas previsões do tempo no banco: a mais recente de cada fonte, o que cada uma previu na véspera conferido com a
/// chuva medida, a escolha e a busca do MET de 6 em 6 horas.
/// </summary>
public sealed class PrevisaoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);

    private static async Task<Guid> FazendaAsync(NpgsqlConnection c)
    {
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Produtor', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        return await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Caatinga', 'Itaberaba', 'BA', @usuario, ST_Multi(ST_Buffer(ST_SetSRID(ST_MakePoint(-39.73, -11.71), 4674), 0.01)))
            RETURNING id
            """, new { usuario });
    }

    private static IReadOnlyList<PrevisaoDia> Dias(DateOnly desde, int n, double mm, double? et0 = null) =>
        [.. Enumerable.Range(0, n).Select(i => new PrevisaoDia(desde.AddDays(i), mm, null, 32, 50, et0))];

    [FatoComBanco]
    public async Task DuasFontes_AEscolhidaNosPrimeirosDias_EAOutraDepois()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var fazenda = await FazendaAsync(c);
        var repositorio = new RepositorioChuva(banco.Fabrica);

        // A busca de ontem fica guardada, mas vale a de hoje, de cada fonte
        await repositorio.GravarPrevisaoAsync(fazenda, Hoje.AddDays(-1), Dias(Hoje.AddDays(-1), 16, 30));
        await repositorio.GravarPrevisaoAsync(fazenda, Hoje, Dias(Hoje, 16, 1, 5.5));
        await repositorio.GravarPrevisaoAsync(fazenda, Hoje, Dias(Hoje, 9, 6), FontePrevisao.MetNorway);

        var c1 = (await repositorio.PrevisaoCombinadaAsync(fazenda, Hoje))!;
        Assert.Equal(FontePrevisao.MetNorway, c1.Perto.Fonte);
        Assert.Equal(FontePrevisao.OpenMeteoEcmwf, c1.Outra!.Fonte);
        Assert.Equal(16, c1.Previsao.Dias.Count);
        Assert.Equal([6.0, 1.0], new[] { c1.Previsao.Dias[0].Mm, c1.Previsao.Dias[^1].Mm });
        Assert.Equal(5.5, c1.Previsao.Dias[0].Et0Mm);
        Assert.False(c1.PeloAcerto);
        Assert.Equal(c1.Previsao.Dias, (await repositorio.PrevisaoAsync(fazenda, Hoje))!.Dias);
    }

    [FatoComBanco]
    public async Task AQueMaisAcertouAChuvaMedida_ValeNosPrimeirosDias()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var fazenda = await FazendaAsync(c);
        var repositorio = new RepositorioChuva(banco.Fabrica);

        // 25 dias de outubro e novembro: choveu forte nos dias pares; a Open-Meteo previu certo na véspera, o MET sempre seco
        var inicio = Hoje.AddDays(-30);
        var chuva = new List<ChuvaDia>();
        for (var i = 0; i < 25; i++)
        {
            var dia = inicio.AddDays(i);
            var choveu = i % 2 == 0 ? 20.0 : 0;
            chuva.Add(new ChuvaDia(dia, choveu));
            await repositorio.GravarPrevisaoAsync(fazenda, dia.AddDays(-1), [new PrevisaoDia(dia.AddDays(-1), 0, null), new PrevisaoDia(dia, choveu, null)]);
            await repositorio.GravarPrevisaoAsync(fazenda, dia.AddDays(-1), [new PrevisaoDia(dia.AddDays(-1), 0, null), new PrevisaoDia(dia, 0, null)],
                FontePrevisao.MetNorway);
        }
        await repositorio.GravarChuvaAsync(fazenda, "chirps_v3_sat", chuva);
        await repositorio.GravarPrevisaoAsync(fazenda, Hoje, Dias(Hoje, 16, 2));
        await repositorio.GravarPrevisaoAsync(fazenda, Hoje, Dias(Hoje, 9, 8), FontePrevisao.MetNorway);

        var combinada = (await repositorio.PrevisaoCombinadaAsync(fazenda, Hoje))!;

        Assert.True(combinada.PeloAcerto);
        Assert.Equal(FontePrevisao.OpenMeteoEcmwf, combinada.Perto.Fonte);
        var acertos = combinada.Acertos.ToDictionary(a => a.Fonte);
        Assert.Equal((25, 25), (acertos[FontePrevisao.OpenMeteoEcmwf].Dias, acertos[FontePrevisao.OpenMeteoEcmwf].Acertos));
        Assert.Equal((25, 12), (acertos[FontePrevisao.MetNorway].Dias, acertos[FontePrevisao.MetNorway].Acertos));
        Assert.All(combinada.Previsao.Dias, d => Assert.Equal(2, d.Mm));
    }

    [FatoComBanco]
    public async Task Met_PedidoDeNovoSoDepoisDe6Horas_EFonteInventadaRecusada()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var fazenda = await FazendaAsync(c);
        var repositorio = new RepositorioChuva(banco.Fabrica);

        Assert.Contains(await repositorio.SemPrevisaoDesdeAsync(FontePrevisao.MetNorway, DateTimeOffset.UtcNow.AddHours(-6)), p => p.Id == fazenda);
        await repositorio.GravarPrevisaoAsync(fazenda, Hoje, Dias(Hoje, 9, 0), FontePrevisao.MetNorway);
        Assert.DoesNotContain(await repositorio.SemPrevisaoDesdeAsync(FontePrevisao.MetNorway, DateTimeOffset.UtcNow.AddHours(-6)), p => p.Id == fazenda);
        // A do MET não conta como a da Open-Meteo de hoje
        Assert.Contains(await repositorio.SemPrevisaoDeHojeAsync(Hoje), p => p.Id == fazenda);

        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "INSERT INTO previsao_chuva (fazenda_id, emitida_em, data_prevista, mm, fonte) VALUES (@fazenda, @hoje, @hoje, 1, 'inventada')",
            new { fazenda, hoje = Hoje }));
    }
}
