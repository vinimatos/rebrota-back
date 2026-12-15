using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>A conta do lote no banco: uma por lote, corrige-se com rastro, não grava duas vezes e não se apaga.</summary>
public sealed class ContaDoLoteNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly DadosDaConta Bezerros = new(100_000m, 30, 210m, Hoje, 15m, 18m, 0.8m, 1m, 30_000m, null);

    private async Task<(Guid Usuario, Guid Fazenda, Guid Lote)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        var lote = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Bezerros', 'bezerro', 30) RETURNING id", new { fazenda });
        return (usuario, fazenda, lote);
    }

    [FatoComBanco]
    public async Task Salvar_CriaDepoisCorrigeComRastro()
    {
        var (usuario, fazenda, lote) = await CriarAsync();
        var repositorio = new RepositorioContaDoLote(banco.Fabrica);

        Assert.Null(await repositorio.DoLoteAsync(fazenda, lote));
        Assert.Equal(ResultadoConta.Gravada, await repositorio.SalvarAsync(fazenda, lote, Bezerros, usuario, Guid.NewGuid(), null));
        var gravada = (await repositorio.DoLoteAsync(fazenda, lote))!;
        Assert.Equal(100_000m, gravada.Conta.ValorCompra);
        Assert.Equal(3333.33m, gravada.Conta.PorCabeca);

        var corrigida = Bezerros with { ValorCompra = 105_000m, MetaRecriaArrobas = null };
        Assert.Equal(ResultadoConta.Corrigida, await repositorio.SalvarAsync(fazenda, lote, corrigida, usuario, Guid.NewGuid(), gravada.Rastro.Versao));
        var depois = (await repositorio.DoLoteAsync(fazenda, lote))!.Conta;
        Assert.Equal((105_000m, (decimal?)null), (depois.ValorCompra, depois.MetaRecriaArrobas));
        Assert.Single(await repositorio.DaFazendaAsync(fazenda));

        var rastro = await new RepositorioAlteracoes(banco.Fabrica).ListarAsync(fazenda, [RegistroAlterado.LoteConta]);
        var alteracao = Assert.Single(rastro);
        Assert.Contains(Core.Servicos.ServicoAlteracoes.Mudancas(alteracao, Hoje), m => m.Campo == "Valor pago pelo lote" && m.Depois == "R$ 105.000,00");
        Assert.Contains(Core.Servicos.ServicoAlteracoes.Mudancas(alteracao, Hoje), m => m.Campo == "Recria até" && m.Depois == "sem recria");
    }

    [FatoComBanco]
    public async Task Salvar_MesmoEnvioNaoGravaDuasVezes_VersaoVelhaERecusada()
    {
        var (usuario, fazenda, lote) = await CriarAsync();
        var repositorio = new RepositorioContaDoLote(banco.Fabrica);
        var envio = Guid.NewGuid();

        Assert.Equal(ResultadoConta.Gravada, await repositorio.SalvarAsync(fazenda, lote, Bezerros, usuario, envio, null));
        Assert.Equal(ResultadoConta.JaRegistrada, await repositorio.SalvarAsync(fazenda, lote, Bezerros, usuario, envio, null));

        var versaoVelha = (await repositorio.DoLoteAsync(fazenda, lote))!.Rastro.Versao;
        await repositorio.SalvarAsync(fazenda, lote, Bezerros with { Suplemento = 20_000m }, usuario, Guid.NewGuid(), versaoVelha);
        Assert.Equal(ResultadoConta.AlteradaPorOutro,
            await repositorio.SalvarAsync(fazenda, lote, Bezerros with { Suplemento = 10_000m }, usuario, Guid.NewGuid(), versaoVelha));
        Assert.Equal(20_000m, (await repositorio.DoLoteAsync(fazenda, lote))!.Conta.Suplemento);
    }

    [FatoComBanco]
    public async Task Conta_NaoSeApaga_SoComOLoteApagadoDeVez()
    {
        var (usuario, fazenda, lote) = await CriarAsync();
        var repositorio = new RepositorioContaDoLote(banco.Fabrica);
        await repositorio.SalvarAsync(fazenda, lote, Bezerros, usuario, null, null);

        await using (var c = await banco.Fabrica.AbrirAsync())
            await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM lote_conta WHERE lote_id = @lote", new { lote }));

        await using var conexao = await banco.Fabrica.AbrirAsync();
        await conexao.ExecuteAsync("SELECT * FROM apagar_lote_de_vez(@lote)", new { lote });
        Assert.Equal(0, await conexao.ExecuteScalarAsync<int>("SELECT count(*)::int FROM lote_conta WHERE lote_id = @lote", new { lote }));
    }

    [FatoComBanco]
    public async Task Conta_LoteDeOutraFazendaERecusado()
    {
        var (usuario, fazenda, _) = await CriarAsync();
        var (_, _, loteDeOutro) = await CriarAsync();
        var repositorio = new RepositorioContaDoLote(banco.Fabrica);

        Assert.Equal(ResultadoConta.NaoEncontrado, await repositorio.SalvarAsync(fazenda, loteDeOutro, Bezerros, usuario, null, null));
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO lote_conta (fazenda_id, lote_id, valor_compra, animais_compra, peso_entrada_kg, data_entrada, meta_venda_arrobas, usuario_id)
            VALUES (@fazenda, @loteDeOutro, 1000, 1, 200, '2026-12-01', 18, @usuario)
            """, new { fazenda, loteDeOutro, usuario }));
    }
}
