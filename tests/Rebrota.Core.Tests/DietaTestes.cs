using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// A conta da dieta sem banco: a dieta-exemplo do documento (boi de 380 kg, consumo de 2,3% do peso vivo), as regras
/// que impedem e as que avisam, o custo, o preço em uso e as frases do cocho.
/// </summary>
public class DietaTestes
{
    private static readonly ParametrosConfinamento Padrao = ParametrosConfinamento.Padrao;
    private static readonly FrasesConfinamento Textos = Frases.Padrao.Confinamento;

    /// <summary>
    /// A composição do documento (migration 0064), a da dieta-exemplo. O catálogo do banco passou às tabelas publicadas
    /// (0108): <see cref="IngredientesNoBancoTestes"/> confere aquele contra estes nomes e classes.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, (string Nome, ClasseIngrediente Classe, ComposicaoIngrediente Composicao)> Catalogo =
        new Dictionary<string, (string, ClasseIngrediente, ComposicaoIngrediente)>
        {
            ["palma"] = ("Palma forrageira", ClasseIngrediente.Palma, new(11m, 5m, 65m, 26m, 2m)),
            ["silagem_sorgo"] = ("Silagem de sorgo", ClasseIngrediente.Volumoso, new(31m, 7m, 58.5m, 55m, 3m)),
            ["feno_buffel"] = ("Feno de capim buffel", ClasseIngrediente.Volumoso, new(87.5m, 6.5m, 51.5m, 70m, 1.5m)),
            ["milho_moido"] = ("Milho grão moído", ClasseIngrediente.Concentrado, new(88m, 8.5m, 86.5m, 12m, 4m)),
            ["sorgo_grao"] = ("Sorgo grão moído", ClasseIngrediente.Concentrado, new(88m, 9.5m, 80m, 15m, 3m)),
            ["farelo_soja"] = ("Farelo de soja", ClasseIngrediente.Concentrado, new(89m, 46.5m, 81m, 14m, 2m)),
            ["caroco_algodao"] = ("Caroço de algodão", ClasseIngrediente.Concentrado, new(90m, 21.5m, 87.5m, 45m, 19m)),
            ["ureia"] = ("Ureia pecuária", ClasseIngrediente.Ureia, new(99m, 280m, 0m, 0m, 0m)),
            ["mineral"] = ("Núcleo ou sal mineral", ClasseIngrediente.Mineral, new(98m, 0m, 0m, 0m, 0m)),
        };

    private static AlimentoNaDieta Alimento(string codigo, decimal? preco = null, bool naoUsual = false)
    {
        var (nome, classe, composicao) = Catalogo[codigo];
        return new(nome, classe, codigo == CodigosIngrediente.CarocoAlgodao, naoUsual, composicao, preco);
    }

    private static ItemDieta Item(string codigo, decimal pct, decimal? preco = null) => new(Alimento(codigo, preco), pct);

    /// <summary>A dieta-exemplo do documento: palma 30, silagem 25, milho 30, caroço 12 e ureia + mineral 3 (1 + 2).</summary>
    private static List<ItemDieta> Exemplo(bool comPreco = false) =>
    [
        Item("palma", 30m, comPreco ? 0.10m : null),
        Item("silagem_sorgo", 25m, comPreco ? 0.25m : null),
        Item("milho_moido", 30m, comPreco ? 1.40m : null),
        Item("caroco_algodao", 12m, comPreco ? 1.60m : null),
        Item("ureia", 1m, comPreco ? 4.50m : null),
        Item("mineral", 2m, comPreco ? 3.00m : null),
    ];

    private static IEnumerable<RegraDieta> Regras(ConferenciaDieta dieta) => dieta.Problemas.Select(p => p.Regra);

    [Fact]
    public void ExemploDoDocumento_QuantoVaiNoCocho()
    {
        var dieta = ServicoDieta.Conferir(Exemplo(), 380m, 1, Padrao);

        // 380 kg × 2,3% = 8,74 kg de matéria seca por dia
        Assert.Equal(8.74m, dieta.CmsKg);
        var kg = dieta.Itens.Select(i => i.KgMn).ToList();
        // O documento: ~23,7 kg de palma, ~7,2 de silagem, ~3,0 de milho, ~1,2 de caroço e ~0,3 de ureia + mineral
        Assert.InRange(kg[0], 23.5m, 24.0m);
        Assert.InRange(kg[1], 7.0m, 7.3m);
        Assert.InRange(kg[2], 2.9m, 3.1m);
        Assert.InRange(kg[3], 1.1m, 1.3m);
        Assert.InRange(kg[4] + kg[5], 0.25m, 0.35m);
        Assert.Equal(2.622m, dieta.Itens[0].KgMs);
        Assert.Equal(Math.Round(2.622m / 0.11m, 6), Math.Round(dieta.Itens[0].KgMn, 6));
    }

