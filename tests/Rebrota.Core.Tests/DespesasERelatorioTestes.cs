using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>O relatório financeiro e as atividades de gestão, sem banco.</summary>
public class RelatorioFinanceiroTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 18);
    private static readonly Guid Garrotes = Guid.NewGuid();

    [Fact]
    public void Montar_SomaFixosDespesasERacaoSoAteHoje()
    {
        CustoFixo[] custos = [new(1, CategoriaCusto.MaoDeObra, "Vaqueiro", 1800, new DateOnly(2026, 1, 1), true, null),
            new(2, CategoriaCusto.Diesel, null, 600, new DateOnly(2026, 11, 1), false, null),
            new(3, CategoriaCusto.Energia, null, 100, new DateOnly(2025, 6, 1), true, new DateOnly(2026, 2, 1))];
        Despesa[] despesas = [new(1, CategoriaDespesa.Medicamentos, "Vacina", 350, new DateOnly(2026, 11, 5), Garrotes, "Garrotes"),
            new(2, CategoriaDespesa.Manutencao, null, 200, new DateOnly(2026, 3, 10), null, null),
            new(3, CategoriaDespesa.Outros, null, 999, new DateOnly(2025, 12, 1), null, null)];
        CompraRacao[] compras = [new(1, new ProdutoRacao(TipoSuplemento.Racao, "Engorda"), 1000, 2000, new DateOnly(2026, 11, 1))];

        var r = RelatorioFinanceiro.Montar(2026, custos, despesas, compras, Hoje);

        // Até novembro: 11 meses de vaqueiro, energia em janeiro e fevereiro, diesel em novembro
        Assert.Equal(11, r.Meses.Count);
        Assert.Equal(1800m * 11 + 200 + 600, r.Fixos);
        Assert.Equal(550m, r.Despesas);
        Assert.Equal(2000m, r.Racao);
        var novembro = r.Meses[^1];
        Assert.Equal((2400m, 350m, 2000m, 4750m), (novembro.Fixos, novembro.Despesas, novembro.Racao, novembro.Total));
        Assert.Equal(RelatorioFinanceiro.GrupoFixos, r.PorTipo[0].Grupo);
        Assert.Contains(new GastoPorTipo(RelatorioFinanceiro.GrupoAlimentacao, "Engorda", 2000), r.PorTipo);
        Assert.Equal([new GastoDoLote(Garrotes, "Garrotes", 350), new GastoDoLote(null, "Da fazenda (sem lote)", 200)], r.PorLote);

        Assert.Equal(12, RelatorioFinanceiro.Montar(2025, custos, despesas, compras, Hoje).Meses.Count);
        Assert.Empty(RelatorioFinanceiro.Montar(2027, custos, despesas, compras, Hoje).Meses);
        Assert.Equal([2026, 2025], RelatorioFinanceiro.Anos(custos, despesas, compras, Hoje));
    }

    [Fact]
    public void Parecida_MesmoValorAteDezDias_ODiaMaisPerto()
    {
        Despesa[] lancadas = [new(1, CategoriaDespesa.Manutencao, "Bomba", 120, Hoje.AddDays(-9), null, null),
            new(2, CategoriaDespesa.Compras, "Arame", 120, Hoje.AddDays(-2), null, null),
            new(3, CategoriaDespesa.Manutencao, "Cerca", 121, Hoje, null, null),
            new(4, CategoriaDespesa.Outros, null, 500, Hoje.AddDays(-11), null, null)];
        Assert.Equal(2, RelatorioFinanceiro.Parecida(120, Hoje, lancadas)?.Id);
        Assert.Equal(1, RelatorioFinanceiro.Parecida(120, Hoje.AddDays(-15), lancadas)?.Id);
        // Valor diferente ou mais de 10 dias: não parece o mesmo gasto
        Assert.Null(RelatorioFinanceiro.Parecida(122, Hoje, lancadas));
        Assert.Null(RelatorioFinanceiro.Parecida(500, Hoje, lancadas));
        var daManutencao = new GastoDeOutraTela(lancadas[0], OrigemDoGasto.Manutencao, "/x");
        Assert.Same(daManutencao, RelatorioFinanceiro.Parecido(120, Hoje.AddDays(-5), [daManutencao], g => g.Gasto));
    }

    [Fact]
    public void ValidarDespesa_PedeValorEDia()
    {
        Assert.Equal(["Data", "Descricao", "Valor"], RelatorioFinanceiro.ValidarDespesa(new string('x', 61), 0, Hoje.AddDays(1), Hoje).Keys.Order());
        Assert.Empty(RelatorioFinanceiro.ValidarDespesa("vacina", 350, Hoje, Hoje));
    }

    [Fact]
    public void Diarias_DiasVezesODaDiaria_ComOResumoNaDescricao()
    {
        var t = Frases.Padrao.Custos;
        // Sem dias nem valor: não é por diária
        var (nenhum, semErro) = RelatorioFinanceiro.Diarias(null, " ", "Zé", t);
        Assert.Null(nenhum);
        Assert.Empty(semErro);

        var (tres, _) = RelatorioFinanceiro.Diarias("3", "80", null, t);
        Assert.Equal(new PagamentoPorDiaria(240m, "3 diárias de R$ 80,00"), tres);
        // Meia diária, com quem trabalhou escrito antes
        var (meia, _) = RelatorioFinanceiro.Diarias("2,5", "85,50", "João, roçagem", t);
        Assert.Equal(new PagamentoPorDiaria(213.75m, "João, roçagem · 2,5 diárias de R$ 85,50"), meia);
        Assert.Equal("1 diária de R$ 1.200,00", RelatorioFinanceiro.Diarias("1", "1.200", "", t).Pagamento!.Descricao);
    }

    [Fact]
    public void Diarias_PedeOQueFalta_ENaoAceitaFracaoQueNaoEMeia()
    {
        var t = Frases.Padrao.Custos;
        Assert.Equal(["ValorDiaria"], RelatorioFinanceiro.Diarias("3", null, null, t).Erros.Keys);
        Assert.Equal(["Dias"], RelatorioFinanceiro.Diarias(null, "80", null, t).Erros.Keys);
        Assert.Equal(["Dias"], RelatorioFinanceiro.Diarias("1,3", "80", null, t).Erros.Keys);
        Assert.Equal(["Dias"], RelatorioFinanceiro.Diarias("0", "80", null, t).Erros.Keys);
        Assert.Equal(["Dias"], RelatorioFinanceiro.Diarias("400", "80", null, t).Erros.Keys);
        Assert.Equal(["Dias", "ValorDiaria"], RelatorioFinanceiro.Diarias("abc", "-5", null, t).Erros.Keys.Order());
        // A descrição escrita mais o resumo não cabem: diz quantas letras sobram
        var (nada, erros) = RelatorioFinanceiro.Diarias("3", "80", new string('x', 40), t);
        Assert.Null(nada);
        Assert.Equal("Use até 36 letras: o resumo das diárias também entra na descrição.", erros["Descricao"]);
    }

    [Fact]
    public void Gestao_LancamentosECorrecoesViramAtividades()
    {
        var rastro = new Rastro(new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero), "Cássio", null, null, null, null);
        var correcao = new Alteracao(1, RegistroAlterado.Despesa, 1, OperacaoAlteracao.Corrigiu,
            """{"id": 1, "valor": 300.00, "data": "2026-11-05", "categoria": "medicamentos", "descricao": "Vacina", "lote": "Garrotes"}""",
            """{"id": 1, "valor": 350.00, "data": "2026-11-05", "categoria": "medicamentos", "descricao": "Vacina", "lote": "Garrotes"}""",
            "Cássio", new DateTimeOffset(2026, 11, 10, 2, 0, 0, TimeSpan.Zero));
        var eventos = AtividadesDeGestao.Montar(
            [new MovimentoEstoque(TipoMovimento.Compra, 1, new ProdutoRacao(TipoSuplemento.Racao, "Engorda"), 1000, 2000, null, null, new DateOnly(2026, 11, 1), rastro)],
            [new CustoLancado(new CustoFixo(1, CategoriaCusto.MaoDeObra, "Vaqueiro", 1800, new DateOnly(2026, 1, 1), true, null), rastro)],
            [new DespesaLancada(new Despesa(1, CategoriaDespesa.Medicamentos, "Vacina", 350, new DateOnly(2026, 11, 5), Garrotes, "Garrotes"), rastro)],
            [new ProtocoloNaLinha("Engorda", rastro.CriadoEm)], [correcao],
            i => DateOnly.FromDateTime(i.ToOffset(TimeSpan.FromHours(-3)).DateTime), Hoje);

        Assert.Equal([TipoAtividade.CompraDeRacao, TipoAtividade.CustoLancado, TipoAtividade.DespesaLancada, TipoAtividade.ProtocoloCadastrado,
            TipoAtividade.LancamentoCorrigido], eventos.Select(e => e.Atividade!.Value));
        Assert.All(eventos, e => Assert.Equal(CategoriaAtividade.Gestao, e.Atividade!.Value.Categoria()));
        Assert.Equal("Garrotes", eventos[2].Lote);
        var corrigido = eventos[^1];
        // 2h UTC do dia 10 é 23h do dia 9 na Bahia
        Assert.Equal((new DateOnly(2026, 11, 9), "valor", "R$ 300,00", "R$ 350,00"), (corrigido.Data, corrigido.Descricao, corrigido.Antes, corrigido.Depois));
    }
}

