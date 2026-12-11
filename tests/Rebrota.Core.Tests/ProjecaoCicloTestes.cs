using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O plano de adaptação e a projeção do ciclo, sem banco: o exemplo numérico do documento (boi de 380 kg, 120 dias,
/// ganho de 1 kg, 54% de carcaça, R$ 400 a arroba, diária de R$ 15: −R$ 200; com 1,5 kg o resultado fica positivo).
/// </summary>
public class ProjecaoCicloTestes
{
    private static readonly FrasesConfinamento Textos = Frases.Padrao.Confinamento;
    private static readonly DateOnly Entrada = new(2026, 7, 1);

    /// <summary>O documento faz a conta "antes de sanidade, frete e juros", sem funrural nem mortalidade.</summary>
    private static readonly ParametrosConfinamento ComoODocumento = ParametrosConfinamento.Padrao.Com(("funrural_pct", 0m), ("mortalidade_pct", 0m));

    private static Cotacao Cotacao(CategoriaCotacao categoria, UnidadeCotacao unidade, decimal preco, DateOnly data, decimal? pesoReferencia = null) =>
        new(1, null, categoria, unidade, pesoReferencia, "Feira de Santana", "feira de santana", "BA", data, preco, OrigemCotacao.Manual, "Teste",
            null, null, DateTimeOffset.UnixEpoch);

    private static PrecoDeReferencia Arroba(decimal preco = 400m, int diasAtras = 0) =>
        new(Cotacao(CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, preco, Entrada.AddDays(-diasAtras)), diasAtras, diasAtras > 15);

    private static DadosCiclo Ciclo(decimal gmd = 1.0m, decimal? reposicao = 5600m, decimal? diaria = 15m, decimal? pesoAlvo = null,
        ModalidadeCiclo modalidade = ModalidadeCiclo.Terminacao, int cabecas = 1, decimal? consumo = null) =>
        new("Exemplo", null, null, modalidade, CategoriaCotacao.BoiGordo, cabecas, 380m, Entrada, gmd, pesoAlvo,
            pesoAlvo is null ? Entrada.AddDays(120) : null, consumo, reposicao, diaria, null);

    private static AlimentoNaDieta Alimento(string codigo, decimal? preco = null)
    {
        var (nome, classe, composicao) = DietaTestes.Catalogo[codigo];
        return new(nome, classe, codigo == CodigosIngrediente.CarocoAlgodao, false, composicao, preco);
    }

    /// <summary>A dieta-exemplo do documento: palma 30, silagem 25, milho 30, caroço 12, ureia 1 e mineral 2.</summary>
    private static List<ItemDieta> DietaExemplo(bool comPreco = false) =>
    [
        new(Alimento("palma", comPreco ? 0.10m : null), 30m),
        new(Alimento("silagem_sorgo", comPreco ? 0.25m : null), 25m),
        new(Alimento("milho_moido", comPreco ? 1.40m : null), 30m),
        new(Alimento("caroco_algodao", comPreco ? 1.60m : null), 12m),
        new(Alimento("ureia", comPreco ? 4.50m : null), 1m),
        new(Alimento("mineral", comPreco ? 3.00m : null), 2m),
    ];

    private static decimal Parte(FasePlanejada fase, string nome) => fase.Itens.Where(i => i.Alimento.Nome == nome).Sum(i => i.PctMs);

    // Exemplo do documento ------------------------------------------------------------------------------------------

    [Fact]
    public void ExemploDoDocumento_DaMenos200PorCabeca()
    {
        var projecao = ServicoProjecao.Projetar(Ciclo(), [], ComoODocumento, Arroba(), null);

        Assert.Equal(120, projecao.Dias);
        Assert.Equal(500m, projecao.PesoFinalKg);
        Assert.Equal(18m, projecao.ArrobasFinais);
        Assert.Equal(5.33m, Math.Round(projecao.ArrobasProduzidas, 2));
        Assert.Equal(1800m, projecao.Diarias);
        Assert.Equal(7400m, projecao.CustoCabeca);
        var hoje = Assert.IsType<CenarioPreco>(projecao.Hoje);
        Assert.Equal(7200m, hoje.ReceitaCabeca);
        Assert.Equal(-200m, hoje.ResultadoCabeca);
        // Custo da arroba produzida: 1.800 / 5,33 ≈ R$ 338 (o documento arredonda)
        Assert.Equal(337.5m, Math.Round(projecao.CustoArrobaProduzida!.Value, 2));
        Assert.Equal(411.11m, Math.Round(projecao.PrecoEquilibrio!.Value, 2));
        Assert.Equal(14m, Math.Round(projecao.RelacaoTroca!.Value, 2));
    }

    [Fact]
    public void ExemploDoDocumento_ComGanhoDe1e5_FicaPositivo()
    {
        var projecao = ServicoProjecao.Projetar(Ciclo(gmd: 1.5m), [], ComoODocumento, Arroba(), null);

        Assert.Equal(560m, projecao.PesoFinalKg);
        Assert.Equal(20.16m, projecao.ArrobasFinais);
        Assert.Equal(8064m, projecao.Hoje!.ReceitaCabeca);
        Assert.Equal(664m, projecao.Hoje.ResultadoCabeca);
        Assert.True(projecao.Hoje.ResultadoCabeca > 0);
    }

    [Fact]
    public void Cenarios_DezPorCentoParaBaixoEParaCima()
    {
        var projecao = ServicoProjecao.Projetar(Ciclo(cabecas: 30), [], ComoODocumento, Arroba(), null);

        Assert.Equal([360m, 400m, 440m], projecao.Cenarios.Select(c => c.PrecoArroba));
        Assert.Equal([-920m, -200m, 520m], projecao.Cenarios.Select(c => c.ResultadoCabeca));
        Assert.Equal(-6000m, projecao.Hoje!.ResultadoLote);
    }

    [Fact]
    public void PesoAlvo_DaOsDias()
    {
        var projecao = ServicoProjecao.Projetar(Ciclo(gmd: 1.3m, pesoAlvo: 500m), [], ComoODocumento, Arroba(), null);

        // 120 kg a 1,3 kg/dia: 92,3 dias, arredondado para cima
        Assert.Equal(93, projecao.Dias);
        Assert.Equal(Entrada.AddDays(93), projecao.DataSaida);
        Assert.Equal(500.9m, projecao.PesoFinalKg);
    }

    [Fact]
    public void Descontos_FunruralComissaoMortalidadeSanidadeFreteEJuros()
    {
        var p = ParametrosConfinamento.Padrao.Com(("funrural_pct", 1.5m), ("comissao_pct", 0.5m), ("mortalidade_pct", 1m),
            ("sanidade_reais_cabeca", 40m), ("frete_reais_cabeca", 60m), ("juros_mes_pct", 1m));
        var projecao = ServicoProjecao.Projetar(Ciclo(), [], p, Arroba(), null);

        // Juros: 1% ao mês × 4 meses × (5.600 + 1.800 / 2) = 260
        Assert.Equal(260m, projecao.Juros);
        Assert.Equal(5600m + 1800m + 40m + 60m + 260m, projecao.CustoCabeca);
        // Receita: 18 @ × 400 × (1 − 2%) × (1 − 1%)
        Assert.Equal(7200m * 0.98m * 0.99m, projecao.Hoje!.ReceitaCabeca);
        Assert.Equal(7760m / (18m * 0.98m * 0.99m), projecao.PrecoEquilibrio);
    }

    [Fact]
    public void Reposicao_PelaCotacaoDoBoiMagro()
    {
        // R$ 5.635 por cabeça de 375 kg: o boi de 380 kg vale 5.635 × 380 / 375
        var magro = new PrecoDeReferencia(Cotacao(CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca, 5635m, Entrada, 375m), 0, false);
        var projecao = ServicoProjecao.Projetar(Ciclo(reposicao: null), [], ComoODocumento, Arroba(), magro);

        Assert.Equal(OrigemValor.Cotacao, projecao.OrigemReposicao);
        Assert.Equal(5635m * 380m / 375m, projecao.Reposicao);

        // Por arroba: 380 kg × 50% / 15 = 12,67 @
        var porArroba = new PrecoDeReferencia(Cotacao(CategoriaCotacao.BoiMagro, UnidadeCotacao.Arroba, 420m, Entrada), 0, false);
        Assert.Equal(420m * 380m * 0.5m / 15m, ServicoProjecao.Projetar(Ciclo(reposicao: null), [], ComoODocumento, Arroba(), porArroba).Reposicao);
    }

    [Fact]
    public void SemPreco_SemMargemEComAviso()
    {
        var semArroba = ServicoProjecao.Projetar(Ciclo(), [], ComoODocumento, null, null);
        Assert.Empty(semArroba.Cenarios);
        Assert.Null(semArroba.Hoje);
        Assert.Contains(semArroba.Avisos, a => a.Contains("Sem cotação", StringComparison.Ordinal));

        var semReposicao = ServicoProjecao.Projetar(Ciclo(reposicao: null), [], ComoODocumento, Arroba(), null);
        Assert.Null(semReposicao.CustoCabeca);
        Assert.Empty(semReposicao.Cenarios);
        Assert.Contains(Textos.CicloSemReposicao, ServicoProjecao.Resumo(semReposicao, 1, Textos, Entrada));

        var semDiaria = ServicoProjecao.Projetar(Ciclo(diaria: null), [], ComoODocumento, Arroba(), null);
        Assert.Null(semDiaria.Diaria);
        Assert.Contains(Textos.CicloSemDiaria, ServicoProjecao.Resumo(semDiaria, 1, Textos, Entrada));
    }

    [Fact]
    public void Avisos_GanhoAltoPesoForaDoAbateECotacaoVelha()
    {
        var projecao = ServicoProjecao.Projetar(Ciclo(gmd: 2m), [], ComoODocumento, Arroba(diasAtras: 30), null);

        Assert.Contains(projecao.Avisos, a => a.Contains("acima do esperado", StringComparison.Ordinal));
        // 380 + 240 = 620 kg: acima de 520
        Assert.Contains(projecao.Avisos, a => a.Contains("fora do peso de abate", StringComparison.Ordinal));
        Assert.Contains(projecao.Avisos, a => a.Contains("30 dias atrás", StringComparison.Ordinal));
        Assert.Empty(ServicoProjecao.Projetar(Ciclo(), [], ComoODocumento, Arroba(), null).Avisos);
    }

    // A frase do produtor -------------------------------------------------------------------------------------------

    [Fact]
    public void Resumo_SemSiglaEArredondado()
    {
        var resumo = ServicoProjecao.Resumo(ServicoProjecao.Projetar(Ciclo(cabecas: 30), [], ComoODocumento, Arroba(), null), 30, Textos,
            Entrada);

        Assert.StartsWith("O gado fica pronto por volta de 29 de outubro", resumo[0], StringComparison.Ordinal);
        Assert.Contains("uns 500 quilos", resumo[0], StringComparison.Ordinal);
        Assert.Equal("Vendendo a R$ 400 a arroba, faltam uns R$ 200 por cabeça, R$ 6.000 no lote todo: dá prejuízo.", resumo[1]);
        Assert.Equal("Para não perder dinheiro, a arroba precisa valer pelo menos R$ 411.", resumo[2]);
        Assert.Equal("Se a arroba cair para R$ 360, faltam uns R$ 920 por cabeça. Se subir para R$ 440, sobram uns R$ 520 por cabeça.", resumo[3]);
        foreach (var frase in resumo)
            Assert.DoesNotMatch("GMD|RC|MS|PV|@", frase);

        var positivo = ServicoProjecao.Resumo(ServicoProjecao.Projetar(Ciclo(gmd: 1.5m), [], ComoODocumento, Arroba(), null), 1, Textos, Entrada);
        Assert.Equal("Vendendo a R$ 400 a arroba, sobram uns R$ 660 por cabeça.", positivo[1]);
    }

    [Fact]
    public void Resumo_ArrobaVelhaPedeParaConferir()
    {
        var resumo = ServicoProjecao.Resumo(ServicoProjecao.Projetar(Ciclo(), [], ComoODocumento, Arroba(diasAtras: 20), null), 1, Textos, Entrada);
        Assert.Contains(resumo, f => f.StartsWith("O preço da arroba é de 11 de junho", StringComparison.Ordinal));
    }

    // Plano de adaptação --------------------------------------------------------------------------------------------

    [Fact]
    public void Adaptacao_DoExemplo_RecepcaoETresFasesAteADietaFinal()
    {
        var plano = ServicoAdaptacao.Gerar(DietaExemplo(), ModalidadeCiclo.Terminacao, ParametrosConfinamento.Padrao);

        Assert.Equal([FaseDieta.Recepcao, FaseDieta.Adaptacao1, FaseDieta.Adaptacao2, FaseDieta.Adaptacao3, FaseDieta.Terminacao],
            plano.Fases.Select(f => f.Fase));
        Assert.Equal([1, 5, 5, 5, null], plano.Fases.Select(f => f.Dias));
        Assert.Equal(16, plano.DiasDeAdaptacao);
        Assert.All(plano.Fases, f => Assert.Equal(100m, f.Itens.Sum(i => i.PctMs)));

        // Recepção: só a palma e a silagem, na proporção da dieta (30:25)
        var recepcao = plano.Fases[0];
        Assert.Equal(2, recepcao.Itens.Count);
        Assert.Equal(54.55m, Parte(recepcao, "Palma forrageira"));
        Assert.Equal(0m, recepcao.ConcentradoPct);

        // Fase 1: 40% de concentrado (teto: os 45% da dieta), ureia em um terço da dose
        Assert.Equal(40m, plano.Fases[1].ConcentradoPct);
        Assert.Equal(0.33m, plano.Fases[1].UreiaPct);
        // Fases 2 e 3: o concentrado para nos 45% da dieta final; a ureia sobe
        Assert.Equal(45m, plano.Fases[2].ConcentradoPct);
        Assert.Equal(0.67m, plano.Fases[2].UreiaPct);
        Assert.Equal(1m, plano.Fases[3].UreiaPct);
        Assert.Equal(30m, Parte(plano.Fases[3], "Milho grão moído"));
        Assert.Empty(plano.Avisos);
    }

    [Fact]
    public void Adaptacao_SaltoGrandeParaADietaFinal_Avisa()
    {
        List<ItemDieta> final = [new(Alimento("silagem_sorgo"), 20m), new(Alimento("milho_moido"), 70m), new(Alimento("farelo_soja"), 10m)];
        var plano = ServicoAdaptacao.Gerar(final, ModalidadeCiclo.Terminacao, ParametrosConfinamento.Padrao);

        // 40 → 50 → 60 → 80: da fase 3 para a final sobe 20 pontos
        Assert.Equal([0m, 40m, 50m, 60m, 80m], plano.Fases.Select(f => f.ConcentradoPct));
        var aviso = Assert.Single(plano.Avisos);
        Assert.Contains("20 pontos", aviso, StringComparison.Ordinal);
    }

    [Fact]
    public void Adaptacao_PastoECocho_SoAUreiaSobe()
    {
        var plano = ServicoAdaptacao.Gerar(DietaExemplo(), ModalidadeCiclo.Semiconfinamento, ParametrosConfinamento.Padrao);
        Assert.DoesNotContain(plano.Fases, f => f.Fase == FaseDieta.Recepcao);
        Assert.Equal([0.33m, 0.67m, 1m, 1m], plano.Fases.Select(f => f.UreiaPct));
        Assert.All(plano.Fases, f => Assert.Equal(100m, f.Itens.Sum(i => i.PctMs)));

        // Sem ureia, vai direto à dieta final
        List<ItemDieta> semUreia = [new(Alimento("silagem_sorgo"), 60m), new(Alimento("milho_moido"), 40m)];
        Assert.Single(ServicoAdaptacao.Gerar(semUreia, ModalidadeCiclo.Manutencao, ParametrosConfinamento.Padrao).Fases);
    }

    [Fact]
    public void Projecao_ComADieta_DiariaSaiDaComida()
    {
        var plano = ServicoAdaptacao.Gerar(DietaExemplo(comPreco: true), ModalidadeCiclo.Terminacao, ParametrosConfinamento.Padrao);
        var projecao = ServicoProjecao.Projetar(Ciclo(diaria: null), plano.Fases, ComoODocumento, Arroba(), null);

        Assert.Equal(OrigemValor.Dieta, projecao.OrigemDiaria);
        Assert.Equal(16, projecao.DiasAdaptacao);
        Assert.Equal(120, projecao.Fases.Sum(f => f.Dias));
        Assert.Equal(104, projecao.Fases[^1].Dias);
        Assert.Equal(17, projecao.Fases[^1].DiaInicio);
        // A comida é 80% da diária
        Assert.Equal(projecao.Fases.Sum(f => f.CustoCabeca!.Value), projecao.AlimentacaoCabeca);
        Assert.Equal(projecao.AlimentacaoCabeca!.Value / 120m / 0.8m, projecao.Diaria);
        // A fase pesa o animal do meio dela: a recepção (dia 1) com 380,5 kg
        Assert.Equal(380.5m, projecao.Fases[0].PesoMedioKg);

        // As faixas da terminação só na dieta final: a adaptação não avisa proteína ou energia
        Assert.All(projecao.Fases.SkipLast(1), f => Assert.Empty(f.Dieta.Problemas));
        Assert.Contains(projecao.Fases[^1].Dieta.Problemas, p => p.Regra == RegraDieta.ProteinaBaixa);

        var cocho = ServicoProjecao.NoCocho(projecao, Textos);
        Assert.StartsWith("No dia 1: ", cocho[0], StringComparison.Ordinal);
        Assert.StartsWith("Do dia 2 ao dia 6: ", cocho[1], StringComparison.Ordinal);
        Assert.StartsWith("Do dia 17 até a venda: ", cocho[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void GanhoNaAdaptacaoMenor_AMediaContinuaAPlanejada()
    {
        var p = ComoODocumento.Com(("fator_gmd_adaptacao", 0.5m));
        var plano = ServicoAdaptacao.Gerar(DietaExemplo(comPreco: true), ModalidadeCiclo.Terminacao, p);
        var projecao = ServicoProjecao.Projetar(Ciclo(diaria: null), plano.Fases, p, Arroba(), null);

        Assert.Equal(500m, projecao.PesoFinalKg);
        // Na recepção ganha meio quilo por dia: no meio do dia 1, 380,25 kg
        Assert.Equal(380.3m, projecao.Fases[0].PesoMedioKg);
    }

    [Fact]
    public void FasesGravadas_NaOrdemDoCocho_ComOAlimentoQueFalta()
    {
        var milho = Alimento("milho_moido") with { Id = 3 };
        var palma = Alimento("palma") with { Id = 1 };
        var ureia = Alimento("ureia") with { Id = 4 };
        var alimentos = new Dictionary<long, AlimentoNaDieta> { [1] = palma, [3] = milho, [4] = ureia };
        // Gravadas da maior parte para a menor; o 9 foi excluído
        List<FaseDoCiclo> gravadas = [new(FaseDieta.Terminacao, null, [new(3, 60m), new(1, 30m), new(9, 9m), new(4, 1m)])];

        var fase = Assert.Single(ServicoProjecao.Fases(gravadas, alimentos, id => Alimento("silagem_sorgo") with { Id = id, PrecoKg = null }));
        Assert.Equal([1L, 9L, 3L, 4L], fase.Itens.Select(i => i.Alimento.Id));
        Assert.Equal(3, ServicoProjecao.Fases(gravadas, alimentos)[0].Itens.Count);
    }

    // Formulário ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Validar_ObjetivoEPastoComCocho()
    {
        var ok = ServicoProjecao.Validar("Garrotes", ModalidadeCiclo.Terminacao, CategoriaCotacao.BoiGordo, 30, 380m, Entrada, 1m, true, 500m, null,
            null, null, null, null);
        Assert.Empty(ok);

        var erros = ServicoProjecao.Validar("", ModalidadeCiclo.Semiconfinamento, CategoriaCotacao.BoiMagro, 0, 50m, Entrada, 0m, true, 300m, null,
            null, null, null, "x");
        Assert.Equal(["Cabecas", "Categoria", "Consumo", "Gmd", "Nome", "PesoEntrada", "Praca"], erros.Keys.Order());

        var semGanho = ServicoProjecao.Validar("A", ModalidadeCiclo.Terminacao, CategoriaCotacao.BoiGordo, 1, 380m, Entrada, 0m, true, 500m, null,
            null, null, null, null);
        Assert.Equal(["Gmd"], semGanho.Keys);

        var data = ServicoProjecao.Validar("A", ModalidadeCiclo.Manutencao, CategoriaCotacao.VacaGorda, 1, 380m, Entrada, 0m, false, null,
            Entrada, 2m, null, null, null);
        Assert.Equal(["DataSaida"], data.Keys);
    }
}