    [Fact]
    public void ExemploDoDocumento_Composicao_SoAvisaAProteinaAbaixoDaFaixa()
    {
        var dieta = ServicoDieta.Conferir(Exemplo(), 380m, 1, Padrao);

        Assert.Equal(100m, dieta.SomaPct);
        // PB: 1,5 + 1,75 + 2,55 + 2,58 + 2,8 = 11,18; NDT: 19,5 + 14,625 + 25,95 + 10,5 = 70,575
        Assert.Equal(11.18m, dieta.PbPct);
        Assert.Equal(70.575m, dieta.NdtPct);
        Assert.Equal(30.55m, dieta.FdnPct);
        Assert.Equal(4.83m, dieta.EePct);
        Assert.Equal((1m, 30m, 25m, 55m, 45m, 12m), (dieta.UreiaPct, dieta.PalmaPct, dieta.FibrosoPct, dieta.VolumosoPct, dieta.ConcentradoPct, dieta.CarocoPct));
        // Ureia: 87,4 g por dia em 2 tratos para 380 kg = 0,115 g/kg por trato; 2,8 dos 11,18 pontos de proteína (25%)
        Assert.Equal(0.115m, Math.Round(dieta.UreiaGKgPvTrato, 3));
        Assert.Equal(25.04m, Math.Round(dieta.UreiaParcelaPbPct, 2));

        Assert.True(dieta.PodeUsar);
        var aviso = Assert.Single(dieta.Problemas);
        Assert.Equal((RegraDieta.ProteinaBaixa, false), (aviso.Regra, aviso.Impede));
        Assert.Equal("Proteína bruta em 11,2% da MS: abaixo da faixa da terminação (12 a 14%).", aviso.Texto);
    }

    [Fact]
    public void ExemploDoDocumento_FrasesDoCocho()
    {
        var dieta = ServicoDieta.Conferir(Exemplo(comPreco: true), 380m, 40, Padrao);
        var (porCabeca, noLote, custo) = ServicoDieta.NoCocho(dieta, Textos);

        Assert.Equal("Por cabeça, por dia: 24 kg de palma forrageira, 7 kg de silagem de sorgo, 3 kg de milho grão moído, 1,2 kg de caroço de algodão, " +
            "90 g de ureia pecuária e 180 g de núcleo ou sal mineral.", porCabeca);
        Assert.StartsWith("Para as 40 cabeças, por dia: 953 kg de palma forrageira, 282 kg de silagem de sorgo, 119 kg de milho grão moído,", noLote);
        var esperado = dieta.Itens.Sum(i => i.KgMn * i.Item.Alimento.PrecoKg!.Value);
        Assert.Equal(esperado, dieta.CustoCabecaDia);
        Assert.Equal(esperado * 40, dieta.CustoLoteDia);
        Assert.Equal($"Custa {Numeros.Reais(esperado)} por cabeça por dia ({Numeros.Reais(esperado * 40)} o lote todo).", custo);
        Assert.Equal(esperado / 8.74m, dieta.CustoKgMs);
    }

    [Fact]
    public void SemPrecoDeUmAlimento_NaoDaOCusto_EDizQualFalta()
    {
        var itens = Exemplo(comPreco: true);
        itens[3] = Item("caroco_algodao", 12m);
        itens[4] = Item("ureia", 1m);
        var dieta = ServicoDieta.Conferir(itens, 380m, 1, Padrao);

        Assert.Null(dieta.CustoCabecaDia);
        Assert.Null(dieta.CustoLoteDia);
        Assert.Equal(["Caroço de algodão", "Ureia pecuária"], dieta.SemPreco);
        Assert.Equal("Falta o preço de caroço de algodão e ureia pecuária para fazer a conta do custo.", ServicoDieta.NoCocho(dieta, Textos).Custo);
        Assert.Null(ServicoDieta.NoCocho(dieta, Textos).NoLote);
    }

