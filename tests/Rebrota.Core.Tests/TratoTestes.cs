using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O trato do dia, sem banco: a dieta-exemplo do documento para o boi de 380 kg ("Hoje coloque 24 kg de palma…"), o
/// ajuste pela leitura do cocho, a troca de fase só com pouca sobra e fezes normais, e os alertas da rotina.
/// </summary>
public class TratoTestes
{
    private static readonly FrasesConfinamento Textos = Frases.Padrao.Confinamento;
    private static readonly ParametrosConfinamento P = ParametrosConfinamento.Padrao;
    private static readonly DateOnly Entrada = new(2026, 7, 1);

    private static DadosCiclo Ciclo(int cabecas = 1) =>
        new("Exemplo", null, null, ModalidadeCiclo.Terminacao, CategoriaCotacao.BoiGordo, cabecas, 380m, Entrada, 1.2m, null, Entrada.AddDays(120),
            null, null, null, null);

    private static AlimentoNaDieta Alimento(string codigo, long id)
    {
        var (nome, classe, composicao) = DietaTestes.Catalogo[codigo];
        return new(nome, classe, codigo == CodigosIngrediente.CarocoAlgodao, false, composicao, null, id);
    }

    /// <summary>A dieta-exemplo do documento: palma 30, silagem 25, milho 30, caroço 12, ureia 1 e mineral 2 (% da matéria seca).</summary>
    private static List<ItemDieta> DietaExemplo() =>
    [
        new(Alimento("palma", 1), 30m),
        new(Alimento("silagem_sorgo", 2), 25m),
        new(Alimento("milho_moido", 3), 30m),
        new(Alimento("caroco_algodao", 4), 12m),
        new(Alimento("ureia", 5), 1m),
        new(Alimento("mineral", 6), 2m),
    ];

    /// <summary>Só a dieta final (sem adaptação): o trato é o do documento desde o primeiro dia.</summary>
    private static List<FasePlanejada> SoAFinal() => [new(FaseDieta.Terminacao, null, DietaExemplo())];

    /// <summary>A recepção (1 dia), as três fases da adaptação (5 dias cada) e a dieta final, gerados da dieta-exemplo.</summary>
    private static IReadOnlyList<FasePlanejada> ComAdaptacao() => ServicoAdaptacao.Gerar(DietaExemplo(), ModalidadeCiclo.Terminacao, P).Fases;

    private static Trato T(int dia, FaseDieta fase, decimal fator = 1m, int cocho = 1, int fezes = 3, bool bebedouro = true, int doentes = 0) =>
        new(dia, Guid.Empty, new NovoTrato(Entrada.AddDays(dia - 1), fase, 1, new LeituraDoTrato(cocho, fezes, null, doentes, bebedouro), fator, true, []),
            null, DateTimeOffset.UnixEpoch);

    private static DateOnly Dia(int dia) => Entrada.AddDays(dia - 1);

    [Fact]
    public void PrimeiroTrato_ODoDocumento_24KgDePalmaPorCabeca()
    {
        var s = ServicoTrato.Sugerir(Ciclo(), 1, SoAFinal(), [], Dia(1), null, null, P);

        Assert.Equal(1, s.Dia);
        Assert.True(s.Primeiro);
        Assert.Equal(1m, s.Fator);
        Assert.Equal(380m, s.PesoKg);
        // 2,3% de 380 kg = 8,74 kg de matéria seca por dia
        Assert.Equal(8.74m, s.Dieta.CmsKg);
        var frases = ServicoTrato.NoCocho(s, P, Textos);
        // O documento: ~23,7 kg de palma, ~7,2 de silagem, ~3,0 de milho, ~1,2 de caroço e ~0,3 de ureia com mineral
        Assert.Equal("Hoje coloque 24 kg de palma forrageira, 7 kg de silagem de sorgo, 3 kg de milho grão moído, 1,2 kg de caroço de algodão, " +
            "90 g de ureia pecuária e 180 g de núcleo ou sal mineral por cabeça.", frases[0]);
        Assert.Contains(Textos.TratoPrimeiro, frases);
        // Um animal: sem a linha do lote; dois tratos por dia
        Assert.DoesNotContain(frases, f => f.StartsWith("Para as ", StringComparison.Ordinal));
        Assert.Contains(frases, f => f.StartsWith("Em cada um dos 2 tratos: 12 kg de palma forrageira", StringComparison.Ordinal));
    }

    [Fact]
    public void Lote_DizOTotalDoDia()
    {
        var s = ServicoTrato.Sugerir(Ciclo(30), 30, SoAFinal(), [], Dia(1), null, null, P);

        var frases = ServicoTrato.NoCocho(s, P, Textos);
        Assert.Contains(frases, f => f.StartsWith("Para as 30 cabeças: 715 kg de palma forrageira", StringComparison.Ordinal));
        Assert.Equal(Math.Round(s.Dieta.Itens[0].KgMnLote, 1, MidpointRounding.AwayFromZero), ServicoTrato.Itens(s)[0].KgMnLote);
        Assert.Equal(1L, ServicoTrato.Itens(s)[0].IngredienteId);
    }

