using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Manutenção: problema em aberto até o reparo, revisão vencida, pontos de atenção e custo no relatório.</summary>
public sealed class ManutencaoTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);
    private static readonly Estrutura Bomba = new(1, TipoEstrutura.Bomba, "Bomba do poço", null, null, null, null);
    private static readonly Estrutura Porteira = new(2, TipoEstrutura.Porteira, "Porteira do curral", null, null, null, null);

    private static Ocorrencia O(long id, long estrutura, TipoOcorrencia tipo, int dia, DateOnly? proxima = null, decimal? custo = null) =>
        new(id, estrutura, tipo, new DateOnly(2026, 11, dia), $"o{id}", custo, proxima, false);

    [Fact]
    public void Colchete_TemNomeENaoEhEstruturaDeAgua()
    {
        Assert.Equal("Colchete", TipoEstrutura.Colchete.Nome());
        Assert.Equal("colchete", TipoEstrutura.Colchete.Banco());
        Assert.False(TipoEstrutura.Colchete.DaAgua());
        Assert.False(TipoEstrutura.Colchete.FonteDeAgua());
    }

    [Fact]
    public void Situacao_ReparoFechaOsProblemasDeAntes()
    {
        var s = ServicoManutencao.Situacao([Bomba], [O(1, 1, TipoOcorrencia.Problema, 2), O(2, 1, TipoOcorrencia.Reparo, 5), O(3, 1, TipoOcorrencia.Problema, 10)], Hoje)[0];
        Assert.Equal([3L], s.ProblemasAbertos.Select(p => p.Id));
        // Reparo no mesmo dia, lançado depois, fecha o problema
        s = ServicoManutencao.Situacao([Bomba], [O(1, 1, TipoOcorrencia.Problema, 10), O(2, 1, TipoOcorrencia.Reparo, 10)], Hoje)[0];
        Assert.True(s.EmOrdem);
    }

    [Fact]
    public void Situacao_RevisaoVencidaSoSeNadaFoiLancadoDesdeAData()
    {
        var marcada = new DateOnly(2026, 11, 10);
        Assert.True(ServicoManutencao.Situacao([Porteira], [O(1, 2, TipoOcorrencia.Revisao, 1, marcada)], Hoje)[0].RevisaoVencida);
        Assert.False(ServicoManutencao.Situacao([Porteira], [O(1, 2, TipoOcorrencia.Revisao, 1, marcada), O(2, 2, TipoOcorrencia.Revisao, 12)], Hoje)[0].RevisaoVencida);
        Assert.False(ServicoManutencao.Situacao([Porteira], [O(1, 2, TipoOcorrencia.Revisao, 1, new DateOnly(2026, 12, 1))], Hoje)[0].RevisaoVencida);
    }

    [Fact]
    public void Pontos_ProblemaNaAguaEhMaisUrgente_EOrdenaPrimeiroOQuePedeAtencao()
    {
        var situacoes = ServicoManutencao.Situacao([Porteira, Bomba], [O(1, 1, TipoOcorrencia.Problema, 15), O(2, 2, TipoOcorrencia.Problema, 16)], Hoje);
        var pontos = new ServicoManutencao().Pontos(situacoes, Hoje);
        Assert.Equal([("Bomba do poço", 3), ("Porteira do curral", 2)], pontos.Select(p => (p.Onde, p.Gravidade)).OrderByDescending(p => p.Item2));
        Assert.All(pontos, p => Assert.Equal(RecursoAtencao.Manutencao, p.Recurso));
    }

    [Fact]
    public void Validacao_EDespesas()
    {
        Assert.Equal(["Nome", "Tipo"], ServicoManutencao.ValidarEstrutura(null, " ", null, null).Keys.Order());
        Assert.Contains("Ponto", ServicoManutencao.ValidarEstrutura(TipoEstrutura.Cocho, "Cocho", -10.1, null).Keys);
        Assert.Equal(["Data", "Descricao", "ProximaRevisao"],
            ServicoManutencao.ValidarOcorrencia(TipoOcorrencia.Reparo, "", null, Hoje.AddDays(1), Hoje, Hoje).Keys.Order());
        var despesas = ServicoManutencao.ComoDespesas([O(1, 1, TipoOcorrencia.Reparo, 5, custo: 120), O(2, 1, TipoOcorrencia.Problema, 4)], [Bomba]).ToList();
        var d = Assert.Single(despesas);
        Assert.Equal((CategoriaDespesa.Manutencao, 120m, (Guid?)null), (d.Categoria, d.Valor, d.LoteId));
        Assert.StartsWith("Bomba do poço", d.Descricao);
    }

    [Fact]
    public void Medicao_SemNivelNaoValidaNada_ComNivelExigeDiaEMetodo()
    {
        Assert.Empty(ServicoManutencao.ValidarMedicao(null, null, null, Hoje));
        Assert.Empty(ServicoManutencao.ValidarMedicao(50, Hoje, MetodoMedicao.Olhado, Hoje));
        Assert.Empty(ServicoManutencao.ValidarMedicao(0, Hoje.AddDays(-ServicoManutencao.DiasMaximosMedicao), MetodoMedicao.Regua, Hoje));
        Assert.Equal(["DataNivel", "Metodo", "Nivel"], ServicoManutencao.ValidarMedicao(33, null, null, Hoje).Keys.Order());
        Assert.Contains("DataNivel", ServicoManutencao.ValidarMedicao(50, Hoje.AddDays(1), MetodoMedicao.Olhado, Hoje).Keys);
        Assert.Contains("DataNivel", ServicoManutencao.ValidarMedicao(50, Hoje.AddDays(-ServicoManutencao.DiasMaximosMedicao - 1), MetodoMedicao.Olhado, Hoje).Keys);
        Assert.Equal(("Pela metade", "Vazia", "33%"), (ServicoManutencao.NomeDoNivel(50), ServicoManutencao.NomeDoNivel(0), ServicoManutencao.NomeDoNivel(33)));
    }

    // ----------------------------------------------------------------------------- carro-pipa

    private static readonly Estrutura Cisterna = new(3, TipoEstrutura.Cisterna, "Cisterna da casa", null, null, null, null, CapacidadeLitros: 16000);

    [Fact]
    public void CarroPipa_LitrosComoDigitou_NaoMaisQueCabe_ValorENivelOpcionais()
    {
        var regras = new ServicoManutencao();
        var (erros, litros, valor) = regras.ValidarCarroPipa(Cisterna, Hoje, "16.000", "350,50", 100, Hoje);
        Assert.Empty(erros);
        Assert.Equal((16000, 350.50m), (litros, valor!.Value));
        // Sem valor e sem nível: vale
        Assert.Empty(regras.ValidarCarroPipa(Cisterna, Hoje, "8000", " ", null, Hoje).Erros);
        // Sem dia, litros que não cabem, valor que não é número, nível fora da escala
        Assert.Equal(["Data", "Litros", "Nivel", "Valor"], regras.ValidarCarroPipa(Cisterna, null, "20000", "abc", 33, Hoje).Erros.Keys.Order());
        Assert.Contains("16.000", regras.ValidarCarroPipa(Cisterna, Hoje, "20000", null, null, Hoje).Erros["Litros"], StringComparison.Ordinal);
        // Sem saber quanto cabe, só o limite de sempre
        Assert.Empty(regras.ValidarCarroPipa(Cisterna with { CapacidadeLitros = null }, Hoje, "20000", null, null, Hoje).Erros);
        Assert.Contains("Litros", regras.ValidarCarroPipa(Cisterna, Hoje, "50", null, null, Hoje).Erros.Keys);
        Assert.Contains("Litros", regras.ValidarCarroPipa(Cisterna, Hoje, "1500,5", null, null, Hoje).Erros.Keys);
        Assert.Contains("Data", regras.ValidarCarroPipa(Cisterna, Hoje.AddDays(1), "8000", null, null, Hoje).Erros.Keys);
        // Carro-pipa antigo vale; o nível de depois, só dos últimos dias (como a medição)
        Assert.Empty(regras.ValidarCarroPipa(Cisterna, Hoje.AddDays(-200), "8000", null, null, Hoje).Erros);
        Assert.Equal(["Nivel"], regras.ValidarCarroPipa(Cisterna, Hoje.AddDays(-200), "8000", null, 100, Hoje).Erros.Keys);
    }

    [Fact]
    public void CarroPipa_ResumoDos30Dias_EGastoNoRelatorioComoOutros()
    {
        var regras = new ServicoManutencao();
        CarroPipa[] pipas =
        [
            new(1, 3, Hoje, 16000, 350m, "Cássio"),
            new(2, 3, Hoje.AddDays(-10), 8000, null, "Cássio"),
            new(3, 3, Hoje.AddDays(-40), 16000, 300m, "Cássio"),
        ];
        Assert.Equal("Nos últimos 30 dias vieram 2 carros-pipa, com 24.000 litros. Gasto: R$ 350,00.", regras.ResumoDosCarrosPipa(pipas, Hoje, veDinheiro: true));
        Assert.Equal("Nos últimos 30 dias vieram 2 carros-pipa, com 24.000 litros.", regras.ResumoDosCarrosPipa(pipas, Hoje, veDinheiro: false));
        Assert.Equal("Nos últimos 30 dias veio 1 carro-pipa, com 8.000 litros.", regras.ResumoDosCarrosPipa(pipas[1..], Hoje, veDinheiro: true));
        Assert.Null(regras.ResumoDosCarrosPipa(pipas[2..], Hoje, veDinheiro: true));

        var despesas = regras.ComoDespesas(pipas, [Cisterna]).ToList();
        Assert.Equal([350m, 300m], despesas.Select(d => d.Valor));
        Assert.All(despesas, d => Assert.Equal(CategoriaDespesa.Outros, d.Categoria));
        Assert.Equal("Carro-pipa: 16.000 litros em Cisterna da casa", despesas[0].Descricao);
        // Número abaixo dos da manutenção: não se confunde com o custo de um conserto
        Assert.True(despesas[0].Id < -2_000_000_000L);
    }

    // ----------------------------------------------------------------------------- quantidade e medidas (etapa 1)

    private static readonly ServicoManutencao Regras = new();

    private static Estrutura E(long id, TipoEstrutura tipo, MedidasEstrutura? medidas = null, Guid? area = null, string nome = "x") =>
        new(id, tipo, nome, area, null, null, null, Medidas: medidas);

    [Fact]
    public void Tipos_QuemSeContaQuemSeMede()
    {
        Assert.Equal([TipoEstrutura.Porteira, TipoEstrutura.Colchete, TipoEstrutura.Bebedouro, TipoEstrutura.Cocho, TipoEstrutura.Outro],
            Enum.GetValues<TipoEstrutura>().Where(t => t.SeConta()));
        // Bomba, poço, cisterna, caixa d'água e água encanada: um por cadastro (nível e conserto de cada um); cerca em metros
        Assert.All([TipoEstrutura.Bomba, TipoEstrutura.Poco, TipoEstrutura.Cisterna, TipoEstrutura.CaixaDagua, TipoEstrutura.AguaEncanada],
            t => Assert.False(t.TemMedidas()));
        Assert.True(TipoEstrutura.Cerca.TemMedidas() && TipoEstrutura.Cerca.MedeExtensao() && !TipoEstrutura.Cerca.SeConta());
        Assert.Equal(["1 cocho", "12 cochos", "1 unidade", "2 unidades", "1.200 porteiras"],
            [TipoEstrutura.Cocho.Quantos(1), TipoEstrutura.Cocho.Quantos(12), TipoEstrutura.Outro.Quantos(1), TipoEstrutura.Outro.Quantos(2),
             TipoEstrutura.Porteira.Quantos(1200)]);
    }

    [Fact]
    public void ValidarMedidas_EmBrancoValeUma_ESoOQueEhDoTipo()
    {
        var (erros, m) = Regras.ValidarMedidas(TipoEstrutura.Cocho, "", "", "", "");
        Assert.Empty(erros);
        Assert.Equal(MedidasEstrutura.Uma, m);
        (erros, m) = Regras.ValidarMedidas(TipoEstrutura.Cocho, "34", "0,85", "500", "800");
        Assert.Empty(erros);
        // Litros e metros de cerca não são do cocho: ficam de fora
        Assert.Equal(new MedidasEstrutura(34, 0.85m), m);
        (_, m) = Regras.ValidarMedidas(TipoEstrutura.Bebedouro, "3", "2", "1.500", "");
        Assert.Equal(new MedidasEstrutura(3, null, 1500), m);
        (_, m) = Regras.ValidarMedidas(TipoEstrutura.Cerca, "5", "", "", "1.200");
        Assert.Equal(new MedidasEstrutura(1, null, null, 1200), m);
        // A bomba não se conta: a quantidade mandada é ignorada
        (_, m) = Regras.ValidarMedidas(TipoEstrutura.Bomba, "4", "", "", "");
        Assert.Equal(1, m.Quantidade);
    }

    [Theory]
    [InlineData("0", "", "", "Quantidade")]
    [InlineData("2,5", "", "", "Quantidade")]
    [InlineData("10000", "", "", "Quantidade")]
    [InlineData("doze", "", "", "Quantidade")]
    [InlineData("12", "0,1", "", "Comprimento")]
    [InlineData("12", "85", "", "Comprimento")]
    [InlineData("12", "0,855", "", "Comprimento")]
    public void ValidarMedidas_Cocho_RecusaComMensagemNoCampo(string quantidade, string comprimento, string litros, string campo)
    {
        var (erros, _) = Regras.ValidarMedidas(TipoEstrutura.Cocho, quantidade, comprimento, litros, "");
        Assert.Equal([campo], erros.Keys);
        Assert.False(string.IsNullOrWhiteSpace(erros[campo]));
    }

    [Fact]
    public void ValidarMedidas_BebedouroECerca_Recusam()
    {
        Assert.Equal(["Litros"], Regras.ValidarMedidas(TipoEstrutura.Bebedouro, "2", "", "5", "").Erros.Keys);
        Assert.Equal(["Extensao"], Regras.ValidarMedidas(TipoEstrutura.Cerca, "", "", "", "800,5").Erros.Keys);
        Assert.Empty(Regras.ValidarMedidas(null, "x", "x", "x", "x").Erros);
    }

    [Fact]
    public void Medida_EmPalavras_PorTipo()
    {
        Assert.Equal("12 cochos de 0,85 m (10,2 m de cocho)", Regras.Medida(E(1, TipoEstrutura.Cocho, new(12, 0.85m))));
        Assert.Equal("12 cochos", Regras.Medida(E(1, TipoEstrutura.Cocho, new(12))));
        Assert.Equal("6 m de cocho", Regras.Medida(E(1, TipoEstrutura.Cocho, new(1, 6m))));
        Assert.Null(Regras.Medida(E(1, TipoEstrutura.Cocho)));
        Assert.Equal("3 bebedouros de 500 litros", Regras.Medida(E(1, TipoEstrutura.Bebedouro, new(3, null, 500))));
        Assert.Equal("1.000 litros", Regras.Medida(E(1, TipoEstrutura.Bebedouro, new(1, null, 1000))));
        Assert.Equal("1.200 m de cerca", Regras.Medida(E(1, TipoEstrutura.Cerca, new(1, null, null, 1200))));
        Assert.Null(Regras.Medida(E(1, TipoEstrutura.Cerca)));
        Assert.Equal("4 porteiras", Regras.Medida(E(1, TipoEstrutura.Porteira, new(4))));
        Assert.Null(Regras.Medida(E(1, TipoEstrutura.Bomba)));
    }

    [Fact]
    public void Totais_PorTipo_PastosEMetrosSoComTodasAsMedidas()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var totais = ServicoManutencao.Totais([
            E(1, TipoEstrutura.Cocho, new(12, 0.85m), a), E(2, TipoEstrutura.Cocho, new(22, 0.85m), b), E(3, TipoEstrutura.Bomba),
            E(4, TipoEstrutura.Cerca, new(1, null, null, 800), a), E(5, TipoEstrutura.Cerca, null, b),
            E(6, TipoEstrutura.Bebedouro, new(2, null, 500)), E(7, TipoEstrutura.Bebedouro, new(1, null, 1000))]);
        Assert.Equal([TipoEstrutura.Cerca, TipoEstrutura.Bebedouro, TipoEstrutura.Bomba, TipoEstrutura.Cocho], totais.Select(t => t.Tipo));
        var cocho = totais.Single(t => t.Tipo == TipoEstrutura.Cocho);
        Assert.Equal((34, 2, 28.9m), (cocho.Quantidade, cocho.Pastos, cocho.Metros));
        Assert.Equal("34 cochos em 2 pastos · 28,9 m de cocho", Regras.Total(cocho));
        // Uma cerca sem os metros: o total de metros não aparece (ficaria menor do que é)
        Assert.Equal("2 cercas em 2 pastos", Regras.Total(totais.Single(t => t.Tipo == TipoEstrutura.Cerca)));
        Assert.Equal("3 bebedouros · 2.000 litros", Regras.Total(totais.Single(t => t.Tipo == TipoEstrutura.Bebedouro)));
        Assert.Equal("1 bomba", Regras.Total(totais.Single(t => t.Tipo == TipoEstrutura.Bomba)));
    }

    [Fact]
    public void DescricaoDaCompra_ComQuantos_ECabeNaDespesa()
    {
        Assert.Equal("Cochos de tonel (34)", Regras.DescricaoDaCompra(E(1, TipoEstrutura.Cocho, new(34), nome: "Cochos de tonel")));
        Assert.Equal("Bomba do poço", Regras.DescricaoDaCompra(E(1, TipoEstrutura.Bomba, nome: "Bomba do poço")));
        var longa = Regras.DescricaoDaCompra(E(1, TipoEstrutura.Cocho, new(1200), nome: new string('a', 60)));
        Assert.Equal(ServicoCustos.TamanhoMaximoDescricao, longa.Length);
        Assert.EndsWith("(1.200)", longa, StringComparison.Ordinal);
    }

    // ----------------------------------------------------------------------------- etapa 2: cocho no pasto, afetados, mudança

    private static readonly ParametrosConfinamento Padrao = ParametrosConfinamento.Montar([]);

    private static Estrutura Cocho(long id, Guid area, int quantos, decimal? cada, string pasto = "Pasto da Represa") =>
        new(id, TipoEstrutura.Cocho, $"Cochos {id}", area, pasto, null, null, Medidas: new(quantos, cada));

    [Fact]
    public void Uso_OQuePedeMaisCochoManda()
    {
        Assert.Equal(UsoDoCocho.Sal, ServicoManutencao.Uso([]));
        Assert.Equal(UsoDoCocho.Sal, ServicoManutencao.Uso([TipoSuplemento.SalMineral]));
        Assert.Equal(UsoDoCocho.Proteinado, ServicoManutencao.Uso([TipoSuplemento.SalMineral, TipoSuplemento.Proteinado]));
        Assert.Equal(UsoDoCocho.Racao, ServicoManutencao.Uso([TipoSuplemento.Proteinado, TipoSuplemento.Palma]));
        Assert.Equal((5m, 15m, 40m), (ServicoManutencao.CmPorCabeca(UsoDoCocho.Sal, Padrao), ServicoManutencao.CmPorCabeca(UsoDoCocho.Proteinado, Padrao),
            ServicoManutencao.CmPorCabeca(UsoDoCocho.Racao, Padrao)));
    }

    [Fact]
    public void CochoNosPastos_MetrosEmUsoSemOsComProblema_ContraOGadoDeLa()
    {
        var (represa, casa) = (Guid.NewGuid(), Guid.NewGuid());
        // 34 cochos de 0,85 m na represa, 4 com problema em aberto: 30 em uso = 25,5 m
        var problema = new Ocorrencia(1, 1, TipoOcorrencia.Problema, Hoje, "rachados", null, null, false, 4);
        var situacoes = ServicoManutencao.Situacao([Cocho(1, represa, 34, 0.85m), Cocho(2, casa, 10, null, "Pasto da Casa")], [problema], Hoje);
        Assert.Equal((4, 30), (situacoes.Single(x => x.Estrutura.Id == 1).Afetados, situacoes.Single(x => x.Estrutura.Id == 1).EmUso));
        GadoNoCocho[] gado = [new(represa, 40, [TipoSuplemento.Racao]), new(represa, 30, [TipoSuplemento.SalMineral]), new(casa, 20, [])];

        var cochos = ServicoManutencao.CochoNosPastos(situacoes, gado, Padrao);
        Assert.Equal(["Pasto da Casa", "Pasto da Represa"], cochos.Select(c => c.AreaNome));
        var r = cochos.Single(c => c.AreaId == represa);
        // Ração manda (40 cm): 2.550 cm / 40 = 63 cabem; estão 70
        Assert.Equal((70, UsoDoCocho.Racao, 25.5m, 63, true), (r.Animais, r.Uso, r.MetrosEmUso, r.Cabem, r.Falta));
        Assert.Equal("No Pasto da Represa estão 70 animais. Para ração ou volumoso no cocho, os cochos de lá dão para uns 63: faltam cochos para uns 7.",
            Regras.TextoDoCocho(r));
        // Sem o comprimento: sem conta (não diz que falta nem que dá)
        var c = cochos.Single(x => x.AreaId == casa);
        Assert.Equal((1, (int?)null, false), (c.SemMedida, c.Cabem, c.Falta));
        Assert.Contains("1 cadastro", Regras.TextoDoCocho(c), StringComparison.Ordinal);

        var ponto = Assert.Single(Regras.PontosDoCocho(cochos));
        Assert.Equal((represa, "Cocho curto"), (ponto.AreaId, ponto.Rotulo));
    }

    [Fact]
    public void CochoNosPastos_SemGado_EReparoDevolveOsAfetados()
    {
        var area = Guid.NewGuid();
        var problema = new Ocorrencia(1, 1, TipoOcorrencia.Problema, Hoje.AddDays(-3), "rachados", null, null, false, 4);
        var reparo = new Ocorrencia(2, 1, TipoOcorrencia.Reparo, Hoje, "trocados", null, null, false, 4);
        var s = ServicoManutencao.Situacao([Cocho(1, area, 34, 0.85m)], [problema, reparo], Hoje);
        Assert.Equal(34, s[0].EmUso);
        var c = Assert.Single(ServicoManutencao.CochoNosPastos(s, [], Padrao));
        Assert.Equal((0, UsoDoCocho.Sal, 578), (c.Animais, c.Uso, c.Cabem));
        Assert.Equal("Nenhum lote está no Pasto da Represa agora.", Regras.TextoDoCocho(c));
        // Mais afetados que o grupo: nunca passa do grupo
        var demais = new Ocorrencia(3, 1, TipoOcorrencia.Problema, Hoje, "x", null, null, false, 50);
        Assert.Equal(0, ServicoManutencao.Situacao([Cocho(1, area, 34, 0.85m)], [demais], Hoje)[0].EmUso);
    }

    [Fact]
    public void CochoNosPastos_TodosComProblema_NaoDizQueDaParaZero()
    {
        var area = Guid.NewGuid();
        var problema = new Ocorrencia(1, 1, TipoOcorrencia.Problema, Hoje, "rachados", null, null, false, 34);
        var s = ServicoManutencao.Situacao([Cocho(1, area, 34, 0.85m)], [problema], Hoje);
        var c = Assert.Single(ServicoManutencao.CochoNosPastos(s, [new GadoNoCocho(area, 60, [TipoSuplemento.Proteinado])], Padrao));
        Assert.Equal((0, true), (c.Cabem, c.Falta));
        Assert.Equal("No Pasto da Represa estão 60 animais. Para proteinado, os cochos de lá não dão para nenhum agora: faltam cochos para todos.",
            Regras.TextoDoCocho(c));
        Assert.Equal("Os cochos do Pasto da Represa não dão para nenhum animal com proteinado agora; lá estão 60.",
            Assert.Single(Regras.PontosDoCocho([c])).OQueVimos);
    }

    [Fact]
    public void ValidarAfetados_SoNumGrupo_DeUmAteOGrupo()
    {
        var grupo = Cocho(1, Guid.NewGuid(), 34, null);
        Assert.Null(Regras.ValidarAfetados(grupo, "3", out var lido));
        Assert.Equal(3, lido);
        Assert.Null(Regras.ValidarAfetados(grupo, "", out lido));
        Assert.Null(lido);
        Assert.Equal("Informe quantos, de 1 a 34.", Regras.ValidarAfetados(grupo, "35", out _));
        Assert.NotNull(Regras.ValidarAfetados(grupo, "0", out _));
        // Uma só: o campo não vale
        Assert.Null(Regras.ValidarAfetados(Bomba, "3", out lido));
        Assert.Null(lido);
    }

    [Fact]
    public void ValidarMudanca_QuantosDestinoNomeEDia()
    {
        var grupo = Cocho(1, Guid.NewGuid(), 34, null);
        Assert.Empty(Regras.ValidarMudanca(grupo, "12", true, "Cochos", true, Hoje, Hoje, out var q));
        Assert.Equal(12, q);
        Assert.Equal(["Quantos", "Destino", "NomeNovo", "DiaMudanca"],
            Regras.ValidarMudanca(grupo, "40", false, " ", true, Hoje.AddDays(1), Hoje, out _).Keys);
        // Juntar com um grupo de lá: o nome não importa
        Assert.Empty(Regras.ValidarMudanca(grupo, "34", true, null, false, Hoje, Hoje, out _));
        // A bomba vai inteira
        Assert.Empty(Regras.ValidarMudanca(Bomba, "7", true, "Bomba", true, Hoje, Hoje, out q));
        Assert.Equal(1, q);
        Assert.True(TipoEstrutura.Bomba.SeMuda() && !TipoEstrutura.Cerca.SeMuda() && !TipoEstrutura.Cisterna.SeMuda());
    }

    [Fact]
    public void PodeJuntar_MesmoTipoEMesmasMedidas()
    {
        var a = Guid.NewGuid();
        Assert.True(ServicoManutencao.PodeJuntar(Cocho(1, a, 10, 0.85m), Cocho(2, a, 3, 0.85m)));
        Assert.False(ServicoManutencao.PodeJuntar(Cocho(1, a, 10, 0.85m), Cocho(2, a, 3, 6m)));
        Assert.False(ServicoManutencao.PodeJuntar(Cocho(1, a, 10, 0.85m), Cocho(1, a, 10, 0.85m)));
        Assert.False(ServicoManutencao.PodeJuntar(Bomba, Bomba with { Id = 9 }));
    }

    [Fact]
    public void TextoDaMudanca_SaiuVeioOuMudouTodo()
    {
        var m = new MudancaDeEstrutura(1, 10, 20, "Pasto da Represa", "Pasto da Casa", 12, Hoje, "Cássio");
        Assert.Equal("12 cochos levados para Pasto da Casa", Regras.TextoDaMudanca(m, 10, TipoEstrutura.Cocho));
        Assert.Equal("12 cochos vieram de Pasto da Represa", Regras.TextoDaMudanca(m, 20, TipoEstrutura.Cocho));
        Assert.Equal("Mudou de nenhum pasto para Pasto da Casa", Regras.TextoDaMudanca(m with { ParaEstruturaId = 10, DeArea = null }, 10, TipoEstrutura.Cocho));
    }
}
