using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>Venda (parte e todos), reserva no campo com corte e análise da água no banco.</summary>
public sealed class VendaEComidaNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioVendaEComida Repositorio => new(banco.Fabrica);
    private static readonly DateOnly Dia = new(2026, 11, 18);

    private async Task<(Guid Usuario, Guid Fazenda, Guid Lote)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        var lote = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', 40) RETURNING id", new { fazenda });
        await c.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, NULL, '2026-10-01')", new { lote });
        return (usuario, fazenda, lote);
    }

    [FatoComBanco]
    public async Task Venda_ParteBaixaAQuantidade_TodosEncerram_EEnvioRepetidoNaoDuplica()
    {
        var (usuario, fazenda, lote) = await CriarAsync();
        var envio = Guid.NewGuid();
        Assert.Equal(ResultadoSaude.Gravado, await Repositorio.RegistrarVendaAsync(fazenda, lote, Dia, 10, 480, 300, 48000, "Frigorífico", usuario, envio));
        Assert.Equal(ResultadoSaude.JaRegistrado, await Repositorio.RegistrarVendaAsync(fazenda, lote, Dia, 10, 480, 300, 48000, "Frigorífico", usuario, envio));
        await using var c = await banco.Fabrica.AbrirAsync();
        Assert.Equal(30, await c.ExecuteScalarAsync<int>("SELECT quantidade FROM lote WHERE id = @lote", new { lote }));
        Assert.Equal(ResultadoSaude.LoteMudou, await Repositorio.RegistrarVendaAsync(fazenda, lote, Dia, 31, null, null, 1000, null, usuario));
        Assert.Equal(ResultadoSaude.LoteEncerrado, await Repositorio.RegistrarVendaAsync(fazenda, lote, Dia, 30, null, null, 150000, null, usuario));
        Assert.Equal("vendido", await c.ExecuteScalarAsync<string>("SELECT motivo_encerramento FROM lote WHERE id = @lote", new { lote }));
        var vendas = await Repositorio.VendasAsync(fazenda);
        Assert.Equal([30, 10], vendas.Select(v => v.Animais));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM venda WHERE lote_id = @lote", new { lote }));
    }

    [FatoComBanco]
    public async Task Reserva_CorteBaixaAReserva_NovaEstimativaRecomeca()
    {
        var (usuario, fazenda, _) = await CriarAsync();
        Assert.True(await Repositorio.CriarReservaAsync(fazenda, TipoReserva.Palma, "Palmal", null, 40, Dia.AddDays(-30), usuario));
        var reserva = Assert.Single(await Repositorio.ReservasAsync(fazenda));
        var envio = Guid.NewGuid();
        Assert.True(await Repositorio.CortarAsync(fazenda, reserva.Id, Dia, 800, usuario, envio));
        Assert.False(await Repositorio.CortarAsync(fazenda, reserva.Id, Dia, 800, usuario, envio));
        Assert.Equal(39200, (await Repositorio.ReservasAsync(fazenda))[0].RestaKg);
        Assert.Equal(800, Assert.Single(await Repositorio.CortesAsync(fazenda)).Kg);
        Assert.True(await Repositorio.EstimarAsync(fazenda, reserva.Id, 30, Dia.AddDays(1)));
        Assert.Equal(30000, (await Repositorio.ReservasAsync(fazenda))[0].RestaKg);
    }

    [FatoComBanco]
    public async Task Analise_DeUmaFonteSo()
    {
        var (usuario, fazenda, _) = await CriarAsync();
        await using var c = await banco.Fabrica.AbrirAsync();
        var estrutura = await c.ExecuteScalarAsync<long>(
            "INSERT INTO estrutura (fazenda_id, tipo, nome, usuario_id) VALUES (@fazenda, 'poco', 'Poço', @usuario) RETURNING id", new { fazenda, usuario });
        Assert.True(await Repositorio.RegistrarAnaliseAsync(fazenda, null, estrutura, Dia, "Lab", "alta", 7.8m, 2400, ConclusaoAgua.ComRestricao, null, usuario));
        var a = Assert.Single(await Repositorio.AnalisesAsync(fazenda));
        Assert.Equal(("Poço", ConclusaoAgua.ComRestricao, 7.8m), (a.Fonte, a.Conclusao, a.Ph!.Value));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.RegistrarAnaliseAsync(fazenda, null, null, Dia, null, null, null, null, ConclusaoAgua.Propria, null, usuario));
    }
}
