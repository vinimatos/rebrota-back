using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Regras sem banco: a saída avulsa no saldo e o rastro em palavras.</summary>
public class CorrecaoDeLancamentosTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 18);
    private static readonly ServicoEstoque Estoque = new(Frases.Padrao);
    private static readonly ProdutoRacao Sal = new(TipoSuplemento.SalMineral, null);

    [Fact]
    public void Saldo_DescontaSaidaAvulsaDepoisDaContagem()
    {
        // Comprou 1.000 em 1/11, contou 900 em 10/11; saíram 100 em 5/11 (já na contagem) e 150 em 12/11: deve ter 750
        var s = Assert.Single(Estoque.Calcular([new CompraRacao(1, Sal, 1000, 500, new DateOnly(2026, 11, 1))],
            [new ContagemRacao(1, Sal, 900, new DateOnly(2026, 11, 10))], [], Hoje,
            [new SaidaRacao(1, Sal, 100, new DateOnly(2026, 11, 5)), new SaidaRacao(2, Sal, 150, new DateOnly(2026, 11, 12))]));
        Assert.Equal(750m, s.SaldoKg);

        // Sem contagem, toda saída até hoje desconta; a de amanhã não
        var semContagem = Assert.Single(Estoque.Calcular([new CompraRacao(1, Sal, 1000, 500, new DateOnly(2026, 11, 1))], [], [], Hoje,
            [new SaidaRacao(1, Sal, 100, new DateOnly(2026, 11, 5)), new SaidaRacao(2, Sal, 50, Hoje.AddDays(1))]));
        Assert.Equal(900m, semContagem.SaldoKg);
    }

    [Fact]
    public void ValidarSaida_PedeKgMotivoEDia()
    {
        var erros = ServicoEstoque.ValidarSaida(0, null, new string('x', 61), Hoje.AddDays(1), Hoje);
        Assert.Equal(["Data", "Descricao", "Kg", "Motivo"], erros.Keys.Order());
        Assert.Empty(ServicoEstoque.ValidarSaida(250, MotivoSaida.Perda, "chuva molhou", Hoje, Hoje));
    }

    [Fact]
    public void Mudancas_EmPalavrasNaOrdemDoFormulario()
    {
        var a = new Alteracao(1, RegistroAlterado.RacaoSaida, 7, OperacaoAlteracao.Corrigiu,
            """{"id": 7, "kg": 100.000, "data": "2026-11-01", "nome": null, "tipo": "racao", "motivo": "perda", "descricao": null}""",
            """{"id": 7, "kg": 80.000, "data": "2026-11-02", "nome": null, "tipo": "racao", "motivo": "outro_uso", "descricao": "cocho"}""",
            "Cássio", DateTimeOffset.UtcNow);
        Assert.Equal(
        [
            new MudancaDeCampo("Descrição", "—", "cocho"),
            new MudancaDeCampo("Quantidade", "100 kg", "80 kg"),
            new MudancaDeCampo("Motivo", "Perdeu (molhou, estragou)", "Outro uso"),
            new MudancaDeCampo("Dia", "1 de novembro", "2 de novembro"),
        ], ServicoAlteracoes.Mudancas(a, Hoje));
        Assert.Equal("Ração · 100 kg · Perdeu (molhou, estragou) · 1 de novembro", ServicoAlteracoes.Resumo(a.Registro, a.Antes, Hoje));
        Assert.Equal("Nada mudou.", ServicoAlteracoes.AvisoDaCorrecao(a, a, Hoje));
        Assert.StartsWith("Descrição: — → cocho. Quantidade: 100 kg → 80 kg.", ServicoAlteracoes.AvisoDaCorrecao(null, a, Hoje));
    }

    [Fact]
    public void Mudancas_DoCustoEDoProtocolo()
    {
        var custo = new Alteracao(1, RegistroAlterado.CustoFixo, 3, OperacaoAlteracao.Corrigiu,
            """{"id": 3, "mes": "2026-01-01", "valor": 1800.00, "ate_mes": null, "todo_mes": true, "categoria": "mao_de_obra", "descricao": "Vaqueiro"}""",
            """{"id": 3, "mes": "2026-01-01", "valor": 1900.00, "ate_mes": null, "todo_mes": true, "categoria": "mao_de_obra", "descricao": "Vaqueiro"}""",
            "Cássio", DateTimeOffset.UtcNow);
        Assert.Equal([new MudancaDeCampo("Valor por mês", "R$ 1.800,00", "R$ 1.900,00")], ServicoAlteracoes.Mudancas(custo, Hoje));

        var protocolo = new Alteracao(2, RegistroAlterado.Protocolo, 4, OperacaoAlteracao.Corrigiu,
            """{"id": 4, "nome": "Engorda", "fase": "engorda", "semanas": [{"semana": 1, "pct_min": 0.3, "pct_max": 0.3}]}""",
            """{"id": 4, "nome": "Engorda", "fase": "engorda", "semanas": [{"semana": 1, "pct_min": 0.3, "pct_max": 0.3}, {"semana": 2, "pct_min": 1.0, "pct_max": 1.5}]}""",
            "Cássio", DateTimeOffset.UtcNow);
        var m = Assert.Single(ServicoAlteracoes.Mudancas(protocolo, Hoje));
        Assert.Equal(("Semanas", "1ª 0,3%", "1ª 0,3% · 2ª 1,0% a 1,5%"), (m.Campo, m.Antes, m.Depois));
    }
}

