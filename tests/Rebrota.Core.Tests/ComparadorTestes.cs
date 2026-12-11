using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O comparador vender × segurar no pasto × confinar, sem banco, no exemplo do documento: boi de 380 kg que vale
/// R$ 5.600 hoje, 120 dias no curral a 1 kg por dia, R$ 400 a arroba, diária de R$ 15 (confinar dá R$ 200 a menos que
/// vender; com 1,5 kg por dia, R$ 664 a mais).
/// </summary>
public class ComparadorTestes
{
    private static readonly FrasesConfinamento Textos = Frases.Padrao.Confinamento;
    private static readonly DateOnly Hoje = new(2026, 7, 1);

    /// <summary>O documento faz a conta sem funrural, comissão nem mortalidade.</summary>
    private static readonly ParametrosConfinamento ComoODocumento =
        ParametrosConfinamento.Padrao.Com(("funrural_pct", 0m), ("comissao_pct", 0m), ("mortalidade_pct", 0m));

    private static Cotacao Cotacao(CategoriaCotacao categoria, UnidadeCotacao unidade, decimal preco, decimal? pesoReferencia = null) =>
        new(1, null, categoria, unidade, pesoReferencia, "Feira de Santana", "feira de santana", "BA", Hoje, preco, OrigemCotacao.Manual, "Teste",
            null, null, DateTimeOffset.UnixEpoch);

    private static PrecoDeReferencia Arroba(decimal preco = 400m) => new(Cotacao(CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, preco), 0, false);

    /// <summary>R$ 5.600 a cabeça de 380 kg (o boi do documento).</summary>
    private static PrecoDeReferencia Magro(decimal preco = 5600m) =>
        new(Cotacao(CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca, preco, 380m), 0, false);

    private static DadosCiclo Plano(decimal gmd = 1.0m, decimal? pesoAlvo = null, DateOnly? entrada = null) =>
        new("Exemplo", null, null, ModalidadeCiclo.Terminacao, CategoriaCotacao.BoiGordo, 1, 380m, entrada ?? Hoje, gmd, pesoAlvo,
            pesoAlvo is null ? (entrada ?? Hoje).AddDays(120) : null, null, 1m, 15m, null);

    private static LoteParaComparar Lote(decimal peso = 380m, decimal? ganho = 0m, decimal comidaDia = 0m, int cabecas = 1,
        (string, DateOnly)? acaba = null) => new("Garrotes", cabecas, peso, ganho, comidaDia, acaba);

    private static Comparacao Comparar(DadosCiclo? plano = null, LoteParaComparar? lote = null, ParametrosConfinamento? p = null,
        PrecoDeReferencia? magro = null, IReadOnlyList<FasePlanejada>? fases = null) =>
        ServicoComparador.Comparar(plano ?? Plano(), fases ?? [], p ?? ComoODocumento, Arroba(), magro ?? Magro(), lote ?? Lote(), Hoje)!;

    // Vender -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Vender_PelaCotacaoDoMagro_NoPesoDeHoje()
    {
        var c = Comparar(lote: Lote(peso: 399m, cabecas: 10));

        Assert.True(c.Vender.PelaCotacaoDoMagro);
        // 5.600 × 399 / 380
        Assert.Equal(5880m, c.Vender.ValorCabeca);
        Assert.Equal(58800m, c.Vender.ValorLote);
        Assert.Equal(5600m, c.Vender.PrecoUsado);
    }

    [Fact]
    public void Vender_SemMagro_PelaArrobaNoRendimentoDeEntrada()
    {
        var c = ServicoComparador.Comparar(Plano(), [], ComoODocumento, Arroba(), null, Lote(), Hoje)!;

        Assert.False(c.Vender.PelaCotacaoDoMagro);
        // 380 kg × 50% / 15 = 12,67 @ × 400
        Assert.Equal(Math.Round(380m * 0.5m / 15m * 400m, 2), c.Vender.ValorCabeca);
        Assert.Equal(400m, c.Vender.PrecoUsado);
    }

    [Fact]
    public void Vender_TiraFunruralEComissao()
    {
        var p = ComoODocumento.Com(("funrural_pct", 1.5m), ("comissao_pct", 0.5m));

        Assert.Equal(5600m * 0.98m, Comparar(p: p).Vender.ValorCabeca);
    }

    [Fact]
    public void SemPrecoNenhum_NaoCompara()
    {
        Assert.Null(ServicoComparador.Comparar(Plano(), [], ComoODocumento, null, null, Lote(), Hoje));
    }

