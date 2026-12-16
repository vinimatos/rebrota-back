using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Os alimentos no banco: o catálogo igual ao da conta, a cópia para a fazenda (o envio repetido e o nome em uso), a
/// correção com o rastro e a versão, a exclusão lógica, o produto do estoque ligado a um alimento só e o preço em uso
/// (o mais recente entre o informado e a compra), que não se edita.
/// </summary>
public sealed class IngredientesNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioIngredientes Ingredientes => new(banco.Fabrica);
    private RepositorioEstoque Estoque => new(banco.Fabrica);
    private RepositorioAlteracoes Alteracoes => new(banco.Fabrica);

    private async Task<(Guid Usuario, Guid Fazenda)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        return (usuario, fazenda);
    }

    private static DadosIngrediente Dados(string nome = "Raspa de mandioca", ProdutoRacao? produto = null) =>
        new(nome, ClasseIngrediente.Concentrado, true, new ComposicaoIngrediente(88m, 3m, 75m, 10m, 0.8m), "Tabela do fornecedor", produto);

    [FatoComBanco]
    public async Task Catalogo_EhOMesmoDaConta()
    {
        var catalogo = await Ingredientes.CatalogoAsync();

        Assert.Equal(DietaTestes.Catalogo.Keys.Order(), catalogo.Select(c => c.Codigo).Order());
        foreach (var item in catalogo)
        {
            var (nome, classe, _) = DietaTestes.Catalogo[item.Codigo];
            Assert.Equal((nome, classe, Publicado[item.Codigo]), (item.Nome, item.Classe, item.Composicao));
            // Só o feno de buffel: nenhuma tabela publicada traz o NDT do feno
            Assert.Equal(item.Codigo == "feno_buffel", item.AValidar);
        }
    }

    /// <summary>A composição das tabelas publicadas (migration 0108: Valadares Filho et al., 2006, pela Embrapa).</summary>
    private static readonly Dictionary<string, ComposicaoIngrediente> Publicado = new()
    {
        ["palma"] = new(10.2m, 4.95m, 65.04m, 32.06m, 0.98m),
        ["silagem_sorgo"] = new(30.82m, 6.69m, 57.23m, 61.41m, 1.1m),
        ["feno_buffel"] = new(93.28m, 4.92m, 51.5m, 77.3m, 1.4m),
        ["milho_moido"] = new(87.64m, 9.11m, 87.24m, 13.98m, 4.07m),
        ["sorgo_grao"] = new(87.9m, 9.54m, 80.35m, 14.21m, 3.03m),
        ["farelo_soja"] = new(88.61m, 48.78m, 81.54m, 14.62m, 1.71m),
        ["caroco_algodao"] = new(90.64m, 22.62m, 81.92m, 46.04m, 18.9m),
        ["ureia"] = new(99m, 281m, 0m, 0m, 0m),
        ["mineral"] = new(98m, 0m, 0m, 0m, 0m),
    };

    [FatoComBanco]
    public async Task AdicionarDoCatalogo_CopiaAComposicao_MesmoEnvioNaoRepete_NomeNaoRepete()
    {
        var (usuario, fazenda) = await CriarAsync();
        var envio = Guid.NewGuid();

        var (resultado, id) = await Ingredientes.AdicionarDoCatalogoAsync(fazenda, "palma", usuario, envio);
        Assert.Equal(ResultadoIngrediente.Gravado, resultado);
        Assert.Equal((ResultadoIngrediente.Repetido, id), await Ingredientes.AdicionarDoCatalogoAsync(fazenda, "palma", usuario, envio));
        Assert.Equal(ResultadoIngrediente.NomeEmUso, (await Ingredientes.AdicionarDoCatalogoAsync(fazenda, "palma", usuario, Guid.NewGuid())).Resultado);
        Assert.Equal(ResultadoIngrediente.NaoEncontrado, (await Ingredientes.AdicionarDoCatalogoAsync(fazenda, "nao_existe", usuario, Guid.NewGuid())).Resultado);

        var palma = Assert.Single(await Ingredientes.ListarAsync(fazenda));
        Assert.Equal(("palma", "Palma forrageira", ClasseIngrediente.Palma, new ComposicaoIngrediente(10.2m, 4.95m, 65.04m, 32.06m, 0.98m), (string?)null),
            (palma.Codigo, palma.Nome, palma.Classe, palma.Composicao, palma.Laudo));
        Assert.Equal("Cássio", palma.Rastro.CriadoPor);
    }

    [FatoComBanco]
    public async Task Corrigir_GravaORastro_RecusaVersaoVelha_EOCatalogoNaoMuda()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (_, id) = await Ingredientes.AdicionarDoCatalogoAsync(fazenda, "silagem_sorgo", usuario, Guid.NewGuid());
        var antes = (await Ingredientes.ObterAsync(fazenda, id!.Value))!;
        var laudo = new DadosIngrediente("Silagem de sorgo da roça", ClasseIngrediente.Volumoso, false,
            new ComposicaoIngrediente(29m, 6.2m, 57m, 58m, 2.5m), "Laudo do laboratório, safra 2026", null);

        Assert.Equal(ResultadoIngrediente.Gravado, await Ingredientes.CorrigirAsync(fazenda, id.Value, laudo, usuario, antes.Rastro.Versao));
        Assert.Equal(ResultadoIngrediente.AlteradoPorOutro, await Ingredientes.CorrigirAsync(fazenda, id.Value, laudo, usuario, antes.Rastro.Versao));

        var depois = (await Ingredientes.ObterAsync(fazenda, id.Value))!;
        Assert.Equal(("silagem_sorgo", 29m, "Laudo do laboratório, safra 2026"), (depois.Codigo, depois.Composicao.MsPct, depois.Laudo));
        var alteracao = Assert.Single(await Alteracoes.ListarAsync(fazenda, [RegistroAlterado.Ingrediente], id.Value));
        Assert.Equal(OperacaoAlteracao.Corrigiu, alteracao.Operacao);
        var mudancas = ServicoAlteracoes.Mudancas(alteracao, new DateOnly(2026, 12, 3)).Select(m => $"{m.Campo}: {m.Antes} → {m.Depois}");
        Assert.Equal(["Nome: Silagem de sorgo → Silagem de sorgo da roça", "Matéria seca: 30,8% → 29%", "Proteína bruta: 6,7% → 6,2%",
            "Energia (NDT): 57,2% → 57%", "Fibra (FDN): 61,4% → 58%", "Gordura (EE): 1,1% → 2,5%",
            "De onde vêm os números: a tabela → Laudo do laboratório, safra 2026"], mudancas);

        Assert.Equal(30.82m, (await Ingredientes.CatalogoAsync()).Single(c => c.Codigo == "silagem_sorgo").Composicao.MsPct);
        await using var c = await banco.Fabrica.AbrirAsync();
        var erro = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "SELECT set_config('rebrota.usuario', @usuario::text, false); UPDATE ingrediente SET codigo = 'palma' WHERE id = @id",
            new { usuario, id }));
        Assert.Contains("não muda de origem", erro.MessageText);
    }

    [FatoComBanco]
    public async Task Excluir_SaiDaLista_NaoSeCorrigeMais_ENaoSeApaga()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (_, id) = await Ingredientes.CadastrarAsync(fazenda, Dados(), usuario, Guid.NewGuid());

        Assert.Equal(ResultadoIngrediente.Gravado, await Ingredientes.ExcluirAsync(fazenda, id!.Value, usuario));
        Assert.Equal(ResultadoIngrediente.NaoEncontrado, await Ingredientes.ExcluirAsync(fazenda, id.Value, usuario));

        Assert.Empty(await Ingredientes.ListarAsync(fazenda));
        Assert.True((await Ingredientes.ObterAsync(fazenda, id.Value))!.Rastro.Excluido);
        Assert.Equal(ResultadoIngrediente.NaoEncontrado, await Ingredientes.CorrigirAsync(fazenda, id.Value, Dados(), usuario));
        Assert.Equal(OperacaoAlteracao.Excluiu, (await Alteracoes.UltimaAsync(fazenda, RegistroAlterado.Ingrediente, id.Value))!.Operacao);
        // O nome fica livre para outro alimento
        Assert.Equal(ResultadoIngrediente.Gravado, (await Ingredientes.CadastrarAsync(fazenda, Dados(), usuario, Guid.NewGuid())).Resultado);

        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM ingrediente WHERE id = @id", new { id }));
    }

    [FatoComBanco]
    public async Task ProdutoDoEstoque_LigaAUmAlimentoSo()
    {
        var (usuario, fazenda) = await CriarAsync();
        var milho = new ProdutoRacao(TipoSuplemento.Racao, "Milho");

        Assert.Equal(ResultadoIngrediente.Gravado, (await Ingredientes.CadastrarAsync(fazenda, Dados("Milho de casa", milho), usuario, Guid.NewGuid())).Resultado);
        Assert.Equal(ResultadoIngrediente.ProdutoEmUso,
            (await Ingredientes.CadastrarAsync(fazenda, Dados("Outro milho", new ProdutoRacao(TipoSuplemento.Racao, " MILHO ")), usuario, Guid.NewGuid())).Resultado);
    }

    [FatoComBanco]
    public async Task Preco_OMaisRecenteEntreOInformadoEACompraDoProduto_ENaoSeEdita()
    {
        var (usuario, fazenda) = await CriarAsync();
        var palma = new ProdutoRacao(TipoSuplemento.Palma, null);
        var (_, id) = await Ingredientes.CadastrarAsync(fazenda, Dados("Palma da roça", palma) with { Classe = ClasseIngrediente.Palma }, usuario, Guid.NewGuid());
        var (_, semPreco) = await Ingredientes.AdicionarDoCatalogoAsync(fazenda, "ureia", usuario, Guid.NewGuid());
        var envio = Guid.NewGuid();

        Assert.True(await Ingredientes.GravarPrecoAsync(fazenda, id!.Value, 0.12m, new DateOnly(2026, 11, 10), usuario, envio));
        Assert.False(await Ingredientes.GravarPrecoAsync(fazenda, id.Value, 0.12m, new DateOnly(2026, 11, 10), usuario, envio));
        await Estoque.RegistrarCompraAsync(fazenda, palma, 2000m, 300m, new DateOnly(2026, 11, 20), usuario);

        var lista = await Ingredientes.ComPrecoAsync(fazenda);
        Assert.Equal(new PrecoEmUso(0.15m, new DateOnly(2026, 11, 20), OrigemPreco.Compra), lista.Single(a => a.Ingrediente.Id == id).Preco);
        Assert.Null(lista.Single(a => a.Ingrediente.Id == semPreco).Preco);

        Assert.True(await Ingredientes.GravarPrecoAsync(fazenda, id.Value, 0.10m, new DateOnly(2026, 11, 25), usuario, Guid.NewGuid()));
        Assert.Equal(new PrecoEmUso(0.10m, new DateOnly(2026, 11, 25), OrigemPreco.Informado),
            (await Ingredientes.ComPrecoAsync(fazenda)).Single(a => a.Ingrediente.Id == id).Preco);

        var precos = await Ingredientes.PrecosAsync(fazenda, id.Value);
        Assert.Equal([0.10m, 0.12m], precos.Select(p => p.PrecoKg));
        Assert.False(await Ingredientes.ExcluirPrecoAsync(fazenda, semPreco!.Value, precos[0].Id, usuario));
        Assert.True(await Ingredientes.ExcluirPrecoAsync(fazenda, id.Value, precos[0].Id, usuario));
        Assert.Equal(OrigemPreco.Compra, (await Ingredientes.ComPrecoAsync(fazenda)).Single(a => a.Ingrediente.Id == id).Preco!.Origem);

        await using var c = await banco.Fabrica.AbrirAsync();
        var erro = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE ingrediente_preco SET preco_kg = 1 WHERE id = @id",
            new { id = precos[1].Id }));
        Assert.Contains("nunca editado", erro.MessageText);
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM ingrediente_preco WHERE id = @id", new { id = precos[1].Id }));

        // Alimento excluído não recebe preço; a fazenda apagada leva tudo junto
        await Ingredientes.ExcluirAsync(fazenda, id.Value, usuario);
        Assert.False(await Ingredientes.GravarPrecoAsync(fazenda, id.Value, 0.2m, new DateOnly(2026, 12, 1), usuario, Guid.NewGuid()));
        await c.ExecuteAsync("DELETE FROM fazenda WHERE id = @fazenda", new { fazenda });
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM ingrediente WHERE fazenda_id = @fazenda", new { fazenda }));
    }
}