    [Theory]
    [InlineData(0, 1.05)]
    [InlineData(1, 1.0)]
    [InlineData(2, 0.95)]
    [InlineData(3, 0.90)]
    [InlineData(4, 0.90)]
    public void LeituraDoCocho_SobeOuDesceAComida(int cocho, double fator)
    {
        var s = ServicoTrato.Sugerir(Ciclo(), 1, SoAFinal(), [T(1, FaseDieta.Terminacao)], Dia(2), cocho, 3, P);

        Assert.Equal((decimal)fator, s.Fator);
        Assert.False(s.Primeiro);
    }

    [Fact]
    public void Fator_VemDoUltimoTratoEFicaNoLimite()
    {
        var s = ServicoTrato.Sugerir(Ciclo(), 1, SoAFinal(), [T(1, FaseDieta.Terminacao, 0.9m)], Dia(2), 0, 3, P);
        Assert.Equal(0.945m, s.Fator);

        var baixo = ServicoTrato.Sugerir(Ciclo(), 1, SoAFinal(), [T(1, FaseDieta.Terminacao, 0.52m)], Dia(2), 4, 3, P);
        Assert.Equal(ServicoTrato.FatorMinimo, baixo.Fator);
    }

    [Fact]
    public void Fase_MudaComPoucaSobraEFezesNormais()
    {
        var historico = new[] { T(1, FaseDieta.Recepcao) };

        // Antes da leitura: a recepção (1 dia) acabou e a adaptação pode começar
        var antes = ServicoTrato.Sugerir(Ciclo(), 1, ComAdaptacao(), historico, Dia(2), null, null, P);
        Assert.Equal(FaseDieta.Recepcao, antes.Fase);
        Assert.Equal(FaseDieta.Adaptacao1, antes.PodeMudarPara);
        Assert.Contains(ServicoTrato.NoCocho(antes, P, Textos), f => f == "Hoje pode começar a etapa \"Adaptação 1\" se sobrar pouco no cocho e as fezes estiverem normais.");

        var mudou = ServicoTrato.Sugerir(Ciclo(), 1, ComAdaptacao(), historico, Dia(2), 1, 3, P);
        Assert.True(mudou.Mudou);
        Assert.Equal(FaseDieta.Adaptacao1, mudou.Fase);
        Assert.Null(mudou.PodeMudarPara);
        Assert.Contains("Hoje a comida muda: começa a etapa \"Adaptação 1\".", ServicoTrato.NoCocho(mudou, P, Textos));

        // Cocho limpo no dia da troca: a comida não sobe junto
        var limpo = ServicoTrato.Sugerir(Ciclo(), 1, ComAdaptacao(), historico, Dia(2), 0, 3, P);
        Assert.Equal(FaseDieta.Adaptacao1, limpo.Fase);
        Assert.Equal(1m, limpo.Fator);
    }

    [Fact]
    public void Fase_EsperaComSobraOuFezesMoles()
    {
        var historico = new[] { T(1, FaseDieta.Recepcao) };

        var sobra = ServicoTrato.Sugerir(Ciclo(), 1, ComAdaptacao(), historico, Dia(2), 2, 3, P);
        Assert.Equal(FaseDieta.Recepcao, sobra.Fase);
        Assert.Equal(MotivoEspera.Cocho, sobra.Espera);
        Assert.Contains(Textos.TratoEsperaCocho, ServicoTrato.NoCocho(sobra, P, Textos));

        var fezes = ServicoTrato.Sugerir(Ciclo(), 1, ComAdaptacao(), historico, Dia(2), 1, 2, P);
        Assert.Equal(FaseDieta.Recepcao, fezes.Fase);
        Assert.Equal(MotivoEspera.Fezes, fezes.Espera);
        Assert.Contains(Textos.TratoEsperaFezes, ServicoTrato.NoCocho(fezes, P, Textos));
    }

    [Fact]
    public void Fase_SoMudaDepoisDosDiasDoPlano_ContadosDesdeOPrimeiroTratoDela()
    {
        // A adaptação 1 começou no dia 3 (a recepção esperou um dia a mais)
        var historico = new[] { T(1, FaseDieta.Recepcao), T(2, FaseDieta.Recepcao), T(3, FaseDieta.Adaptacao1), T(4, FaseDieta.Adaptacao1) };

        var dia7 = ServicoTrato.Sugerir(Ciclo(), 1, ComAdaptacao(), historico, Dia(7), 1, 3, P);
        Assert.Equal(FaseDieta.Adaptacao1, dia7.Fase);
        Assert.False(dia7.Mudou);

        // Cinco dias cumpridos (3 a 7): no dia 8 pode ir para a adaptação 2
        var dia8 = ServicoTrato.Sugerir(Ciclo(), 1, ComAdaptacao(), historico, Dia(8), 1, 3, P);
        Assert.Equal(FaseDieta.Adaptacao2, dia8.Fase);
        Assert.Equal(8, dia8.Dia);
    }

