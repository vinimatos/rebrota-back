using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>A ida à fazenda (deslocamento / visitas): a conta, o valor que o produtor diz, os totais e o rateio, sem banco.</summary>
public class DeslocamentoTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 18);
    private static readonly FrasesDeslocamento T = Frases.Padrao.Deslocamento;
    private static readonly ServicoCustos Custos = new(Frases.Padrao, new ConfiguracaoGado());
    private static readonly Trajeto Bonfim = new(7, "Senhor do Bonfim", null, 45m, true);
    private static readonly Equipamento Hilux = new(3, "Caminhonete", TipoEquipamento.Caminhonete, Combustivel.Diesel, 9m, true);

    private static Despesa Ida(long id, DateOnly data, decimal valor, Viagem? viagem = null) =>
        new(id, CategoriaDespesa.Deslocamento, null, valor, data, null, null) { Viagem = viagem ?? new Viagem() };

    [Fact]
    public void Conta_CombustivelDesgastePedagioEAlimentacao()
    {
        // 90 km (45 de ida e volta) ÷ 10 km por litro × R$ 6 = 54; desgaste 90 × 0,30 = 27; pedágio 12; alimentação 30
        Assert.Equal(123m, ServicoDeslocamento.Conta(ServicoDeslocamento.Km(45, soIda: false), 10, 6, 0.30m, 12, 30));
        // Só a ida: metade dos km
        Assert.Equal(45m, ServicoDeslocamento.Km(45, soIda: true));
        Assert.Equal(27m, ServicoDeslocamento.Conta(45, 10, 6, null, null, null));
        // Sem pedágio nem alimentação, só o combustível
        Assert.Equal(54m, ServicoDeslocamento.Conta(90, 10, 6, null, null, null));
        // Só o desgaste já é conta (moto sem preço do litro)
        Assert.Equal(27m, ServicoDeslocamento.Conta(90, null, null, 0.30m, null, null));
    }

    [Fact]
    public void Conta_SemKmOuSemConsumoEPreco_NaoTemConta()
    {
        Assert.Null(ServicoDeslocamento.Conta(null, 10, 6, 0.3m, 12, 30));
        Assert.Null(ServicoDeslocamento.Conta(90, null, 6, null, 12, 30));
        Assert.Null(ServicoDeslocamento.Conta(90, 10, null, null, null, null));
    }

    [Fact]
    public void Montar_SoODiaEOValor_BastaENadaTrava()
    {
        var (viagem, erros) = ServicoDeslocamento.Montar(new FormularioViagem(Hoje, "200"), Hoje, T);

        Assert.Empty(erros);
        Assert.Equal(200m, viagem!.Valor);
        Assert.Equal(new Viagem(ValorDeclarado: true), viagem.Viagem);
    }

    [Fact]
    public void Montar_SemValor_UsaAConta_EComValor_OValorDitoVale()
    {
        var formulario = new FormularioViagem(Hoje, null, MeioDaViagem.Carro, Trajeto: Bonfim, Consumo: "10", PrecoLitro: "6", Pedagio: "12");
        var (pelaConta, _) = ServicoDeslocamento.Montar(formulario, Hoje, T);
        Assert.Equal(66m, pelaConta!.Valor);
        Assert.Equal((90m, 66m, false, 7L, "Senhor do Bonfim"), (pelaConta.Viagem.Km, pelaConta.Viagem.CustoCalculado, pelaConta.Viagem.ValorDeclarado,
            pelaConta.Viagem.TrajetoId, pelaConta.Viagem.Origem));

        // "Botei 200 de combustível": o recibo vale no lugar da conta, que fica guardada
        var (recibo, _) = ServicoDeslocamento.Montar(formulario with { Valor = "200" }, Hoje, T);
        Assert.Equal(200m, recibo!.Valor);
        Assert.Equal((66m, true), (recibo.Viagem.CustoCalculado, recibo.Viagem.ValorDeclarado));
        // O mesmo valor da conta não é "declarado"
        Assert.False(ServicoDeslocamento.Montar(formulario with { Valor = "66" }, Hoje, T).Viagem!.Viagem.ValorDeclarado);
    }

    [Fact]
    public void Montar_KmDigitadosValemPorCimaDoCaminho_ESoIda()
    {
        var (viagem, _) = ServicoDeslocamento.Montar(new FormularioViagem(Hoje, null, Trajeto: Bonfim, KmIda: "60", SoIda: true, Consumo: "12", PrecoLitro: "6"),
            Hoje, T);

        Assert.Equal((60m, true, 30m), (viagem!.Viagem.Km, viagem.Viagem.SoIda, viagem.Valor));
    }

    [Fact]
    public void Montar_VeiculoDaFazenda_DaOConsumoEOCombustivel()
    {
        var (viagem, _) = ServicoDeslocamento.Montar(new FormularioViagem(Hoje, null, null, Hilux, Origem: "Jacobina", KmIda: "45", PrecoLitro: "6"), Hoje, T);

        Assert.Equal((MeioDaViagem.VeiculoFazenda, 3L, "Caminhonete", 9m, Combustivel.Diesel), (viagem!.Viagem.Meio, viagem.Viagem.EquipamentoId,
            viagem.Viagem.EquipamentoNome, viagem.Viagem.ConsumoKmL, viagem.Viagem.Combustivel));
        Assert.Equal(60m, viagem.Valor);
        // De carro, o equipamento escolhido antes não entra
        var (deCarro, _) = ServicoDeslocamento.Montar(new FormularioViagem(Hoje, "50", MeioDaViagem.Carro, Hilux), Hoje, T);
        Assert.Equal((MeioDaViagem.Carro, (long?)null, (decimal?)null), (deCarro!.Viagem.Meio, deCarro.Viagem.EquipamentoId, deCarro.Viagem.ConsumoKmL));
    }

    [Fact]
    public void Montar_ErrosPorCampo()
    {
        var (nada, erros) = ServicoDeslocamento.Montar(new FormularioViagem(Hoje.AddDays(1), null, KmIda: "-3", PrecoLitro: "abc", Pedagio: "999999",
            Descricao: new string('x', 61), Origem: "x"), Hoje, T);

        Assert.Null(nada);
        Assert.Equal(["Data", "Descricao", "KmIda", "Origem", "Pedagio", "PrecoLitro", "Valor"], erros.Keys.Order());
        Assert.Equal(T.ErroValor, erros["Valor"]);
        Assert.Equal(["Data", "Valor"], ServicoDeslocamento.Montar(new FormularioViagem(null, "0"), Hoje, T).Erros.Keys.Order());
    }

    [Fact]
    public void Sugestao_DaUltimaViagemDoMesmoJeito()
    {
        Despesa[] idas =
        [
            Ida(1, new(2026, 10, 1), 100, new Viagem(MeioDaViagem.Carro, ConsumoKmL: 10, Combustivel: Combustivel.Gasolina, PrecoLitro: 5.9m)),
            Ida(2, new(2026, 11, 1), 40, new Viagem(MeioDaViagem.Moto, ConsumoKmL: 35, Combustivel: Combustivel.Gasolina, PrecoLitro: 6.3m)),
            Ida(3, new(2026, 11, 5), 120, new Viagem(MeioDaViagem.VeiculoFazenda, Hilux.Id, ConsumoKmL: 8, Combustivel: Combustivel.Diesel, PrecoLitro: 6.1m)),
        ];

        // Carro: o consumo do carro; o preço da última gasolina (a da moto, mais nova)
        Assert.Equal(new SugestaoViagem(10, Combustivel.Gasolina, 6.3m), ServicoDeslocamento.Sugestao(idas, MeioDaViagem.Carro, null));
        Assert.Equal(new SugestaoViagem(8, Combustivel.Diesel, 6.1m), ServicoDeslocamento.Sugestao(idas, MeioDaViagem.VeiculoFazenda, Hilux));
        // Sem viagem daquele jeito: o do equipamento; sem nada, o preço da última viagem
        var trator = new Equipamento(9, "Trator", TipoEquipamento.Trator, Combustivel.Diesel, 4, true);
        Assert.Equal(new SugestaoViagem(4, Combustivel.Diesel, 6.1m), ServicoDeslocamento.Sugestao(idas, MeioDaViagem.VeiculoFazenda, trator));
        Assert.Equal(new SugestaoViagem(null, null, null), ServicoDeslocamento.Sugestao([], MeioDaViagem.Outro, null));
    }

    [Fact]
    public void Relatorio_IdasSomamAParte_ComOsKm_ForaDasDespesasEDosLotes()
    {
        var garrotes = Guid.NewGuid();
        Despesa[] despesas =
        [
            new(1, CategoriaDespesa.Medicamentos, "Vacina", 350, new(2026, 11, 5), garrotes, "Garrotes"),
            Ida(2, new(2026, 11, 3), 120, new Viagem(Km: 90)),
            Ida(3, new(2026, 11, 10), 200, new Viagem(Km: 90, ValorDeclarado: true)),
            Ida(4, new(2026, 10, 2), 80),
        ];

        var r = RelatorioFinanceiro.Montar(2026, [], despesas, [], Hoje);

        var novembro = r.Meses[^1];
        Assert.Equal((350m, 320m, 180m, 670m), (novembro.Despesas, novembro.Deslocamento, novembro.Km, novembro.Total));
        Assert.Equal((400m, 180m, 750m), (r.Deslocamento, r.Km, r.Total));
        Assert.Equal(r.Meses.Sum(m => m.Fixos + m.Despesas + m.Racao + m.Deslocamento), r.Total);
        Assert.Contains(new GastoPorTipo(RelatorioFinanceiro.GrupoDeslocamento, "Deslocamento / visitas (180 km)", 400), r.PorTipo);
        Assert.DoesNotContain(r.PorTipo, t => t.Grupo == RelatorioFinanceiro.GrupoDespesas && t.Tipo == "Ida à fazenda");
        Assert.Equal([new GastoDoLote(garrotes, "Garrotes", 350)], r.PorLote);
    }

    [Fact]
    public void DoMes_IdasEntramNaParteDeCadaLote_EMesSemLoteFicaSoNosTotais()
    {
        var vaqueiro = new CustoFixo(1, CategoriaCusto.MaoDeObra, "Vaqueiro", 1800m, new DateOnly(2026, 1, 1), true, null);
        var garrotes = new LoteNoCusto(Guid.NewGuid(), "Garrotes", 40, 450m);
        var vacas = new LoteNoCusto(Guid.NewGuid(), "Vacas", 20, 450m);
        Despesa[] idas = [Ida(1, new(2026, 11, 3), 400), Ida(2, new(2026, 11, 20), 200), Ida(3, new(2026, 10, 1), 999),
            new(4, CategoriaDespesa.Outros, null, 5000, new(2026, 11, 2), null, null)];
        var novembro = new DateOnly(2026, 11, 1);

        var mes = Custos.DoMes([vaqueiro], [garrotes, vacas], novembro, idas);

        // 1.800 do vaqueiro + 600 das idas = 2.400; os garrotes têm 2/3 da UA
        Assert.Equal((1800m, 600m, 2400m), (mes.Total, mes.Deslocamento, mes.ParaDividir));
        Assert.Equal([1600m, 800m], mes.Lotes.Select(l => l.Valor));
        Assert.Equal(mes.ParaDividir, mes.Lotes.Sum(l => l.Valor));
        // Sem lote com peso: ninguém recebe a parte; as idas continuam nos totais
        var semLote = Custos.DoMes([vaqueiro], [], novembro, idas);
        Assert.Empty(semLote.Lotes);
        Assert.Equal(600m, semLote.Deslocamento);
        // Sem as idas, como antes
        Assert.Equal([1200m, 600m], Custos.DoMes([vaqueiro], [garrotes, vacas], novembro).Lotes.Select(l => l.Valor));
    }

    [Fact]
    public void FixoPorArroba_SomaAsIdasDoPeriodo()
    {
        var vaqueiro = new CustoFixo(1, CategoriaCusto.MaoDeObra, "Vaqueiro", 1800m, new DateOnly(2026, 1, 1), true, null);
        var garrotes = new LoteNoCusto(Guid.NewGuid(), "Garrotes", 40, 450m);
        var vacas = new LoteNoCusto(Guid.NewGuid(), "Vacas", 20, 450m);
        var setembro = new GanhoNoPeriodo(new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1), 300m, 315m);
        // Setembro: 1.800 + 900 das idas = 2.700; 2/3 = 1.800; por animal 45; 0,5 arroba ganha: R$ 90,00 por arroba
        Despesa[] idas = [Ida(1, new(2026, 9, 10), 900), Ida(2, new(2026, 10, 10), 5000)];

        Assert.Equal(90m, Custos.FixoPorArroba([vaqueiro], garrotes, [garrotes, vacas], setembro, idas));
        Assert.Equal(60m, Custos.FixoPorArroba([vaqueiro], garrotes, [garrotes, vacas], setembro));
        // Sem custo fixo, só com as idas, também tem conta
        Assert.Equal(30m, Custos.FixoPorArroba([], garrotes, [garrotes, vacas], setembro, idas));
        Assert.Equal("Com os custos fixos e as idas à fazenda, a arroba custou R$ 190,00 (R$ 90,00 dos custos fixos e das idas).",
            Custos.FraseArroba(90m, 100m, comDeslocamento: true));
    }

    [Fact]
    public void Resumo_EORastro_EmPalavras()
    {
        Assert.Equal("Senhor do Bonfim · 90 km · carro", ServicoDeslocamento.Resumo(new Viagem(MeioDaViagem.Carro, Origem: "Senhor do Bonfim", Km: 90)));
        Assert.Equal("45 km (só ida) · Caminhonete", ServicoDeslocamento.Resumo(new Viagem(MeioDaViagem.VeiculoFazenda, 3, "Caminhonete", Km: 45, SoIda: true)));
        var alteracao = new Alteracao(1, RegistroAlterado.Despesa, 5, OperacaoAlteracao.Corrigiu,
            """{"valor": 120, "km": 90, "preco_litro": 6, "meio": "carro"}""", """{"valor": 140, "km": 110, "preco_litro": 6, "meio": "veiculo_fazenda"}""",
            "Ana", DateTimeOffset.UnixEpoch);
        Assert.Equal(["Valor: R$ 120,00 → R$ 140,00", "Como foi: Carro → Veículo da fazenda", "Km: 90 km → 110 km"],
            ServicoAlteracoes.Mudancas(alteracao, Hoje).Select(m => $"{m.Campo}: {m.Antes} → {m.Depois}"));
    }
}

