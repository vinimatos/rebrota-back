using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O leite no banco: um lançamento por lote e por dia, o reenvio do celular que não duplica, a correção com rastro, a
/// exclusão lógica, a venda do leite, a finalidade do lote e o leite que sai junto quando o suporte apaga o lote.
/// </summary>
public sealed class LeiteNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 11, 30);

    private sealed record Cenario(Guid Usuario, Guid Fazenda, Guid Vacas);

    private async Task<Cenario> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        var vacas = await new RepositorioGado(banco.Fabrica).CriarAsync(fazenda, "Vacas", CategoriaLote.Vaca, 10, null, null, Hoje, FinalidadeLote.Leite);
        return new(usuario, fazenda, vacas);
    }

    [FatoComBanco]
    public async Task Producao_UmPorDia_SemDuplicar_CorrigeComRastroEExcluiSemApagar()
    {
        var (usuario, fazenda, vacas) = await CriarAsync();
        var leite = new RepositorioLeite(banco.Fabrica);
        var alteracoes = new RepositorioAlteracoes(banco.Fabrica);

        // O celular reenvia o mesmo formulário: grava uma vez
        var envio = Guid.NewGuid();
        Assert.Equal(ResultadoLeite.Gravado, await leite.LancarAsync(fazenda, vacas, Hoje, 120, 10, usuario, envio));
        Assert.Equal(ResultadoLeite.JaRegistrado, await leite.LancarAsync(fazenda, vacas, Hoje, 120, 10, usuario, envio));
        // Outro formulário no mesmo dia: o dia já tem leite
        Assert.Equal(ResultadoLeite.DiaOcupado, await leite.LancarAsync(fazenda, vacas, Hoje, 130, 10, usuario, Guid.NewGuid()));
        Assert.Equal(ResultadoLeite.Gravado, await leite.LancarAsync(fazenda, vacas, Hoje.AddDays(-1), 110, 10, usuario, Guid.NewGuid()));
        Assert.Equal(2, (await leite.DoLoteAsync(vacas)).Count);
        Assert.Equal(120m, (await leite.DoDiaAsync(vacas, Hoje))!.Litros);

        // Corrige no lugar: 120 → 125, com quem e o antes
        var deHoje = (await leite.DoLoteAsync(vacas))[0];
        Assert.Equal(ResultadoCorrecao.Corrigido,
            await leite.CorrigirAsync(fazenda, deHoje.Producao.Id, Hoje, 125, 9, usuario, deHoje.Rastro.Versao));
        var rastro = Assert.Single(await alteracoes.ListarAsync(fazenda, [RegistroAlterado.LeiteProducao], deHoje.Producao.Id));
        Assert.Equal((OperacaoAlteracao.Corrigiu, "Cássio"), (rastro.Operacao, rastro.Usuario));
        Assert.Contains(new MudancaDeCampo("Litros do dia", "120 litros", "125 litros"), ServicoAlteracoes.Mudancas(rastro, Hoje));
        // A versão velha (o formulário aberto antes da correção) é recusada
        Assert.Equal(ResultadoCorrecao.AlteradoPorOutro,
            await leite.CorrigirAsync(fazenda, deHoje.Producao.Id, Hoje, 130, 9, usuario, deHoje.Rastro.Versao));
        // Passar a correção para um dia que já tem leite também não grava
        var atual = (await leite.ObterAsync(fazenda, deHoje.Producao.Id))!;
        Assert.Equal(ResultadoCorrecao.AlteradoPorOutro,
            await leite.CorrigirAsync(fazenda, deHoje.Producao.Id, Hoje.AddDays(-1), 130, 9, usuario, atual.Rastro.Versao));
        Assert.Equal(125m, (await leite.DoDiaAsync(vacas, Hoje))!.Litros);

        // Excluir tira da média, guarda e libera o dia; DELETE direto é recusado
        Assert.True(await leite.ExcluirAsync(fazenda, deHoje.Producao.Id, usuario));
        Assert.False(await leite.ExcluirAsync(fazenda, deHoje.Producao.Id, usuario));
        Assert.Null(await leite.DoDiaAsync(vacas, Hoje));
        Assert.True((await leite.ObterAsync(fazenda, deHoje.Producao.Id))!.Rastro.Excluido);
        Assert.Single(await leite.DaFazendaAsync(fazenda, Hoje.AddDays(-7)));
        Assert.Equal(ResultadoLeite.Gravado, await leite.LancarAsync(fazenda, vacas, Hoje, 118, 10, usuario, Guid.NewGuid()));
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM leite_producao WHERE lote_id = @vacas", new { vacas }));
    }

    [FatoComBanco]
    public async Task Producao_DeOutraFazendaNaoSeMexe_ELoteDeOutraFazendaERecusado()
    {
        var (usuario, fazenda, vacas) = await CriarAsync();
        var outra = await CriarAsync();
        var leite = new RepositorioLeite(banco.Fabrica);
        Assert.Equal(ResultadoLeite.Gravado, await leite.LancarAsync(fazenda, vacas, Hoje, 120, 10, usuario));
        var id = Assert.Single(await leite.DoLoteAsync(vacas)).Producao.Id;

        Assert.Null(await leite.ObterAsync(outra.Fazenda, id));
        Assert.Equal(ResultadoCorrecao.NaoEncontrado, await leite.CorrigirAsync(outra.Fazenda, id, Hoje, 1, 1, outra.Usuario));
        Assert.False(await leite.ExcluirAsync(outra.Fazenda, id, outra.Usuario));
        // O lote de uma fazenda não recebe leite em nome da outra
        await Assert.ThrowsAsync<PostgresException>(() => leite.LancarAsync(outra.Fazenda, vacas, Hoje.AddDays(-1), 100, 10, outra.Usuario));
    }

    [FatoComBanco]
    public async Task Venda_LancaSemDuplicar_CorrigeEExclui()
    {
        var (usuario, fazenda, _) = await CriarAsync();
        var leite = new RepositorioLeite(banco.Fabrica);
        var alteracoes = new RepositorioAlteracoes(banco.Fabrica);

        var envio = Guid.NewGuid();
        Assert.True(await leite.LancarVendaAsync(fazenda, Hoje.AddDays(-15), 3600, 8640, " Laticínio Jacobina ", usuario, envio));
        Assert.False(await leite.LancarVendaAsync(fazenda, Hoje.AddDays(-15), 3600, 8640, "Laticínio Jacobina", usuario, envio));
        Assert.True(await leite.LancarVendaAsync(fazenda, Hoje, 1800, 4500, null, usuario, Guid.NewGuid()));

        var vendas = await leite.VendasAsync(fazenda);
        Assert.Equal(2, vendas.Count);
        Assert.Equal(Hoje, vendas[0].Venda.Data);
        var jacobina = vendas[1];
        Assert.Equal(("Laticínio Jacobina", 2.4m), (jacobina.Venda.Comprador, jacobina.Venda.PrecoLitro));

        Assert.Equal(ResultadoCorrecao.Corrigido,
            await leite.CorrigirVendaAsync(fazenda, jacobina.Venda.Id, jacobina.Venda.Data, 3600, 9000, "Laticínio Jacobina", usuario, jacobina.Rastro.Versao));
        Assert.Equal(ResultadoCorrecao.AlteradoPorOutro,
            await leite.CorrigirVendaAsync(fazenda, jacobina.Venda.Id, jacobina.Venda.Data, 3600, 1, null, usuario, jacobina.Rastro.Versao));
        var rastro = Assert.Single(await alteracoes.ListarAsync(fazenda, [RegistroAlterado.LeiteVenda], jacobina.Venda.Id));
        Assert.Equal([new MudancaDeCampo("Valor recebido", "R$ 8.640,00", "R$ 9.000,00")], ServicoAlteracoes.Mudancas(rastro, Hoje));

        Assert.True(await leite.ExcluirVendaAsync(fazenda, jacobina.Venda.Id, usuario));
        Assert.Single(await leite.VendasValendoAsync(fazenda));
        Assert.Equal(2, (await leite.VendasAsync(fazenda)).Count);
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM leite_venda WHERE fazenda_id = @fazenda", new { fazenda }));
    }

    [FatoComBanco]
    public async Task Finalidade_GarroteNuncaFicaDeLeite_ELotesDeLeiteSoOsMarcados()
    {
        var (usuario, fazenda, vacas) = await CriarAsync();
        var gado = new RepositorioGado(banco.Fabrica);
        var leite = new RepositorioLeite(banco.Fabrica);
        var garrotes = await gado.CriarAsync(fazenda, "Garrotes", CategoriaLote.Garrote, 20, null, null, Hoje, FinalidadeLote.Leite);

        Assert.Equal(FinalidadeLote.Corte, (await gado.ObterAsync(garrotes))!.Finalidade);
        Assert.Equal(["Vacas"], (await leite.LotesAsync(fazenda)).Select(l => l.Nome));

        // Editar sem dizer a finalidade mantém; mudar para garrote volta para corte; o banco recusa valor estranho
        await gado.EditarAsync(vacas, "Vacas paridas", CategoriaLote.Vaca, 10, [], Hoje, usuario);
        Assert.Equal(FinalidadeLote.Leite, (await gado.ObterAsync(vacas))!.Finalidade);
        await gado.EditarAsync(vacas, "Vacas paridas", CategoriaLote.Garrote, 10, [], Hoje, usuario, FinalidadeLote.Leite);
        Assert.Equal(FinalidadeLote.Corte, (await gado.ObterAsync(vacas))!.Finalidade);
        await gado.EditarAsync(vacas, "Vacas paridas", CategoriaLote.Vaca, 10, [("finalidade", "Carne ou cria", "Leite")], Hoje, usuario, FinalidadeLote.Leite);
        Assert.Equal(FinalidadeLote.Leite, (await gado.ObterAsync(vacas))!.Finalidade);
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE lote SET finalidade = 'queijo' WHERE id = @vacas", new { vacas }));
    }

    [FatoComBanco]
    public async Task PrimeirosPassos_LoteDeLeiteSemLeiteFicaPendente()
    {
        var (usuario, fazenda, vacas) = await CriarAsync();
        var passos = new RepositorioPrimeirosPassos(banco.Fabrica);

        var antes = await passos.RetratoAsync(fazenda);
        Assert.Equal(["Vacas"], antes.LotesDeLeite.Select(l => l.Nome));
        Assert.Equal(["Vacas"], antes.LotesDeLeiteSemLeite.Select(l => l.Nome));

        await new RepositorioLeite(banco.Fabrica).LancarAsync(fazenda, vacas, Hoje, 120, 10, usuario);
        Assert.Empty((await passos.RetratoAsync(fazenda)).LotesDeLeiteSemLeite);
    }

    [FatoComBanco]
    public async Task ApagarLoteDeVez_LevaOLeiteJunto()
    {
        var (usuario, fazenda, vacas) = await CriarAsync();
        var leite = new RepositorioLeite(banco.Fabrica);
        await leite.LancarAsync(fazenda, vacas, Hoje, 120, 10, usuario);
        var id = Assert.Single(await leite.DoLoteAsync(vacas)).Producao.Id;
        await leite.CorrigirAsync(fazenda, id, Hoje, 125, 10, usuario);

        await using var c = await banco.Fabrica.AbrirAsync();
        await c.ExecuteAsync("SELECT * FROM apagar_lote_de_vez(@vacas)", new { vacas });

        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM leite_producao WHERE lote_id = @vacas", new { vacas }));
    }
}