    [Fact]
    public void Historico_SoContaOQueEAntesDoDia()
    {
        // Corrigir o dia 2 não olha o trato do dia 2 nem os de depois
        var historico = new[] { T(1, FaseDieta.Recepcao), T(2, FaseDieta.Adaptacao1, 1.05m), T(3, FaseDieta.Adaptacao1, 1.1m) };

        var s = ServicoTrato.Sugerir(Ciclo(), 1, ComAdaptacao(), historico, Dia(2), 2, 3, P);
        Assert.Equal(FaseDieta.Recepcao, s.Fase);
        Assert.Equal(0.95m, s.Fator);
    }

    [Fact]
    public void Peso_SegueACurvaDaProjecao()
    {
        var s = ServicoTrato.Sugerir(Ciclo(), 1, SoAFinal(), [T(1, FaseDieta.Terminacao)], Dia(11), 1, 3, P);

        // Sem adaptação, 1,2 kg por dia: no dia 11 (10 dias depois da entrada), 392 kg
        Assert.Equal(392m, s.PesoKg);
        Assert.Equal(11, s.Dia);
    }

    [Fact]
    public void Alertas_SobraEFezesPorDiasSeguidos_BebedouroEDoentes()
    {
        static LeituraDoTrato L(int cocho, int fezes, bool bebedouro = true, int doentes = 0) => new(cocho, fezes, null, doentes, bebedouro);

        Assert.Empty(ServicoTrato.Alertas([L(3, 3), L(1, 3)], P, Textos));
        Assert.Equal(["Faz 2 dias seguidos que sobra muita comida no cocho. Veja se o gado está doente e chame o técnico."],
            ServicoTrato.Alertas([L(1, 3), L(3, 3), L(4, 3)], P, Textos));
        Assert.Equal([Frases.Preencher(Textos.TratoAlertaFezes, ("n", 3)), Textos.TratoBebedouro, Textos.TratoDoentes],
            ServicoTrato.Alertas([L(1, 2), L(1, 1), L(1, 2, bebedouro: false, doentes: 2)], P, Textos));
        Assert.Empty(ServicoTrato.Alertas([], P, Textos));
    }

    [Fact]
    public void FatorDigitado_AMateriaSecaQueFoiSobreADoPlano()
    {
        var s = ServicoTrato.Sugerir(Ciclo(10), 10, SoAFinal(), [], Dia(1), null, null, P);
        var alimentos = DietaExemplo().ToDictionary(i => i.Alimento.Id, i => i.Alimento);

        // Os quilos gravados têm uma casa: o fator fica no plano, com a diferença do arredondamento
        var igual = ServicoTrato.FatorDigitado(ServicoTrato.Itens(s), alimentos, s.Dieta.CmsKg, 10);
        Assert.InRange(igual!.Value, 0.995m, 1.005m);
        var metade = ServicoTrato.FatorDigitado([.. ServicoTrato.Itens(s).Select(i => i with { KgMnLote = i.KgMnLote / 2 })], alimentos, s.Dieta.CmsKg, 10);
        Assert.InRange(metade!.Value, 0.495m, 0.505m);
        Assert.Null(ServicoTrato.FatorDigitado([], alimentos, 0m, 10));
    }

    [Fact]
    public void Validar_CamposDoTrato()
    {
        var hoje = Dia(10);
        var erros = ServicoTrato.Validar(Dia(0), Entrada, hoje, null, 6, 31, 30, null, -1m, new Dictionary<long, decimal?> { [1] = -5m });

        Assert.Equal(["Bebedouro", "Cocho", "Data", "Doentes", "Fezes", "Kg[1]", "Sobra"], erros.Keys.Order());
        Assert.Contains("Kg", ServicoTrato.Validar(hoje, Entrada, hoje, 1, 3, 0, 30, true, null, new Dictionary<long, decimal?> { [1] = null, [2] = 0m }).Keys);
        Assert.Empty(ServicoTrato.Validar(hoje, Entrada, hoje, 1, 3, 0, 30, true, null, new Dictionary<long, decimal?>()));
        Assert.Contains("Data", ServicoTrato.Validar(hoje.AddDays(1), Entrada, hoje, 1, 3, 0, 30, true, null, new Dictionary<long, decimal?>()).Keys);
    }
}