/// <summary>
/// Os cenários da correção no banco: cadastrar, corrigir sem duplicar, saldo e totais refeitos, excluir sem apagar,
/// rastro com antes e depois, e lançamento de uma fazenda que não se mexe pela outra.
/// </summary>
public sealed class CorrecaoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 11, 18);
    private static readonly ProdutoRacao Racao = new(TipoSuplemento.Racao, "Engorda");

    private static async Task<(Guid Usuario, Guid Fazenda)> CriarAsync(NpgsqlConnection conexao)
    {
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        return (usuario, fazenda);
    }

    private static async Task<decimal> SaldoAsync(RepositorioEstoque repositorio, Guid fazenda) =>
        Assert.Single(new ServicoEstoque(Frases.Padrao).Calcular(await repositorio.ComprasAsync(fazenda), await repositorio.ContagensAsync(fazenda),
            await repositorio.ConsumosAsync(fazenda, Hoje), Hoje, await repositorio.SaidasAsync(fazenda))).SaldoKg;

    [FatoComBanco]
    public async Task Estoque_DescontaOConsumoComOTamanhoDoLoteEmCadaPeriodo()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (usuario, fazenda) = await CriarAsync(conexao);
        var lote = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', 1200) RETURNING id", new { fazenda });
        // Ração por animal (2 kg) e sal pelo lote todo (50 kg por dia), desde 1/10
        await conexao.ExecuteAsync("""
            INSERT INTO suplemento (lote_id, tipo, nome, kg_dia_por_animal, desde) VALUES (@lote, 'racao', 'Engorda', 2, '2026-10-01');
            INSERT INTO suplemento (lote_id, tipo, kg_dia_por_animal, kg_dia_lote, desde) VALUES (@lote, 'sal_mineral', 0.042, 50, '2026-10-01');
            """, new { lote });
        // Em 1/11, a edição do lote passou de 1.200 para 1.000 animais (o histórico grava com o ponto do milhar)
        await new RepositorioGado(banco.Fabrica).EditarAsync(lote, "Garrotes", CategoriaLote.Garrote, 1000,
            [("quantidade", Numeros.Inteiro(1200), Numeros.Inteiro(1000))], new DateOnly(2026, 11, 1), usuario);

        var consumos = await new RepositorioEstoque(banco.Fabrica).ConsumosAsync(fazenda, Hoje);
        var racao = consumos.Where(c => c.Produto.Tipo == TipoSuplemento.Racao).OrderBy(c => c.Desde).ToList();
        Assert.Equal([(1200, new DateOnly(2026, 10, 1), (DateOnly?)new DateOnly(2026, 11, 1)), (1000, new DateOnly(2026, 11, 1), null)],
            racao.Select(c => (c.Animais, c.Desde, c.Ate)));
        // O informado pelo lote todo não muda com o tamanho: um registro, 50 kg por dia
        var sal = Assert.Single(consumos, c => c.Produto.Tipo == TipoSuplemento.SalMineral);
        Assert.Equal(50m, sal.KgDiaPorAnimal * sal.Animais);
        // Mudança depois de hoje não divide
        Assert.Single(await new RepositorioEstoque(banco.Fabrica).ConsumosAsync(fazenda, new DateOnly(2026, 10, 31)), c => c.Produto.Tipo == TipoSuplemento.Racao);
    }

    [FatoComBanco]
    public async Task Estoque_CorrecaoDoNumeroNaoDivideEAMudancaVaiNoDiaEmQueAconteceu()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (usuario, fazenda) = await CriarAsync(conexao);
        var gado = new RepositorioGado(banco.Fabrica);
        var lote = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', 1200) RETURNING id", new { fazenda });
        await conexao.ExecuteAsync("INSERT INTO suplemento (lote_id, tipo, nome, kg_dia_por_animal, desde) VALUES (@lote, 'racao', 'Engorda', 2, '2026-10-01')",
            new { lote });
        // Em 10/11, a edição corrigiu o número (eram 1.000 desde o começo): fica no histórico, mas não divide o consumo
        await gado.EditarAsync(lote, "Garrotes", CategoriaLote.Garrote, 1000, [("quantidade", Numeros.Inteiro(1200), Numeros.Inteiro(1000))],
            new DateOnly(2026, 11, 10), usuario, corrigiuQuantidade: true);
        var racao = Assert.Single(await new RepositorioEstoque(banco.Fabrica).ConsumosAsync(fazenda, Hoje));
        Assert.Equal((1000, new DateOnly(2026, 10, 1)), (racao.Animais, racao.Desde));

        // Em 15/11, a edição diz que saíram 100 em 12/11: a mudança vai no dia 12/11, e o nome mudado vai no dia da edição
        await gado.EditarAsync(lote, "Garrotes de cima", CategoriaLote.Garrote, 900,
            [("nome", "Garrotes", "Garrotes de cima"), ("quantidade", Numeros.Inteiro(1000), Numeros.Inteiro(900))], new DateOnly(2026, 11, 15), usuario,
            quantidadeMudouEm: new DateOnly(2026, 11, 12));
        var historico = await gado.AlteracoesAsync(lote);
        Assert.Equal(
        [
            new AlteracaoLote(new DateOnly(2026, 11, 10), "quantidade", "1.200", "1.000", Correcao: true),
            new AlteracaoLote(new DateOnly(2026, 11, 12), "quantidade", "1.000", "900"),
            new AlteracaoLote(new DateOnly(2026, 11, 15), "nome", "Garrotes", "Garrotes de cima"),
        ], historico);
        var pedacos = (await new RepositorioEstoque(banco.Fabrica).ConsumosAsync(fazenda, Hoje)).OrderBy(c => c.Desde).ToList();
        Assert.Equal([(1000, new DateOnly(2026, 10, 1)), (900, new DateOnly(2026, 11, 12))], pedacos.Select(c => (c.Animais, c.Desde)));
        // A correção só vale para a quantidade (regra também no banco)
        await Assert.ThrowsAnyAsync<Npgsql.PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO lote_alteracao (lote_id, campo, antes, depois, data, usuario_id, correcao) VALUES (@lote, 'nome', 'a', 'b', '2026-11-16', @usuario, true)",
            new { lote, usuario }));
    }

    [FatoComBanco]
    public async Task Estoque_CorrigeSaidaRefazOSaldoSemDuplicarEGuardaOAntes()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (usuario, fazenda) = await CriarAsync(conexao);
        var estoque = new RepositorioEstoque(banco.Fabrica);
        var alteracoes = new RepositorioAlteracoes(banco.Fabrica);

        // Cenário A: cadastro aparece na lista e no saldo; o mesmo formulário enviado duas vezes grava uma só
        var envio = Guid.NewGuid();
        Assert.True(await estoque.RegistrarCompraAsync(fazenda, Racao, 1000, 2000, new DateOnly(2026, 11, 1), usuario, envio));
        Assert.False(await estoque.RegistrarCompraAsync(fazenda, Racao, 1000, 2000, new DateOnly(2026, 11, 1), usuario, envio));
        Assert.True(await estoque.RegistrarSaidaAsync(fazenda, Racao, 100, MotivoSaida.Perda, null, new DateOnly(2026, 11, 10), usuario, Guid.NewGuid()));
        Assert.Equal(900m, await SaldoAsync(estoque, fazenda));

        // Cenário C: a saída era 80, não 100. Corrige no lugar: o saldo vai a 920 e continua havendo uma saída só
        var saida = (await estoque.MovimentosAsync(fazenda)).Single(m => m.Tipo == TipoMovimento.Saida);
        Assert.Equal(ResultadoCorrecao.Corrigido, await estoque.CorrigirAsync(fazenda, TipoMovimento.Saida, saida.Id, Racao, 80, null, MotivoSaida.Perda, "molhou", saida.Data, usuario));
        Assert.Equal(920m, await SaldoAsync(estoque, fazenda));
        var movimentos = await estoque.MovimentosAsync(fazenda);
        Assert.Equal(2, movimentos.Count);
        var corrigida = await estoque.ObterAsync(fazenda, TipoMovimento.Saida, saida.Id);
        Assert.Equal((80m, "molhou", "Cássio"), (corrigida!.Kg, corrigida.Descricao, corrigida.Rastro.AtualizadoPor));

        // Cenário H: o rastro guarda 100 → 80, quem e o quê
        var rastro = Assert.Single(await alteracoes.ListarAsync(fazenda, [RegistroAlterado.RacaoSaida], saida.Id));
        Assert.Equal((OperacaoAlteracao.Corrigiu, "Cássio"), (rastro.Operacao, rastro.Usuario));
        Assert.Contains(new MudancaDeCampo("Quantidade", "100 kg", "80 kg"), ServicoAlteracoes.Mudancas(rastro, Hoje));

        // Corrigir a compra (valor) também não cria outra
        var compra = movimentos.Single(m => m.Tipo == TipoMovimento.Compra);
        Assert.Equal(ResultadoCorrecao.Corrigido, await estoque.CorrigirAsync(fazenda, TipoMovimento.Compra, compra.Id, Racao, 1000, 1800, null, null, compra.Data, usuario));
        Assert.Equal(1800m, Assert.Single(await estoque.ComprasAsync(fazenda)).Valor);

        // Cenário E: excluir tira da conta e guarda; excluído não muda mais nem some do banco
        Assert.True(await estoque.ExcluirAsync(fazenda, TipoMovimento.Saida, saida.Id, usuario));
        Assert.False(await estoque.ExcluirAsync(fazenda, TipoMovimento.Saida, saida.Id, usuario));
        Assert.NotEqual(ResultadoCorrecao.Corrigido, await estoque.CorrigirAsync(fazenda, TipoMovimento.Saida, saida.Id, Racao, 50, null, MotivoSaida.Perda, null, saida.Data, usuario));
        Assert.Equal(1000m, await SaldoAsync(estoque, fazenda));
        Assert.Empty(await estoque.SaidasAsync(fazenda));
        var excluida = await estoque.ObterAsync(fazenda, TipoMovimento.Saida, saida.Id);
        Assert.True(excluida!.Rastro.Excluido);
        Assert.Equal(OperacaoAlteracao.Excluiu, (await alteracoes.UltimaAsync(fazenda, RegistroAlterado.RacaoSaida, saida.Id))!.Operacao);
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync("DELETE FROM racao_saida WHERE id = @Id", saida));
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync("UPDATE alteracao SET operacao = 'parou' WHERE id = @Id", rastro));
    }

    [FatoComBanco]
    public async Task Estoque_LancamentoDeOutraFazendaNaoSeMexe()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (usuario, fazenda) = await CriarAsync(conexao);
        var (outroUsuario, outraFazenda) = await CriarAsync(conexao);
        var estoque = new RepositorioEstoque(banco.Fabrica);
        await estoque.RegistrarContagemAsync(fazenda, Racao, 500, new DateOnly(2026, 11, 1), usuario);
        var contagem = Assert.Single(await estoque.MovimentosAsync(fazenda));

        // Cenário F: pelo número, de outra fazenda, não acha, não corrige, não exclui
        Assert.Null(await estoque.ObterAsync(outraFazenda, TipoMovimento.Contagem, contagem.Id));
        Assert.NotEqual(ResultadoCorrecao.Corrigido, await estoque.CorrigirAsync(outraFazenda, TipoMovimento.Contagem, contagem.Id, Racao, 1, null, null, null, contagem.Data, outroUsuario));
        Assert.False(await estoque.ExcluirAsync(outraFazenda, TipoMovimento.Contagem, contagem.Id, outroUsuario));
        Assert.Empty(await estoque.MovimentosAsync(outraFazenda));
        Assert.Equal(500m, Assert.Single(await estoque.ContagensAsync(fazenda)).Kg);
    }

    [FatoComBanco]
    public async Task Custos_CorrigeValorRefazOTotalSemDuplicarEExclui()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (usuario, fazenda) = await CriarAsync(conexao);
        var (_, outraFazenda) = await CriarAsync(conexao);
        var custos = new RepositorioCustos(banco.Fabrica);
        var regra = new ServicoCustos(Frases.Padrao, new ConfiguracaoGado());
        var mes = new DateOnly(2026, 11, 1);
        decimal TotalDoMes(IReadOnlyList<CustoFixo> lista) => regra.DoMes(lista, [], mes).Total;

        // Cenário D: lançou 1.800 por engano (era 1.900); o toque duplo não duplica
        var envio = Guid.NewGuid();
        Assert.True(await custos.LancarAsync(fazenda, CategoriaCusto.MaoDeObra, "Vaqueiro", 1800, new DateOnly(2026, 1, 1), true, usuario, envio));
        Assert.False(await custos.LancarAsync(fazenda, CategoriaCusto.MaoDeObra, "Vaqueiro", 1800, new DateOnly(2026, 1, 1), true, usuario, envio));
        await custos.LancarAsync(fazenda, CategoriaCusto.Diesel, null, 600, mes, false, usuario);
        Assert.Equal(2400m, TotalDoMes(await custos.ListarAsync(fazenda)));

        var vaqueiro = (await custos.LancamentosAsync(fazenda)).Single(c => c.Custo.TodoMes).Custo;
        Assert.NotEqual(ResultadoCorrecao.Corrigido, await custos.CorrigirAsync(outraFazenda, vaqueiro.Id, CategoriaCusto.MaoDeObra, "x", 1, mes, true, usuario));
        Assert.Equal(ResultadoCorrecao.Corrigido, await custos.CorrigirAsync(fazenda, vaqueiro.Id, CategoriaCusto.MaoDeObra, "Vaqueiro", 1900, new DateOnly(2026, 1, 1), true, usuario));
        Assert.Equal(2, (await custos.LancamentosAsync(fazenda)).Count);
        Assert.Equal(2500m, TotalDoMes(await custos.ListarAsync(fazenda)));
        var alteracoes = new RepositorioAlteracoes(banco.Fabrica);
        var correcao = Assert.Single(await alteracoes.ListarAsync(fazenda, [RegistroAlterado.CustoFixo], vaqueiro.Id));
        Assert.Equal([new MudancaDeCampo("Valor por mês", "R$ 1.800,00", "R$ 1.900,00")], ServicoAlteracoes.Mudancas(correcao, Hoje));

        // Parado continua parado ao corrigir; deixar de repetir tira o "até"
        Assert.True(await custos.PararAsync(fazenda, vaqueiro.Id, mes, usuario));
        Assert.Equal(ResultadoCorrecao.Corrigido, await custos.CorrigirAsync(fazenda, vaqueiro.Id, CategoriaCusto.MaoDeObra, "Vaqueiro José", 1900, new DateOnly(2026, 1, 1), true, usuario));
        Assert.Equal(mes, (await custos.ObterAsync(fazenda, vaqueiro.Id))!.Custo.AteMes);
        Assert.Equal([OperacaoAlteracao.Corrigiu, OperacaoAlteracao.Parou, OperacaoAlteracao.Corrigiu],
            (await alteracoes.ListarAsync(fazenda, [RegistroAlterado.CustoFixo], vaqueiro.Id)).Select(a => a.Operacao));

        // Cenário E: excluir tira de todos os meses, mas o lançamento fica (excluído)
        Assert.True(await custos.ExcluirAsync(fazenda, vaqueiro.Id, usuario));
        Assert.Equal(600m, TotalDoMes(await custos.ListarAsync(fazenda)));
        Assert.True((await custos.ObterAsync(fazenda, vaqueiro.Id))!.Rastro.Excluido);
        Assert.False(await custos.PararAsync(fazenda, vaqueiro.Id, mes, usuario));
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync("DELETE FROM custo_fixo WHERE id = @Id", vaqueiro));
    }

    [FatoComBanco]
    public async Task Protocolo_CorrigeComRastroEExcluiSoSeNenhumLoteUsou()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (usuario, fazenda) = await CriarAsync(conexao);
        var (_, outraFazenda) = await CriarAsync(conexao);
        var protocolos = new RepositorioProtocolo(banco.Fabrica);
        var alteracoes = new RepositorioAlteracoes(banco.Fabrica);
        var id = (await protocolos.CriarAsync(fazenda, "Engorda", FaseProtocolo.Engorda, [new(1, 0.3m, 0.3m)], usuario))!.Value;
        var livre = (await protocolos.CriarAsync(fazenda, "Recria", FaseProtocolo.Recria, [new(1, 0.1m, 0.1m)], usuario))!.Value;

        Assert.NotEqual(ResultadoCorrecao.Corrigido, await protocolos.CorrigirAsync(outraFazenda, id, "x", FaseProtocolo.Outra, [new(1, 1m, 1m)], usuario));
        Assert.Equal(ResultadoCorrecao.Corrigido, await protocolos.CorrigirAsync(fazenda, id, "Engorda forte", FaseProtocolo.Engorda, [new(1, 0.3m, 0.3m), new(2, 1.0m, 1.5m)], usuario));
        var (lido, rastro) = (await protocolos.ObterAsync(fazenda, id))!.Value;
        Assert.Equal(("Engorda forte", 2, "Cássio"), (lido.Nome, lido.Semanas.Count, rastro.AtualizadoPor));
        var correcao = Assert.Single(await alteracoes.ListarAsync(fazenda, [RegistroAlterado.Protocolo], id));
        Assert.Equal(["Nome", "Semanas"], ServicoAlteracoes.Mudancas(correcao, Hoje).Select(m => m.Campo));
        // Salvar sem mudar nada não suja o rastro
        Assert.Equal(ResultadoCorrecao.Corrigido, await protocolos.CorrigirAsync(fazenda, id, "Engorda forte", FaseProtocolo.Engorda, [new(1, 0.3m, 0.3m), new(2, 1.0m, 1.5m)], usuario));
        Assert.Single(await alteracoes.ListarAsync(fazenda, [RegistroAlterado.Protocolo], id));

        // Um lote seguiu: não se exclui. O que ninguém usou, sim (e fica no rastro)
        var lote = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', 40) RETURNING id", new { fazenda });
        await new RepositorioGado(banco.Fabrica).ComecarSuplementosAsync(lote, [new NovoSuplemento(TipoSuplemento.Racao, "Engorda", 3m, null, id)],
            new DateOnly(2026, 11, 5), null);
        var (lotesHoje, usados) = await protocolos.UsoAsync(fazenda);
        Assert.Equal(["Garrotes"], lotesHoje[id]);
        Assert.Equal([id], usados);
        Assert.Equal(ResultadoApagarProtocolo.EmUso, await protocolos.ApagarAsync(fazenda, id, usuario));
        Assert.Equal(ResultadoApagarProtocolo.NaoEncontrado, await protocolos.ApagarAsync(outraFazenda, livre, usuario));
        Assert.Equal(ResultadoApagarProtocolo.Apagado, await protocolos.ApagarAsync(fazenda, livre, usuario));
        Assert.Equal(["Engorda forte"], (await protocolos.ListarAsync(fazenda)).Select(p => p.Nome));
        Assert.Equal(OperacaoAlteracao.Excluiu, (await alteracoes.UltimaAsync(fazenda, RegistroAlterado.Protocolo, livre))!.Operacao);
    }
}
