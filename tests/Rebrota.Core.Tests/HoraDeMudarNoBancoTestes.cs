using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>
/// Hora de mudar o lote no banco de verdade: as saídas contadas (troca, travas), o registro da estimativa (uma por
/// dia) e a data real gravada pelo gatilho quando o lote sai do pasto.
/// </summary>
public sealed class HoraDeMudarNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioHoraDeMudar Repositorio => new(banco.Fabrica);

    private sealed record Cenario(Guid UsuarioId, Guid AreaId, Guid OutraAreaId, Guid LoteId);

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
        async Task<Guid> Area(string nome, string wkt) => await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, 'pasto', ST_GeomFromText(@wkt, 4674)) RETURNING id
            """, new { fazenda, nome, wkt });
        var area = await Area("Pasto de Cima", "MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.49,-41.71 -12.49,-41.71 -12.51)))");
        var outra = await Area("Pasto de Baixo", "MULTIPOLYGON(((-41.70 -12.51,-41.69 -12.51,-41.69 -12.49,-41.70 -12.49,-41.70 -12.51)))");
        var lote = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade, peso_medio_kg, data_peso) VALUES (@fazenda, 'Garrotes', 'garrote', 40, 312, '2026-11-02') RETURNING id",
            new { fazenda });
        await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, @area, '2026-10-20')", new { lote, area });
        return new(usuario, area, outra, lote);
    }

    [FatoComBanco]
    public async Task Informadas_TrocaAsRespostasEOBancoRecusaParteInvalida()
    {
        var c = await CriarAsync();

        await Repositorio.SalvarInformadasAsync(c.AreaId, c.UsuarioId,
            [new(new DateOnly(2025, 8, 1), ParteDoMes.Meio), new(new DateOnly(2025, 10, 1), ParteDoMes.Fim)]);
        await Repositorio.SalvarInformadasAsync(c.AreaId, c.UsuarioId, [new(new DateOnly(2024, 9, 1), ParteDoMes.Comeco)]);

        var contadas = await Repositorio.InformadasAsync(c.AreaId);
        Assert.Equal([new SaidaInformada(new DateOnly(2024, 9, 1), ParteDoMes.Comeco)], contadas);
        var saidas = await Repositorio.SaidasAsync(c.AreaId);
        Assert.Equal([new SaidaDoPasto(new DateOnly(2024, 9, 5), true)], saidas);

        await using var conexao = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO saida_informada (area_id, mes, parte, usuario_id) VALUES (@AreaId, '2025-08-03', 'meio', @UsuarioId)", c));
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO saida_informada (area_id, mes, parte, usuario_id) VALUES (@AreaId, '2025-08-01', 'quase', @UsuarioId)", c));
    }

    [FatoComBanco]
    public async Task Estimativa_UmaPorDiaEOLoteSaindoGravaADataReal()
    {
        var c = await CriarAsync();
        var lotes = await Repositorio.LotesNoPastoAsync(c.AreaId);
        Assert.Equal(new LoteNoPasto(c.LoteId, "Garrotes", 40, new DateOnly(2026, 10, 20), 312m, null), Assert.Single(lotes));

        await Repositorio.RegistrarEstimativaAsync(c.AreaId, [c.LoteId], new DateOnly(2026, 11, 17), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 30), 2, true);
        // No mesmo dia, a conta nova substitui a anterior
        await Repositorio.RegistrarEstimativaAsync(c.AreaId, [c.LoteId], new DateOnly(2026, 11, 17), new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 28), 3, true);

        await using var conexao = await banco.Fabrica.AbrirAsync();
        // O lote muda de pasto: fecha o lugar aberto (é o que a tela "Mudar de área" faz) e abre outro
        await conexao.ExecuteAsync("UPDATE lote_local SET ate = '2026-12-22' WHERE lote_id = @LoteId AND ate IS NULL", c);
        await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@LoteId, @OutraAreaId, '2026-12-22')", c);

        var gravada = await conexao.QuerySingleAsync<(DateOnly De, DateOnly Ate, int Saidas, DateOnly? Real)>(
            "SELECT de, ate, saidas_usadas, saida_real FROM estimativa_mudanca WHERE lote_id = @LoteId", c);
        Assert.Equal((new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 28), 3, (DateOnly?)new DateOnly(2026, 12, 22)), gravada);
        // A saída do lote vira uma saída exata do pasto
        Assert.Contains(new SaidaDoPasto(new DateOnly(2026, 12, 22), false), await Repositorio.SaidasAsync(c.AreaId));
        Assert.Empty(await Repositorio.LotesNoPastoAsync(c.AreaId));
        // Faixa ao contrário o banco recusa
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.RegistrarEstimativaAsync(
            c.OutraAreaId, [c.LoteId], new DateOnly(2026, 12, 23), new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 1), 2, false));
    }
}