/// <summary>Despesas no banco: lote da mesma fazenda, correção com versão, exclusão e o lote apagado de vez soltando a despesa.</summary>
public sealed class DespesasNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static async Task<(Guid Usuario, Guid Fazenda, Guid Lote)> CriarAsync(NpgsqlConnection conexao)
    {
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        var lote = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', 40) RETURNING id", new { fazenda });
        return (usuario, fazenda, lote);
    }

    [FatoComBanco]
    public async Task Despesa_CorrigeComVersaoExcluiENaoDuplica()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (usuario, fazenda, lote) = await CriarAsync(conexao);
        var (_, outraFazenda, loteDeOutra) = await CriarAsync(conexao);
        var despesas = new RepositorioDespesas(banco.Fabrica);
        var dia = new DateOnly(2026, 11, 5);

        var envio = Guid.NewGuid();
        Assert.True(await despesas.LancarAsync(fazenda, CategoriaDespesa.Medicamentos, "Vacina", 300, dia, lote, usuario, envio));
        Assert.False(await despesas.LancarAsync(fazenda, CategoriaDespesa.Medicamentos, "Vacina", 300, dia, lote, usuario, envio));
        await Assert.ThrowsAsync<PostgresException>(() => despesas.LancarAsync(fazenda, CategoriaDespesa.Outros, null, 10, dia, loteDeOutra, usuario));
        var (d, rastro) = Assert.Single(await despesas.ListarAsync(fazenda));
        Assert.Equal("Garrotes", d.LoteNome);

        // Duas pessoas abriram o mesmo formulário: a primeira corrige, a segunda é recusada (não passa por cima)
        Assert.Equal(ResultadoCorrecao.Corrigido, await despesas.CorrigirAsync(fazenda, d.Id, d.Categoria, d.Descricao, 350, dia, lote, usuario, rastro.Versao));
        Assert.Equal(ResultadoCorrecao.AlteradoPorOutro, await despesas.CorrigirAsync(fazenda, d.Id, d.Categoria, d.Descricao, 999, dia, lote, usuario, rastro.Versao));
        Assert.Equal(ResultadoCorrecao.NaoEncontrado, await despesas.CorrigirAsync(outraFazenda, d.Id, d.Categoria, null, 1, dia, null, usuario));
        var atual = (await despesas.ObterAsync(fazenda, d.Id))!;
        Assert.Equal(350m, atual.Despesa.Valor);
        var correcao = Assert.Single(await new RepositorioAlteracoes(banco.Fabrica).ListarAsync(fazenda, [RegistroAlterado.Despesa], d.Id));
        Assert.Equal([new MudancaDeCampo("Valor", "R$ 300,00", "R$ 350,00")], ServicoAlteracoes.Mudancas(correcao, new DateOnly(2026, 11, 18)));
        // Com a versão nova, corrige de novo (tirando o lote)
        Assert.Equal(ResultadoCorrecao.Corrigido,
            await despesas.CorrigirAsync(fazenda, d.Id, d.Categoria, d.Descricao, 350, dia, null, usuario, atual.Rastro.Versao));

        Assert.True(await despesas.ExcluirAsync(fazenda, d.Id, usuario));
        Assert.Empty(await despesas.ValendoAsync(fazenda));
        Assert.True((await despesas.ObterAsync(fazenda, d.Id))!.Rastro.Excluido);
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync("DELETE FROM despesa WHERE id = @Id", d));
    }

    [FatoComBanco]
    public async Task LoteApagadoDeVez_SoltaADespesaQueContinuaValendo()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (usuario, fazenda, lote) = await CriarAsync(conexao);
        var despesas = new RepositorioDespesas(banco.Fabrica);
        await despesas.LancarAsync(fazenda, CategoriaDespesa.Medicamentos, "Vacina", 300, new DateOnly(2026, 11, 5), lote, usuario);

        await conexao.ExecuteAsync("SELECT * FROM apagar_lote_de_vez(@lote)", new { lote });

        var d = Assert.Single(await despesas.ValendoAsync(fazenda));
        Assert.Null(d.LoteId);
        Assert.Empty(await new RepositorioAlteracoes(banco.Fabrica).ListarAsync(fazenda));
    }

    [FatoComBanco]
    public async Task OutrosLancamentos_TambemRecusamCorrecaoSobreCorrecao()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (usuario, fazenda, _) = await CriarAsync(conexao);
        var estoque = new RepositorioEstoque(banco.Fabrica);
        var custos = new RepositorioCustos(banco.Fabrica);
        var protocolos = new RepositorioProtocolo(banco.Fabrica);
        var produto = new ProdutoRacao(TipoSuplemento.Racao, null);
        await estoque.RegistrarCompraAsync(fazenda, produto, 100, 50, new DateOnly(2026, 11, 1), usuario);
        await custos.LancarAsync(fazenda, CategoriaCusto.Diesel, null, 600, new DateOnly(2026, 11, 1), false, usuario);
        var id = (await protocolos.CriarAsync(fazenda, "Engorda", FaseProtocolo.Engorda, [new(1, 0.3m, 0.3m)], usuario))!.Value;

        var compra = Assert.Single(await estoque.MovimentosAsync(fazenda));
        Assert.Equal(ResultadoCorrecao.Corrigido, await estoque.CorrigirAsync(fazenda, TipoMovimento.Compra, compra.Id, produto, 80, 50, null, null, compra.Data, usuario, compra.Rastro.Versao));
        Assert.Equal(ResultadoCorrecao.AlteradoPorOutro, await estoque.CorrigirAsync(fazenda, TipoMovimento.Compra, compra.Id, produto, 70, 50, null, null, compra.Data, usuario, compra.Rastro.Versao));

        var (custo, rastroCusto) = Assert.Single(await custos.LancamentosAsync(fazenda));
        Assert.Equal(ResultadoCorrecao.Corrigido, await custos.CorrigirAsync(fazenda, custo.Id, custo.Categoria, null, 650, custo.Mes, false, usuario, rastroCusto.Versao));
        Assert.Equal(ResultadoCorrecao.AlteradoPorOutro, await custos.CorrigirAsync(fazenda, custo.Id, custo.Categoria, null, 700, custo.Mes, false, usuario, rastroCusto.Versao));

        var (_, rastroProtocolo) = (await protocolos.ObterAsync(fazenda, id))!.Value;
        Assert.Equal(ResultadoCorrecao.Corrigido, await protocolos.CorrigirAsync(fazenda, id, "Engorda", FaseProtocolo.Engorda, [new(1, 0.4m, 0.4m)], usuario, rastroProtocolo.Versao));
        Assert.Equal(ResultadoCorrecao.AlteradoPorOutro, await protocolos.CorrigirAsync(fazenda, id, "Engorda", FaseProtocolo.Engorda, [new(1, 0.5m, 0.5m)], usuario, rastroProtocolo.Versao));
    }
}