    [Theory]
    [InlineData(29.85, true)]
    [InlineData(29.95, false)]
    [InlineData(30.05, false)]
    [InlineData(30.2, true)]
    public void Soma_PrecisaFechar100_ComUmDecimoDeFolga(double palma, bool impede)
    {
        var itens = Exemplo();
        itens[0] = Item("palma", (decimal)palma);

        var dieta = ServicoDieta.Conferir(itens, 380m, 1, Padrao);

        Assert.Equal(impede, Regras(dieta).Contains(RegraDieta.Soma));
        Assert.Equal(!impede, dieta.PodeUsar);
    }

    [Fact]
    public void UreiaAcimaDe1PorCentoDaMS_Impede()
    {
        var itens = Exemplo();
        itens[4] = Item("ureia", 1.5m);
        itens[5] = Item("mineral", 1.5m);

        var dieta = ServicoDieta.Conferir(itens, 380m, 1, Padrao);

        Assert.False(dieta.PodeUsar);
        var problema = Assert.Single(dieta.Impedimentos);
        Assert.Equal(RegraDieta.UreiaAcima, problema.Regra);
        Assert.Equal("Ureia em 1,5% da MS: o limite é 1% da MS da dieta (risco de intoxicação).", problema.Texto);
    }

    [Fact]
    public void UreiaPorTrato_NoLimiteDeSeguranca_Impede()
    {
        // Ureia liberada até 3% (parâmetro) e um trato só: 2,3% × 2% × 1.000 = 0,46 g por kg de peso vivo no trato
        var p = Padrao.Com(("ureia_max_pct", 3m), ("tratos_por_dia", 1m));
        var itens = Exemplo();
        itens[4] = Item("ureia", 2m);
        itens[5] = Item("mineral", 1m);

        var dieta = ServicoDieta.Conferir(itens, 380m, 1, p);

        Assert.Equal(0.46m, dieta.UreiaGKgPvTrato);
        Assert.Contains(RegraDieta.UreiaPorTrato, dieta.Impedimentos.Select(x => x.Regra));
        Assert.DoesNotContain(RegraDieta.UreiaAcima, Regras(dieta));
        // Em dois tratos fica em 0,23 g/kg: passa
        Assert.DoesNotContain(RegraDieta.UreiaPorTrato, Regras(ServicoDieta.Conferir(itens, 380m, 1, p.Com(("tratos_por_dia", 2m)))));
    }

    [Fact]
    public void PalmaSemVolumosoComFibra_Impede_ComPoucaFibraAvisa()
    {
        List<ItemDieta> semFibra = [Item("palma", 35m), Item("milho_moido", 50m), Item("farelo_soja", 13m), Item("mineral", 2m)];
        var dieta = ServicoDieta.Conferir(semFibra, 380m, 1, Padrao);
        Assert.Contains(RegraDieta.PalmaSemFibra, dieta.Impedimentos.Select(x => x.Regra));

        List<ItemDieta> poucaFibra = [Item("palma", 35m), Item("feno_buffel", 5m), Item("milho_moido", 45m), Item("farelo_soja", 13m), Item("mineral", 2m)];
        dieta = ServicoDieta.Conferir(poucaFibra, 380m, 1, Padrao);
        Assert.DoesNotContain(RegraDieta.PalmaSemFibra, Regras(dieta));
        Assert.Contains(RegraDieta.FibrosoPoucoComPalma, dieta.Avisos.Select(x => x.Regra));
    }

    [Fact]
    public void PalmaAcimaDe40_CarocoAcimaDe15_NaoUsualAcimaDe20_Avisam()
    {
        List<ItemDieta> itens =
        [
            Item("palma", 42m), Item("silagem_sorgo", 15m), Item("caroco_algodao", 16m),
            new(Alimento("sorgo_grao", naoUsual: true), 25m), Item("mineral", 2m),
        ];

        var dieta = ServicoDieta.Conferir(itens, 380m, 1, Padrao);

        Assert.True(dieta.PodeUsar);
        Assert.Contains(RegraDieta.PalmaAcima, Regras(dieta));
        Assert.Contains(RegraDieta.CarocoAcima, Regras(dieta));
        Assert.Contains(RegraDieta.NaoUsualAcima, Regras(dieta));
    }