/// <summary>A ida à fazenda no banco: a "foto" da viagem, a fazenda certa e as regras dos lançamentos.</summary>
public sealed class DeslocamentoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioDespesas Despesas => new(banco.Fabrica);
    private RepositorioDeslocamento Deslocamento => new(banco.Fabrica);
    private static readonly DateOnly Dia = new(2026, 11, 3);

    private async Task<(Guid Usuario, Guid Fazenda)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        return (usuario, fazenda);
    }

    private static ViagemPronta Pronta(decimal valor, Viagem viagem, string? motivo = null) => new(valor, viagem, motivo);

    [FatoComBanco]
    public async Task Viagem_GuardaAFoto_EMudarOCaminhoEOEquipamentoDepoisNaoMuda()
    {
        var (usuario, fazenda) = await CriarAsync();
        var caminho = await Deslocamento.SalvarTrajetoAsync(fazenda, "Senhor do Bonfim", 45, usuario);
        var hilux = (await Deslocamento.CadastrarEquipamentoAsync(fazenda, "Caminhonete", TipoEquipamento.Caminhonete, Combustivel.Diesel, 9, usuario))!.Value;
        var viagem = new Viagem(MeioDaViagem.VeiculoFazenda, hilux, null, caminho.Id, caminho.Origem, 90, false, 9, Combustivel.Diesel, 6.30m, 0.2m, 12,
            30, 123, true);
        Assert.True(await Despesas.LancarViagemAsync(fazenda, Pronta(150, viagem, "Levar ração"), Dia, usuario, Guid.NewGuid()));

        // Depois: o caminho e o equipamento mudam
        Assert.True(await Deslocamento.CorrigirTrajetoAsync(fazenda, caminho.Id, "Bonfim", 60, usuario));
        Assert.True(await Deslocamento.CorrigirEquipamentoAsync(fazenda, hilux, "Hilux", TipoEquipamento.Caminhonete, Combustivel.Diesel, 12, usuario));

        var lancada = Assert.Single(await Despesas.ValendoAsync(fazenda));
        Assert.Equal((CategoriaDespesa.Deslocamento, 150m, "Levar ração"), (lancada.Categoria, lancada.Valor, lancada.Descricao));
        // A foto: os km, o consumo e o nome do caminho como foram; o nome do equipamento vem do cadastro de hoje
        Assert.Equal(viagem with { EquipamentoNome = "Hilux" }, lancada.Viagem);
    }

    [FatoComBanco]
    public async Task Viagem_MesmoEnvioGravaUmaVez_CorrigeComRastro_EExcluiSemApagar()
    {
        var (usuario, fazenda) = await CriarAsync();
        var envio = Guid.NewGuid();
        Assert.True(await Despesas.LancarViagemAsync(fazenda, Pronta(80, new Viagem(Km: 90)), Dia, usuario, envio));
        Assert.False(await Despesas.LancarViagemAsync(fazenda, Pronta(80, new Viagem(Km: 90)), Dia, usuario, envio));
        var id = Assert.Single(await Despesas.ValendoAsync(fazenda)).Id;

        Assert.Equal(ResultadoCorrecao.Corrigido,
            await Despesas.CorrigirViagemAsync(fazenda, id, Pronta(100, new Viagem(MeioDaViagem.Moto, Km: 110)), Dia, usuario, null));
        var alteracao = Assert.Single(await new RepositorioAlteracoes(banco.Fabrica).ListarAsync(fazenda, [RegistroAlterado.Despesa], id));
        Assert.Equal(["Valor", "Como foi", "Km"], ServicoAlteracoes.Mudancas(alteracao, Dia).Select(m => m.Campo));

        Assert.True(await Despesas.ExcluirAsync(fazenda, id, usuario));
        Assert.Empty(await Despesas.ValendoAsync(fazenda));
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM despesa WHERE id = @id", new { id }));
    }

    [FatoComBanco]
    public async Task OutraFazenda_NaoVeNemCorrige_ENaoUsaOCaminhoNemOEquipamento()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (outroUsuario, outra) = await CriarAsync();
        var caminho = await Deslocamento.SalvarTrajetoAsync(fazenda, "Jacobina", 30, usuario);
        var trator = (await Deslocamento.CadastrarEquipamentoAsync(fazenda, "Trator", TipoEquipamento.Trator, Combustivel.Diesel, null, usuario))!.Value;
        Assert.True(await Despesas.LancarViagemAsync(fazenda, Pronta(60, new Viagem(TrajetoId: caminho.Id, Km: 60)), Dia, usuario, Guid.NewGuid()));
        var id = Assert.Single(await Despesas.ValendoAsync(fazenda)).Id;

        Assert.Null(await Despesas.ObterAsync(outra, id));
        Assert.Equal(ResultadoCorrecao.NaoEncontrado, await Despesas.CorrigirViagemAsync(outra, id, Pronta(1, new Viagem()), Dia, outroUsuario, null));
        Assert.False(await Despesas.ExcluirAsync(outra, id, outroUsuario));
        Assert.Empty(await Deslocamento.TrajetosAsync(outra));
        Assert.Empty(await Deslocamento.EquipamentosAsync(outra));
        Assert.False(await Deslocamento.CorrigirTrajetoAsync(outra, caminho.Id, "Meu", 1, outroUsuario));
        Assert.False(await Deslocamento.EquipamentoNaListaAsync(outra, trator, false, outroUsuario));
        // O banco recusa ligar a viagem ao caminho ou ao equipamento de outra fazenda
        var erro = await Assert.ThrowsAsync<PostgresException>(() =>
            Despesas.LancarViagemAsync(outra, Pronta(10, new Viagem(TrajetoId: caminho.Id)), Dia, outroUsuario, null));
        Assert.Equal(PostgresErrorCodes.CheckViolation, erro.SqlState);
        erro = await Assert.ThrowsAsync<PostgresException>(() => Despesas.LancarViagemAsync(outra,
            Pronta(10, new Viagem(MeioDaViagem.VeiculoFazenda, trator)), Dia, outroUsuario, null));
        Assert.Equal(PostgresErrorCodes.CheckViolation, erro.SqlState);
    }

    [FatoComBanco]
    public async Task Banco_CamposDaViagemSoNoDeslocamento_EDespesasAntigasNaoMudam()
    {
        var (usuario, fazenda) = await CriarAsync();
        Assert.True(await Despesas.LancarAsync(fazenda, CategoriaDespesa.Medicamentos, "Vacina", 350, Dia, null, usuario));
        var antiga = Assert.Single(await Despesas.ValendoAsync(fazenda));
        Assert.Null(antiga.Viagem);

        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "INSERT INTO despesa (fazenda_id, categoria, valor, data, usuario_id, km) VALUES (@fazenda, 'outros', 10, @Dia, @usuario, 50)",
            new { fazenda, Dia, usuario }));
        // Equipamento só com "veículo da fazenda"; números inválidos recusados
        var trator = (await Deslocamento.CadastrarEquipamentoAsync(fazenda, "Trator", TipoEquipamento.Trator, null, null, usuario))!.Value;
        await Assert.ThrowsAsync<PostgresException>(() => Despesas.LancarViagemAsync(fazenda, Pronta(10, new Viagem(MeioDaViagem.Carro, trator)), Dia, usuario, null));
        await Assert.ThrowsAsync<PostgresException>(() => Despesas.LancarViagemAsync(fazenda, Pronta(10, new Viagem(Km: -5)), Dia, usuario, null));
    }

    [FatoComBanco]
    public async Task Equipamento_NomeRepetidoNaLista_TiraEVolta_NaoApaga()
    {
        var (usuario, fazenda) = await CriarAsync();
        var trator = (await Deslocamento.CadastrarEquipamentoAsync(fazenda, "Trator 1", TipoEquipamento.Trator, Combustivel.Diesel, null, usuario))!.Value;
        Assert.Null(await Deslocamento.CadastrarEquipamentoAsync(fazenda, " trator 1 ", TipoEquipamento.Trator, null, null, usuario));

        Assert.True(await Deslocamento.EquipamentoNaListaAsync(fazenda, trator, false, usuario));
        // Fora da lista, o nome fica livre; voltar o antigo com o nome tomado é recusado
        var novo = await Deslocamento.CadastrarEquipamentoAsync(fazenda, "Trator 1", TipoEquipamento.Trator, null, null, usuario);
        Assert.NotNull(novo);
        Assert.False(await Deslocamento.EquipamentoNaListaAsync(fazenda, trator, true, usuario));
        Assert.Equal([true, false], (await Deslocamento.EquipamentosAsync(fazenda)).Select(e => e.Ativo));

        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM equipamento WHERE id = @trator", new { trator }));
    }

    [FatoComBanco]
    public async Task Caminho_SalvarDeNovoDevolveOMesmo_SemMudarOsKm()
    {
        var (usuario, fazenda) = await CriarAsync();
        var primeiro = await Deslocamento.SalvarTrajetoAsync(fazenda, "Senhor do Bonfim", 45, usuario);
        var deNovo = await Deslocamento.SalvarTrajetoAsync(fazenda, "senhor do bonfim", 99, usuario);

        Assert.Equal(primeiro, deNovo);
        Assert.Equal(45m, Assert.Single(await Deslocamento.TrajetosAsync(fazenda)).KmIda);
        Assert.True(await Deslocamento.TrajetoNaListaAsync(fazenda, primeiro.Id, false, usuario));
        Assert.False(Assert.Single(await Deslocamento.TrajetosAsync(fazenda)).Ativo);
    }
}
