using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Os ciclos no banco: cadastrar com a dieta das fases (o envio repetido e o nome em uso), corrigir trocando a dieta (a
/// versão), as travas do banco (fases que fecham 100%, alimento de outra fazenda, dieta só no planejado, status que não
/// volta, objetivo por peso ou por data) e o alimento em uso que não sai. A engorda em andamento: começar leva o lote ao
/// curral (uma engorda por lote) e o trato do dia (um por dia, corrigido com a versão, nunca apagado).
/// </summary>
public sealed class CiclosNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioCiclos Ciclos => new(banco.Fabrica);
    private RepositorioIngredientes Ingredientes => new(banco.Fabrica);
    private RepositorioGado Gado => new(banco.Fabrica);
    private RepositorioCurrais Currais => new(banco.Fabrica);
    private static readonly DateOnly Entrada = new(2026, 7, 3);

    /// <summary>Um lote de corte (sem lugar) e um curral da fazenda.</summary>
    private async Task<(Guid Lote, Guid Curral)> LoteECurralAsync(Guid fazenda, Guid usuario, string lote = "Garrotes", int cabecas = 20)
    {
        var loteId = await Gado.CriarAsync(fazenda, lote, CategoriaLote.Garrote, cabecas, 360m, null, new DateOnly(2026, 6, 1));
        var curral = await Currais.CadastrarAsync(fazenda, new CurralNovo($"Curral de {lote}", 30m, 20m, 15m, true, 10m, 5m, null, null, null), usuario,
            Guid.NewGuid());
        return (loteId, curral);
    }

    /// <summary>Começa o ciclo com um lote e um curral novos, no dia <see cref="Entrada"/>.</summary>
    private async Task<(Guid Lote, Guid Curral)> ComecarAsync(Guid fazenda, Guid ciclo, Guid usuario, string lote = "Garrotes")
    {
        var (loteId, curral) = await LoteECurralAsync(fazenda, usuario, lote);
        Assert.Equal(ResultadoComeco.Gravado, (await Ciclos.ComecarAsync(fazenda, ciclo, new ComecoDoCiclo(loteId, curral, Entrada, 365m, []), usuario)).Resultado);
        return (loteId, curral);
    }

    private static NovoTrato Trato(DateOnly data, long palma, long silagem, int cocho = 1, decimal fator = 1m) =>
        new(data, FaseDieta.Recepcao, 20, new LeituraDoTrato(cocho, 3, null, 0, true), fator, true, [new(palma, 400m), new(silagem, 100.5m)]);

    private async Task<(Guid Usuario, Guid Fazenda, long Palma, long Silagem, long Milho)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        var palma = (await Ingredientes.AdicionarDoCatalogoAsync(fazenda, "palma", usuario, Guid.NewGuid())).Id!.Value;
        var silagem = (await Ingredientes.AdicionarDoCatalogoAsync(fazenda, "silagem_sorgo", usuario, Guid.NewGuid())).Id!.Value;
        var milho = (await Ingredientes.AdicionarDoCatalogoAsync(fazenda, "milho_moido", usuario, Guid.NewGuid())).Id!.Value;
        return (usuario, fazenda, palma, silagem, milho);
    }

    private static DadosCiclo Dados(string nome = "Garrotes da seca", decimal? pesoAlvo = 500m) =>
        new(nome, null, null, ModalidadeCiclo.Terminacao, CategoriaCotacao.BoiGordo, 30, 380m, new DateOnly(2026, 7, 1), 1.2m, pesoAlvo,
            pesoAlvo is null ? new DateOnly(2026, 11, 1) : null, null, 5600m, null, null);

    private static List<FaseDoCiclo> Fases(long palma, long silagem, long milho) =>
    [
        new(FaseDieta.Recepcao, 1, [new(palma, 50m), new(silagem, 50m)]),
        new(FaseDieta.Adaptacao1, 5, [new(palma, 35m), new(silagem, 25m), new(milho, 40m)]),
        new(FaseDieta.Terminacao, null, [new(palma, 30m), new(silagem, 20m), new(milho, 50m)]),
    ];

    [FatoComBanco]
    public async Task Cadastrar_ComAsFases_MesmoEnvioNaoRepete_NomeNaoRepete()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var envio = Guid.NewGuid();

        var (resultado, id) = await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario, envio);
        Assert.Equal(ResultadoCiclo.Gravado, resultado);
        Assert.Equal((ResultadoCiclo.Repetido, id), await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario, envio));
        Assert.Equal(ResultadoCiclo.NomeEmUso,
            (await Ciclos.CadastrarAsync(fazenda, Dados(" GARROTES da seca "), Fases(palma, silagem, milho), usuario, Guid.NewGuid())).Resultado);

        var ciclo = Assert.Single(await Ciclos.ListarAsync(fazenda));
        Assert.Equal(StatusCiclo.Planejado, ciclo.Status);
        Assert.Equal(Dados(), ciclo.Dados);
        Assert.Equal([FaseDieta.Recepcao, FaseDieta.Adaptacao1, FaseDieta.Terminacao], ciclo.Fases.Select(f => f.Fase));
        Assert.Equal([1, 5, null], ciclo.Fases.Select(f => f.Dias));
        Assert.Equal([milho, palma, silagem], ciclo.Terminacao!.Itens.Select(i => i.IngredienteId));
        Assert.Equal(50m, ciclo.Terminacao.Itens[0].PctMs);
    }

    [FatoComBanco]
    public async Task Corrigir_TrocaADieta_ComAVersao()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var (_, id) = await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario);
        var antes = (await Ciclos.ObterAsync(fazenda, id!.Value))!;

        List<FaseDoCiclo> novas = [new(FaseDieta.Terminacao, null, [new(silagem, 40m), new(milho, 60m)])];
        Assert.Equal(ResultadoCiclo.Gravado, await Ciclos.CorrigirAsync(fazenda, id.Value, Dados(pesoAlvo: null), novas, usuario, antes.Versao));
        Assert.Equal(ResultadoCiclo.AlteradoPorOutro, await Ciclos.CorrigirAsync(fazenda, id.Value, Dados(), novas, usuario, antes.Versao));

        var depois = (await Ciclos.ObterAsync(fazenda, id.Value))!;
        Assert.Null(depois.Dados.PesoAlvoKg);
        Assert.Equal(new DateOnly(2026, 11, 1), depois.Dados.DataSaida);
        Assert.Equal([FaseDieta.Terminacao], depois.Fases.Select(f => f.Fase));
        Assert.Equal(ResultadoCiclo.NaoEncontrado, await Ciclos.CorrigirAsync(Guid.NewGuid(), id.Value, Dados(), novas, usuario));
    }

    [FatoComBanco]
    public async Task Banco_FaseQueNaoFecha100_AlimentoDeOutraFazenda_Recusa()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var (_, _, outraPalma, _, _) = await CriarAsync();

        List<FaseDoCiclo> naoFecha = [new(FaseDieta.Terminacao, null, [new(palma, 40m), new(milho, 50m)])];
        var erro = await Assert.ThrowsAsync<PostgresException>(() => Ciclos.CadastrarAsync(fazenda, Dados(), naoFecha, usuario));
        Assert.Contains("fechar 100%", erro.MessageText, StringComparison.Ordinal);

        List<FaseDoCiclo> deOutra = [new(FaseDieta.Terminacao, null, [new(outraPalma, 50m), new(silagem, 50m)])];
        erro = await Assert.ThrowsAsync<PostgresException>(() => Ciclos.CadastrarAsync(fazenda, Dados(), deOutra, usuario));
        Assert.Contains("não é da fazenda", erro.MessageText, StringComparison.Ordinal);

        // Nada ficou pela metade
        Assert.Empty(await Ciclos.ListarAsync(fazenda));
    }

    [FatoComBanco]
    public async Task Banco_ObjetivoDieta_SoNoPlanejado_StatusNaoVolta()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var (_, id) = await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario);
        await using var c = await banco.Fabrica.AbrirAsync();

        // Peso-alvo e data de saída juntos não
        await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("UPDATE ciclo_confinamento SET data_saida = '2026-12-01' WHERE id = @id", new { id }));
        // A terminação não tem dias; as outras fases têm
        await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("UPDATE dieta SET dias = 10 WHERE ciclo_id = @id AND fase = 'terminacao'", new { id }));

        await ComecarAsync(fazenda, id!.Value, usuario);
        var erro = await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("UPDATE dieta_item SET pct_ms = pct_ms WHERE dieta_id IN (SELECT id FROM dieta WHERE ciclo_id = @id)", new { id }));
        Assert.Contains("só muda com o ciclo planejado", erro.MessageText, StringComparison.Ordinal);
        erro = await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("UPDATE ciclo_confinamento SET status = 'planejado' WHERE id = @id", new { id }));
        Assert.Contains("não volta", erro.MessageText, StringComparison.Ordinal);
        Assert.Equal(ResultadoCiclo.NaoPlanejado, await Ciclos.CorrigirAsync(fazenda, id.Value, Dados(), Fases(palma, silagem, milho), usuario));
    }

    [FatoComBanco]
    public async Task AlimentoNaDieta_NaoSai_DepoisDeExcluirOCicloSai()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var (_, id) = await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario);

        Assert.Equal(ResultadoIngrediente.EmUso, await Ingredientes.ExcluirAsync(fazenda, milho, usuario));
        Assert.True(await Ciclos.ExcluirAsync(fazenda, id!.Value, usuario));
        Assert.False(await Ciclos.ExcluirAsync(fazenda, id.Value, usuario));
        Assert.Empty(await Ciclos.ListarAsync(fazenda));
        Assert.Equal(ResultadoIngrediente.Gravado, await Ingredientes.ExcluirAsync(fazenda, milho, usuario));
    }

    [FatoComBanco]
    public async Task ApagarAFazenda_LevaOsCiclos()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario);
        var (_, emAndamento) = await Ciclos.CadastrarAsync(fazenda, Dados("Outro"), Fases(palma, silagem, milho), usuario);
        var (lote, _) = await ComecarAsync(fazenda, emAndamento!.Value, usuario);
        Assert.Equal(ResultadoTrato.Gravado, await Ciclos.GravarTratoAsync(emAndamento.Value, Trato(Entrada, palma, silagem), usuario, null, null));
        await using var c = await banco.Fabrica.AbrirAsync();
        // O lote não sai com a fazenda (histórico do gado): o teste o tira antes, como o suporte faz
        await c.ExecuteAsync("SELECT apagar_lote_de_vez(@lote)", new { lote });
        await c.ExecuteAsync("DELETE FROM fazenda WHERE id = @fazenda", new { fazenda });
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM ciclo_confinamento WHERE fazenda_id = @fazenda", new { fazenda }));
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM trato WHERE ciclo_id = @emAndamento", new { emAndamento }));
    }

    [FatoComBanco]
    public async Task Comecar_LevaOLoteInteiroAoCurral_UmaEngordaPorLote()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var (_, id) = await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario);
        var (lote, curral) = await LoteECurralAsync(fazenda, usuario);

        var (resultado, _) = await Ciclos.ComecarAsync(fazenda, id!.Value,
            new ComecoDoCiclo(lote, curral, Entrada, 365m, [ItemEntrada.Pesagem, ItemEntrada.Recepcao, ItemEntrada.Pesagem]), usuario);
        Assert.Equal(ResultadoComeco.Gravado, resultado);

        var ciclo = (await Ciclos.ObterAsync(fazenda, id.Value))!;
        Assert.Equal(StatusCiclo.Andamento, ciclo.Status);
        // As cabeças são as do lote (20), não as do plano (30)
        Assert.Equal((lote, curral, Entrada, 20, 365m), (ciclo.Dados.LoteId!.Value, ciclo.Dados.CurralId!.Value, ciclo.Dados.DataEntrada, ciclo.Dados.Cabecas,
            ciclo.Dados.PesoEntradaKg));
        Assert.Equal([ItemEntrada.Recepcao, ItemEntrada.Pesagem], ciclo.EntradaFeito);
        var lugares = await Gado.LocaisAsync(lote);
        Assert.Contains(lugares, l => l.CurralId == curral && l.Desde == Entrada && l.Ate is null);
        Assert.Contains(lugares, l => l.CurralId is null && l.Ate == Entrada);

        Assert.Equal(ResultadoComeco.NaoPlanejado, (await Ciclos.ComecarAsync(fazenda, id.Value, new ComecoDoCiclo(lote, curral, Entrada, 365m, []), usuario)).Resultado);
        var (_, outro) = await Ciclos.CadastrarAsync(fazenda, Dados("Outro"), Fases(palma, silagem, milho), usuario);
        Assert.Equal(ResultadoComeco.LoteEmOutra,
            (await Ciclos.ComecarAsync(fazenda, outro!.Value, new ComecoDoCiclo(lote, curral, Entrada.AddDays(1), 365m, []), usuario)).Resultado);
        // O lote foi para o lugar de agora depois do dia pedido
        var (novoLote, _) = await LoteECurralAsync(fazenda, usuario, "Novilhas");
        Assert.Equal((ResultadoComeco.LugarDepois, new DateOnly(2026, 6, 1)),
            await Ciclos.ComecarAsync(fazenda, outro.Value, new ComecoDoCiclo(novoLote, curral, new DateOnly(2026, 5, 20), 365m, []), usuario));

        Assert.True(await Ciclos.EntradaAsync(fazenda, id.Value, [ItemEntrada.Vacinas], usuario));
        Assert.Equal([ItemEntrada.Vacinas], (await Ciclos.ObterAsync(fazenda, id.Value))!.EntradaFeito);
        Assert.False(await Ciclos.EntradaAsync(fazenda, outro.Value, [ItemEntrada.Vacinas], usuario));
    }

    [FatoComBanco]
    public async Task Banco_EngordaSoComecaComLoteECurral()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var (_, id) = await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario);
        await using var c = await banco.Fabrica.AbrirAsync();

        var erro = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "UPDATE ciclo_confinamento SET status = 'andamento', iniciado_em = now(), iniciado_por = @usuario WHERE id = @id", new { id, usuario }));
        Assert.Contains("lote e o curral", erro.MessageText, StringComparison.Ordinal);
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "UPDATE ciclo_confinamento SET entrada_feito = '{banho}' WHERE id = @id", new { id }));
    }

    [FatoComBanco]
    public async Task Trato_UmPorDia_CorrigeComAVersao_NaoApaga()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var (_, id) = await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario);
        var ciclo = id!.Value;
        Assert.Equal(ResultadoTrato.NaoAndamento, await Ciclos.GravarTratoAsync(ciclo, Trato(Entrada, palma, silagem), usuario, null, null));
        await ComecarAsync(fazenda, ciclo, usuario);
        var envio = Guid.NewGuid();

        Assert.Equal(ResultadoTrato.Gravado, await Ciclos.GravarTratoAsync(ciclo, Trato(Entrada, palma, silagem), usuario, envio, null));
        Assert.Equal(ResultadoTrato.Repetido, await Ciclos.GravarTratoAsync(ciclo, Trato(Entrada, palma, silagem), usuario, envio, null));
        Assert.Equal(ResultadoTrato.JaTemNoDia, await Ciclos.GravarTratoAsync(ciclo, Trato(Entrada, palma, silagem, 3), usuario, Guid.NewGuid(), null));
        // Antes da entrada, não
        Assert.Equal(ResultadoTrato.NaoAndamento, await Ciclos.GravarTratoAsync(ciclo, Trato(Entrada.AddDays(-1), palma, silagem), usuario, null, null));

        var gravado = Assert.Single(await Ciclos.TratosAsync(ciclo));
        Assert.Equal((Entrada, FaseDieta.Recepcao, 20, 1, 1m, true), (gravado.Data, gravado.Fase, gravado.Dados.Cabecas, gravado.Leitura.CochoNota,
            gravado.Fator, gravado.Dados.ComoSugerido));
        Assert.Equal([(palma, 400m), (silagem, 100.5m)], gravado.Dados.Itens.OrderBy(i => i.KgMnLote).Reverse().Select(i => (i.IngredienteId, i.KgMnLote)));
        Assert.Equal("Cássio", gravado.UsuarioNome);

        var corrigido = Trato(Entrada, palma, silagem, 2, 0.95m) with { ComoSugerido = false, Itens = [new(palma, 380m)] };
        Assert.Equal(ResultadoTrato.Corrigido, await Ciclos.GravarTratoAsync(ciclo, corrigido, usuario, Guid.NewGuid(), gravado.Versao));
        Assert.Equal(ResultadoTrato.AlteradoPorOutro, await Ciclos.GravarTratoAsync(ciclo, corrigido, usuario, Guid.NewGuid(), gravado.Versao));
        var depois = Assert.Single(await Ciclos.TratosAsync(ciclo));
        Assert.Equal((2, 0.95m, false), (depois.Leitura.CochoNota, depois.Fator, depois.Dados.ComoSugerido));
        Assert.Equal([new ItemDoTrato(palma, 380m)], depois.Dados.Itens);

        await using var c = await banco.Fabrica.AbrirAsync();
        var erro = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM trato WHERE ciclo_id = @ciclo", new { ciclo }));
        Assert.Contains("não se apaga", erro.MessageText, StringComparison.Ordinal);
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE trato SET data = data + 1 WHERE ciclo_id = @ciclo", new { ciclo }));
        // Alimento de outra fazenda não entra no trato
        var (_, _, outraPalma, _, _) = await CriarAsync();
        erro = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "INSERT INTO trato_item (trato_id, ingrediente_id, kg_mn_lote) VALUES (@trato, @outraPalma, 10)", new { trato = depois.Id, outraPalma }));
        Assert.Contains("não é da fazenda", erro.MessageText, StringComparison.Ordinal);
    }

    [FatoComBanco]
    public async Task Saida_VenderParteNaoEncerra_VenderTodosEncerraAEngorda()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var (_, id) = await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario);
        var ciclo = id!.Value;
        var (lote, _) = await ComecarAsync(fazenda, ciclo, usuario);
        var vendas = new RepositorioVendaEComida(banco.Fabrica);

        Assert.Equal(ResultadoSaude.Gravado, await vendas.RegistrarVendaAsync(fazenda, lote, Entrada.AddDays(60), 5, 480m, null, 15000m, null, usuario));
        Assert.Equal(StatusCiclo.Andamento, (await Ciclos.ObterAsync(fazenda, ciclo))!.Status);

        Assert.Equal(ResultadoSaude.LoteEncerrado, await vendas.RegistrarVendaAsync(fazenda, lote, Entrada.AddDays(90), 15, 500m, null, 48000m, null, usuario));
        var encerrado = (await Ciclos.ObterAsync(fazenda, ciclo))!;
        Assert.Equal((StatusCiclo.Encerrado, Entrada.AddDays(90)), (encerrado.Status, encerrado.EncerradoEm));
        // Encerrada não recebe trato
        Assert.Equal(ResultadoTrato.NaoAndamento, await Ciclos.GravarTratoAsync(ciclo, Trato(Entrada.AddDays(91), palma, silagem), usuario, null, null));

        // Encerrada tem o dia; as outras não
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("UPDATE ciclo_confinamento SET encerrado_em = NULL WHERE id = @ciclo", new { ciclo }));
        var (_, outro) = await Ciclos.CadastrarAsync(fazenda, Dados("Outra"), Fases(palma, silagem, milho), usuario);
        await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("UPDATE ciclo_confinamento SET encerrado_em = '2026-08-01' WHERE id = @outro", new { outro }));
    }

    [FatoComBanco]
    public async Task MorremTodos_EncerraAEngorda()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var (_, id) = await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario);
        var (lote, _) = await ComecarAsync(fazenda, id!.Value, usuario);

        Assert.Equal(ResultadoSaude.LoteEncerrado, await new RepositorioSaude(banco.Fabrica).RegistrarAsync(fazenda, lote, TipoSaude.Morte,
            Entrada.AddDays(10), "Raio", null, 20, null, null, null, usuario));
        var ciclo = (await Ciclos.ObterAsync(fazenda, id.Value))!;
        Assert.Equal((StatusCiclo.Encerrado, Entrada.AddDays(10)), (ciclo.Status, ciclo.EncerradoEm));
    }

    [FatoComBanco]
    public async Task Despesa_LigadaAEngordaDaFazenda_TrocaVaiParaORastro()
    {
        var (usuario, fazenda, palma, silagem, milho) = await CriarAsync();
        var (_, id) = await Ciclos.CadastrarAsync(fazenda, Dados(), Fases(palma, silagem, milho), usuario);
        var ciclo = id!.Value;
        var despesas = new RepositorioDespesas(banco.Fabrica);

        Assert.True(await despesas.LancarAsync(fazenda, CategoriaDespesa.Reposicao, "30 garrotes", 99000m, Entrada, null, usuario, Guid.NewGuid(), ciclo));
        var lancada = Assert.Single(await despesas.ListarAsync(fazenda));
        Assert.Equal((CategoriaDespesa.Reposicao, ciclo), (lancada.Despesa.Categoria, lancada.Despesa.CicloId!.Value));

        // Engorda de outra fazenda, não
        var (outroUsuario, outraFazenda, op, os, om) = await CriarAsync();
        var (_, deOutra) = await Ciclos.CadastrarAsync(outraFazenda, Dados(), Fases(op, os, om), outroUsuario);
        await Assert.ThrowsAsync<PostgresException>(() =>
            despesas.LancarAsync(fazenda, CategoriaDespesa.Frete, null, 800m, Entrada, null, usuario, null, deOutra));

        // Soltar da engorda: o rastro diz de qual
        Assert.Equal(ResultadoCorrecao.Corrigido, await despesas.CorrigirAsync(fazenda, lancada.Despesa.Id, CategoriaDespesa.Reposicao, "30 garrotes",
            99000m, Entrada, null, usuario, lancada.Rastro.Versao, null));
        var rastro = await new RepositorioAlteracoes(banco.Fabrica).UltimaAsync(fazenda, RegistroAlterado.Despesa, lancada.Despesa.Id);
        Assert.Equal([new MudancaDeCampo("Engorda", "Garrotes da seca", "nenhuma")], ServicoAlteracoes.Mudancas(rastro!, Entrada));

        // Com a engorda excluída, a despesa já ligada continua se corrigindo; ligar de novo, não
        Assert.True(await despesas.LancarAsync(fazenda, CategoriaDespesa.Frete, null, 800m, Entrada, null, usuario, null, ciclo));
        var frete = (await despesas.ListarAsync(fazenda)).Single(d => d.Despesa.Categoria == CategoriaDespesa.Frete);
        Assert.True(await Ciclos.ExcluirAsync(fazenda, ciclo, usuario));
        Assert.Equal(ResultadoCorrecao.Corrigido, await despesas.CorrigirAsync(fazenda, frete.Despesa.Id, CategoriaDespesa.Frete, null, 900m, Entrada, null,
            usuario, frete.Rastro.Versao, ciclo));
        await Assert.ThrowsAsync<PostgresException>(() => despesas.CorrigirAsync(fazenda, lancada.Despesa.Id, CategoriaDespesa.Reposicao, null, 99000m,
            Entrada, null, usuario, null, ciclo));

        // A fazenda apagada leva o ciclo e as despesas dele
        await using var c = await banco.Fabrica.AbrirAsync();
        await c.ExecuteAsync("DELETE FROM fazenda WHERE id = @fazenda", new { fazenda });
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM despesa WHERE fazenda_id = @fazenda", new { fazenda }));
    }
}