    // Segurar ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Segurar_GanhoMedido_ComidaEJuros()
    {
        var c = Comparar(lote: Lote(ganho: 0.3m, comidaDia: 2m), p: ComoODocumento.Com(("juros_mes_pct", 1m)));
        var s = c.Segurar;

        Assert.Equal(120, s.Dias);
        Assert.Equal(Hoje.AddDays(120), s.Ate);
        Assert.True(s.GanhoMedido);
        // 380 + 0,3 × 120
        Assert.Equal(416m, s.PesoFinalKg);
        Assert.Equal(6130.53m, s.ValorLote);
        Assert.Equal(240m, s.Comida);
        // 1% ao mês × 4 meses × 5.600
        Assert.Equal(224m, s.Juros);
        Assert.Equal(6130.53m - 5600m - 240m - 224m, s.Resultado);
        Assert.Null(s.AcabaAntes);
    }

    [Fact]
    public void Segurar_SemPesagem_UsaOParametro()
    {
        var parado = Comparar(lote: Lote(ganho: null));
        Assert.False(parado.Segurar.GanhoMedido);
        Assert.Equal(0m, parado.Segurar.GanhoKgDia);
        Assert.Equal(0m, parado.Segurar.Resultado);

        var perde = Comparar(lote: Lote(ganho: null), p: ComoODocumento.Com(("gmd_pasto_seca", -0.2m)));
        Assert.Equal(356m, perde.Segurar.PesoFinalKg);
        Assert.True(perde.Segurar.Resultado < 0);
        Assert.Contains(ServicoComparador.Frases(perde, Lote(ganho: null), Textos, Hoje).Segurar,
            f => f.Contains("perde 0,2 kg por dia", StringComparison.Ordinal));
    }

    [Fact]
    public void Segurar_AvisaOQueAcabaAntes()
    {
        var antes = Comparar(lote: Lote(acaba: ("o pasto onde ele está", Hoje.AddDays(30))));
        Assert.Equal(("o pasto onde ele está", Hoje.AddDays(30)), antes.Segurar.AcabaAntes);

        // Já acabou: a partir de hoje
        var jaAcabou = Comparar(lote: Lote(acaba: ("a comida guardada", Hoje.AddDays(-5))));
        Assert.Equal(Hoje, jaAcabou.Segurar.AcabaAntes!.Value.Quando);

        // Acaba depois da data: sem aviso
        Assert.Null(Comparar(lote: Lote(acaba: ("a água", Hoje.AddDays(200)))).Segurar.AcabaAntes);
    }

    // Confinar -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Confinar_ExemploDoDocumento_DaMenos200QueVender()
    {
        var c = Comparar(lote: Lote(cabecas: 30));
        var pr = c.Confinar.Projecao!;

        // A reposição é o que o lote vale hoje; o resto é o plano
        Assert.Equal(5600m, pr.Reposicao);
        Assert.Equal(500m, pr.PesoFinalKg);
        Assert.Equal(-200m, pr.Hoje!.ResultadoCabeca);
        Assert.Equal(-6000m, c.Confinar.Resultado);
        Assert.Equal(pr.Hoje.ResultadoLote, c.Confinar.Resultado);
        Assert.Equal(OpcaoComparada.Vender, c.Melhor);
    }

    [Fact]
    public void Confinar_ComGanhoDe1e5_EhOQueDeixaMais()
    {
        var c = Comparar(plano: Plano(gmd: 1.5m));

        Assert.Equal(664m, c.Confinar.Resultado);
        Assert.Equal(OpcaoComparada.Confinar, c.Melhor);
    }

    [Fact]
    public void Confinar_ComecaHoje_ComADuracaoDoPlano()
    {
        var c = Comparar(plano: Plano(entrada: Hoje.AddDays(-40)));

        Assert.Equal(120, c.Confinar.Projecao!.Dias);
        Assert.Equal(Hoje.AddDays(120), c.Confinar.Projecao.DataSaida);
        Assert.Equal(Hoje.AddDays(120), c.Segurar.Ate);
    }

    [Fact]
    public void Confinar_LoteJaNoPeso()
    {
        var c = Comparar(plano: Plano(pesoAlvo: 500m), lote: Lote(peso: 510m));

        Assert.True(c.Confinar.JaNoPeso);
        Assert.Null(c.Confinar.Resultado);
        // Segurar pelo tempo que o plano levaria: 120 kg a 1 kg por dia
        Assert.Equal(120, c.Segurar.Dias);
        Assert.Equal([Textos.CompararJaNoPeso], ServicoComparador.Frases(c, Lote(peso: 510m), Textos, Hoje).Confinar);
    }

    [Fact]
    public void Segurar_QuandoOPastoAindaEngorda()
    {
        var c = Comparar(lote: Lote(ganho: 1.0m));

        // 500 kg × 5.600 / 380 = 7.368,42; menos os 5.600 de hoje
        Assert.Equal(1768.42m, c.Segurar.Resultado);
        Assert.Equal(OpcaoComparada.Segurar, c.Melhor);
    }

