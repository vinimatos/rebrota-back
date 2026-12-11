using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Lançamento feito sem sinal e enviado de novo pelo celular (resposta perdida no caminho, toque duplo): o mesmo
/// código de envio grava uma vez só na pesagem, na mudança de lugar e no "O que ele come".
/// </summary>
public sealed class LancamentoSemSinalNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioGado Repositorio => new(banco.Fabrica);

    private async Task<(Guid Usuario, Guid Lote, long LugarAberto)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        var lote = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', 40) RETURNING id", new { fazenda });
        var lugar = await c.ExecuteScalarAsync<long>(
            "INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, NULL, '2026-10-01') RETURNING id", new { lote });
        return (usuario, lote, lugar);
    }

    private async Task<int> ContarAsync(string tabela, Guid lote)
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        return await c.ExecuteScalarAsync<int>($"SELECT count(*)::int FROM {tabela} WHERE lote_id = @lote", new { lote });
    }

    [FatoComBanco]
    public async Task Pesagem_MesmoEnvioGravaUmaVez()
    {
        var (usuario, lote, _) = await CriarAsync();
        var envio = Guid.NewGuid();
        Assert.True(await Repositorio.RegistrarPesagemAsync(lote, new DateOnly(2026, 11, 17), 312.5m, 40, usuario, envio: envio));
        Assert.False(await Repositorio.RegistrarPesagemAsync(lote, new DateOnly(2026, 11, 17), 312.5m, 40, usuario, envio: envio));
        Assert.True(await Repositorio.RegistrarPesagemAsync(lote, new DateOnly(2026, 11, 17), 312.5m, 40, usuario, envio: Guid.NewGuid()));
        Assert.Equal(2, await ContarAsync("pesagem", lote));
    }

    [FatoComBanco]
    public async Task Mudanca_EnvioGravadoFicaMarcado()
    {
        var (_, lote, lugar) = await CriarAsync();
        var envio = Guid.NewGuid();
        Assert.False(await Repositorio.MudancaJaGravadaAsync(lote, envio));
        await Repositorio.MudarDeAreaAsync(lote, new MudancaDeArea(lugar, null, new DateOnly(2026, 11, 17)), envio);
        Assert.True(await Repositorio.MudancaJaGravadaAsync(lote, envio));
        Assert.Equal(2, await ContarAsync("lote_local", lote));
    }

    [FatoComBanco]
    public async Task OQueEleCome_MesmoEnvioComVariosItensGravaUmaVez()
    {
        var (_, lote, _) = await CriarAsync();
        var envio = Guid.NewGuid();
        NovoSuplemento[] itens = [new(TipoSuplemento.SalMineral, null, 0.1m, null), new(TipoSuplemento.Silagem, null, 15m, 0.4m)];
        Assert.True(await Repositorio.ComecarSuplementosAsync(lote, itens, new DateOnly(2026, 11, 17), null, envio));
        Assert.True(await Repositorio.SuplementoJaGravadoAsync(lote, envio));
        Assert.True(await Repositorio.ComecarSuplementosAsync(lote, itens, new DateOnly(2026, 11, 17), null, envio));
        Assert.Equal(2, await ContarAsync("suplemento", lote));
    }
}