    [Fact]
    public void GorduraAcimaDoMaximo_Impede_EntreAvisoEMaximo_Avisa()
    {
        // Caroço tem 19% de gordura: 40% de caroço já dá 7,6
        List<ItemDieta> muito = [Item("silagem_sorgo", 40m), Item("caroco_algodao", 40m), Item("milho_moido", 20m)];
        var dieta = ServicoDieta.Conferir(muito, 380m, 1, Padrao);
        Assert.Contains(RegraDieta.GorduraAcima, dieta.Impedimentos.Select(x => x.Regra));

        List<ItemDieta> perto = [Item("silagem_sorgo", 50m), Item("caroco_algodao", 22m), Item("milho_moido", 28m)];
        dieta = ServicoDieta.Conferir(perto, 380m, 1, Padrao);
        Assert.InRange(dieta.EePct, 6.01m, 7m);
        Assert.Contains(RegraDieta.GorduraAlta, dieta.Avisos.Select(x => x.Regra));
        Assert.DoesNotContain(RegraDieta.GorduraAcima, Regras(dieta));
    }

    [Fact]
    public void VolumosoForaDaFaixa_FibraBaixa_EnergiaEProteinaAltas_Avisam()
    {
        List<ItemDieta> soGrao = [Item("milho_moido", 75m), Item("farelo_soja", 15m), Item("silagem_sorgo", 10m)];
        var dieta = ServicoDieta.Conferir(soGrao, 380m, 1, Padrao);
        Assert.Contains(RegraDieta.VolumosoBaixo, Regras(dieta));
        Assert.Contains(RegraDieta.FibraBaixa, Regras(dieta));
        Assert.Contains(RegraDieta.EnergiaAlta, Regras(dieta));
        Assert.Contains(RegraDieta.ProteinaAlta, Regras(dieta));
        Assert.True(dieta.PodeUsar);

        List<ItemDieta> soVolume = [Item("silagem_sorgo", 90m), Item("farelo_soja", 10m)];
        dieta = ServicoDieta.Conferir(soVolume, 380m, 1, Padrao);
        Assert.Contains(RegraDieta.VolumosoAlto, Regras(dieta));
        Assert.Contains(RegraDieta.EnergiaBaixa, Regras(dieta));
    }

    [Fact]
    public void ProteinaVindaDaUreiaAcimaDeUmTerco_Avisa()
    {
        List<ItemDieta> itens = [Item("silagem_sorgo", 45m), Item("milho_moido", 54m), Item("ureia", 1m)];

        var dieta = ServicoDieta.Conferir(itens, 380m, 1, Padrao);

        // PB: 3,15 + 4,59 + 2,8 = 10,54; 2,8 ÷ 10,54 = 26,6%: passa. Sem a silagem com proteína ficaria acima
        Assert.DoesNotContain(RegraDieta.UreiaParcelaProteina, Regras(dieta));
        dieta = ServicoDieta.Conferir([Item("palma", 30m), Item("feno_buffel", 20m), Item("milho_moido", 49m), Item("ureia", 1m)], 380m, 1,
            Padrao.Com(("ureia_max_parcela_pb_pct", 20m)));
        Assert.Contains(RegraDieta.UreiaParcelaProteina, Regras(dieta));
    }

    [Fact]
    public void ModoSeguranca_SoConfereOQueProtegeOAnimal()
    {
        List<ItemDieta> suplemento = [Item("palma", 50m), Item("milho_moido", 48m), Item("ureia", 2m)];

        var completa = ServicoDieta.Conferir(suplemento, 380m, 1, Padrao);
        var seguranca = ServicoDieta.Conferir(suplemento, 380m, 1, Padrao, ModoConferencia.Seguranca);

        Assert.Contains(RegraDieta.PalmaAcima, Regras(completa));
        Assert.Equal([RegraDieta.UreiaAcima, RegraDieta.PalmaSemFibra], Regras(seguranca));
    }

    [Fact]
    public void OsLimitesVemDosParametros()
    {
        var p = Padrao.Com(("pb_min_pct", 11m));

        Assert.Empty(ServicoDieta.Conferir(Exemplo(), 380m, 1, p).Problemas);
        // Consumo de 2% em vez de 2,3%: menos comida no cocho
        Assert.Equal(7.6m, ServicoDieta.Conferir(Exemplo(), 380m, 1, Padrao.Com(("cms_pct_pv", 2m))).CmsKg);
    }

    [Theory]
    [InlineData(23.836, "24 kg")]
    [InlineData(10, "10 kg")]
    [InlineData(2.9795, "3 kg")]
    [InlineData(1.1653, "1,2 kg")]
    [InlineData(0.2669, "270 g")]
    [InlineData(0.0883, "90 g")]
    [InlineData(0.002, "10 g")]
    [InlineData(0.998, "1 kg")]
    [InlineData(1234.4, "1.234 kg")]
    public void Quantidade_EmPalavrasDoCocho(double kg, string esperado) =>
        Assert.Equal(esperado, ServicoDieta.Quantidade((decimal)kg, Textos));