    [Fact]
    public void RelacaoDeTroca_DiasDeComidaQueUmaArrobaPaga()
    {
        var plano = ServicoAdaptacao.Gerar(
        [
            new(Alimento("palma", 0.10m), 30m), new(Alimento("silagem_sorgo", 0.25m), 25m), new(Alimento("milho_moido", 1.40m), 30m),
            new(Alimento("caroco_algodao", 1.60m), 12m), new(Alimento("ureia", 4.50m), 1m), new(Alimento("mineral", 3.00m), 2m),
        ], ModalidadeCiclo.Terminacao, ComoODocumento);
        var c = Comparar(fases: plano.Fases);
        var pr = c.Confinar.Projecao!;

        Assert.Equal(Math.Round(400m / (pr.AlimentacaoCabeca!.Value / pr.Dias), 0), c.DiasQueUmaArrobaPaga);
        Assert.Null(Comparar().DiasQueUmaArrobaPaga);
    }

    private static AlimentoNaDieta Alimento(string codigo, decimal preco)
    {
        var (nome, classe, composicao) = DietaTestes.Catalogo[codigo];
        return new(nome, classe, codigo == CodigosIngrediente.CarocoAlgodao, false, composicao, preco);
    }

    // As frases do produtor ----------------------------------------------------------------------------------------

    [Fact]
    public void Frases_DoExemplo_SemSigla()
    {
        var lote = Lote(cabecas: 30, ganho: null);
        var c = Comparar(lote: lote);
        var f = ServicoComparador.Frases(c, lote, Textos, Hoje);

        Assert.Equal("30 cabeças a cerca de R$ 5.600 cada, R$ 168.000 o lote.", f.Vender);
        Assert.StartsWith("Até 29 de outubro: cada um fica com cerca de 380 kg e a conta dá o mesmo", f.Segurar[0], StringComparison.Ordinal);
        Assert.Contains(Textos.CompararGanhoZero, f.Segurar);
        Assert.StartsWith("Até 29 de outubro: os bois saem com cerca de 500 kg e a conta dá cerca de R$ 6.000 a menos", f.Confinar[0],
            StringComparison.Ordinal);
        Assert.Equal("Pela conta, com o preço de hoje, o que deixa mais dinheiro é vender hoje.", f.Conclusao[0]);
        Assert.Equal(Textos.CompararDecisao, f.Conclusao[^1]);

        var todas = f.Segurar.Concat(f.Confinar).Concat(f.Conclusao).Append(f.Vender);
        foreach (var frase in todas)
            foreach (var sigla in new[] { "GMD", "RC ", "MS", "PV", "@", "NDT" })
                Assert.DoesNotContain(sigla, frase, StringComparison.Ordinal);
    }

    // Sem plano ----------------------------------------------------------------------------------------------------

    [Fact]
    public void SemPlano_VenderESegurarPelosDias_ConfinarSemConta()
    {
        var c = ServicoComparador.CompararSemPlano(ComoODocumento, Arroba(), Magro(), Lote(ganho: 0.3m, comidaDia: 2m), Hoje, 60)!;

        Assert.Equal(60, c.Segurar.Dias);
        Assert.Equal(Hoje.AddDays(60), c.Segurar.Ate);
        Assert.Equal(380m + 0.3m * 60, c.Segurar.PesoFinalKg);
        Assert.Equal(120m, c.Segurar.Comida);
        Assert.True(c.Confinar.SemPlano);
        Assert.False(c.Confinar.JaNoPeso);
        Assert.Null(c.DiasQueUmaArrobaPaga);
        // A mesma conta de segurar do comparador com plano, nos mesmos dias
        var comPlano = Comparar(plano: Plano() with { DataSaida = Hoje.AddDays(60) }, lote: Lote(ganho: 0.3m, comidaDia: 2m));
        Assert.Equal(comPlano.Segurar.Resultado, c.Segurar.Resultado);
    }

    [Fact]
    public void SemPlano_MelhorEntreVenderESegurar_EAFraseConvidaAPlanejar()
    {
        var ganha = ServicoComparador.CompararSemPlano(ComoODocumento, Arroba(), Magro(), Lote(ganho: 0.8m), Hoje, 90)!;
        var perde = ServicoComparador.CompararSemPlano(ComoODocumento, Arroba(), Magro(), Lote(ganho: -0.2m, comidaDia: 5m), Hoje, 90)!;

        Assert.Equal(OpcaoComparada.Segurar, ganha.Melhor);
        Assert.Equal(OpcaoComparada.Vender, perde.Melhor);
        Assert.Equal([Textos.CompararSemPlano], ServicoComparador.Frases(perde, Lote(), Textos, Hoje).Confinar);
        Assert.Null(ServicoComparador.CompararSemPlano(ComoODocumento, null, null, Lote(), Hoje, 90));
    }
}