    [Fact]
    public void PrecoEmUso_OMaisRecenteEntreOInformadoEACompra_NoMesmoDiaOInformado()
    {
        var informado = new PrecoIngrediente(1, 1, 0.12m, new DateOnly(2026, 11, 10), "Cássio", DateTimeOffset.UnixEpoch);
        var compra = new CompraRacao(9, new ProdutoRacao(TipoSuplemento.Palma, null), 1000m, 150m, new DateOnly(2026, 11, 20));

        Assert.Equal(new PrecoEmUso(0.15m, new DateOnly(2026, 11, 20), OrigemPreco.Compra), ServicoDieta.PrecoEmUso(informado, compra));
        Assert.Equal(new PrecoEmUso(0.12m, new DateOnly(2026, 11, 20), OrigemPreco.Informado),
            ServicoDieta.PrecoEmUso(informado with { Data = new DateOnly(2026, 11, 20) }, compra));
        Assert.Equal(OrigemPreco.Informado, ServicoDieta.PrecoEmUso(informado, null)!.Origem);
        Assert.Equal(OrigemPreco.Compra, ServicoDieta.PrecoEmUso(null, compra)!.Origem);
        Assert.Null(ServicoDieta.PrecoEmUso(null, null));
    }

    [Fact]
    public void UltimasCompras_AMaisRecenteDeCadaProduto_SemDiferencaDeMaiuscula()
    {
        CompraRacao[] compras =
        [
            new(1, new ProdutoRacao(TipoSuplemento.Racao, "Milho"), 1000m, 1200m, new DateOnly(2026, 11, 1)),
            new(2, new ProdutoRacao(TipoSuplemento.Racao, " milho "), 1000m, 1400m, new DateOnly(2026, 11, 15)),
            new(3, new ProdutoRacao(TipoSuplemento.Racao, "MILHO"), 1000m, 1300m, new DateOnly(2026, 11, 15)),
            new(4, new ProdutoRacao(TipoSuplemento.Palma, null), 1000m, 100m, new DateOnly(2026, 10, 1)),
        ];

        var ultimas = ServicoDieta.UltimasCompras(compras);

        Assert.Equal(3, ultimas[(TipoSuplemento.Racao, "milho")].Id);
        Assert.Equal(4, ultimas[(TipoSuplemento.Palma, "")].Id);
    }

    [Fact]
    public void ValidarEntrada_PesoCabecasEPartes()
    {
        var erros = ServicoDieta.ValidarEntrada(50m, 0, [("p1", 0m), ("p2", 120m), ("p3", null)]);

        Assert.Equal(["Peso", "Cabecas", "p1", "p2"], erros.Keys);
        Assert.Equal([""], ServicoDieta.ValidarEntrada(380m, 40, [("p1", null)]).Keys);
        Assert.Empty(ServicoDieta.ValidarEntrada(380m, 40, [("p1", 30m), ("p2", null)]));
    }

    [Fact]
    public void ValidarIngrediente_AUreiaPodePassarDe100DeProteina()
    {
        Assert.Empty(ServicoDieta.ValidarIngrediente("Ureia pecuária", ClasseIngrediente.Ureia, 99m, 280m, 0m, 0m, 0m, null));
        Assert.Equal(["Pb"], ServicoDieta.ValidarIngrediente("Farelo", ClasseIngrediente.Concentrado, 89m, 280m, 81m, 14m, 2m, null).Keys);
        Assert.Equal(["Pb"], ServicoDieta.ValidarIngrediente("Ureia", ClasseIngrediente.Ureia, 99m, 0m, 0m, 0m, 0m, null).Keys);
        Assert.Equal(["Nome", "Classe", "Ms", "Ndt", "Fdn", "Ee"],
            ServicoDieta.ValidarIngrediente(" ", null, 0m, 5m, 101m, -1m, null, null).Keys);
    }

    [Fact]
    public void Minuscula_SoAPrimeiraLetra_SiglaFicaComoEsta()
    {
        Assert.Equal("palma forrageira", ServicoDieta.Minuscula("Palma forrageira"));
        Assert.Equal("DDG de milho", ServicoDieta.Minuscula("DDG de milho"));
    }
}
