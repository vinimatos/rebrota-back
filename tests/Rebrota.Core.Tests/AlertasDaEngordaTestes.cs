using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// A engorda na autonomia e nos alertas, sem banco: o que o lote come dia a dia (trato lançado ou o que o app falaria),
/// a baixa no estoque sem contar duas vezes com o "O que ele come", a água do lote no curral e os três alertas do
/// documento (água para menos de 15 dias, comida que acaba antes da saída e preço abaixo do que empata), com a frase
/// "A água do açude dá para mais 12 dias.".
/// </summary>
public class AlertasDaEngordaTestes
{
    private static readonly FrasesConfinamento Textos = Frases.Padrao.Confinamento;
    private static readonly ParametrosConfinamento P = ParametrosConfinamento.Padrao;
    private static readonly DateOnly Entrada = new(2026, 10, 1);
    private static readonly DateOnly Hoje = new(2026, 10, 11);
    private static readonly Guid Lote = Guid.NewGuid();
    private static readonly ProdutoRacao Palma = new(TipoSuplemento.Palma, null);
    private static readonly ProdutoRacao Milho = new(TipoSuplemento.Racao, "Milho");
    private static readonly ProdutoRacao Sal = new(TipoSuplemento.SalMineral, null);
    private static readonly Dictionary<long, ProdutoRacao> Produtos = new() { [1] = Palma, [2] = Milho };

    private static AlimentoNaDieta Alimento(long id, string nome, ClasseIngrediente classe, decimal ms, decimal preco) =>
        new(nome, classe, false, false, new ComposicaoIngrediente(ms, 9m, 80m, 30m, 3m), preco, id);

    private static readonly AlimentoNaDieta PalmaNaDieta = Alimento(1, "Palma forrageira", ClasseIngrediente.Palma, 10m, 0.10m);
    private static readonly AlimentoNaDieta MilhoNaDieta = Alimento(2, "Milho grão moído", ClasseIngrediente.Concentrado, 88m, 1.20m);
    private static readonly AlimentoNaDieta Bagaco = Alimento(3, "Bagaço de cana", ClasseIngrediente.Volumoso, 50m, 0.05m);

    /// <summary>Cinco dias de adaptação com pouco milho e a dieta final com metade de milho na matéria seca.</summary>
    private static readonly List<FasePlanejada> Fases =
    [
        new(FaseDieta.Adaptacao1, 5, [new ItemDieta(PalmaNaDieta, 80m), new ItemDieta(MilhoNaDieta, 20m)]),
        new(FaseDieta.Terminacao, null, [new ItemDieta(PalmaNaDieta, 50m), new ItemDieta(MilhoNaDieta, 50m)]),
    ];

    /// <summary>20 garrotes de 380 kg, 1,4 kg por dia até 500 kg (86 dias), com reposição e diária para a margem.</summary>
    private static DadosCiclo Dados() =>
        new("Garrotes da seca", Lote, null, ModalidadeCiclo.Terminacao, CategoriaCotacao.BoiGordo, 20, 380m, Entrada, 1.4m, 500m, null, null, 3000m, 15m, null);

    private static EngordaNaConta Engorda(StatusCiclo status = StatusCiclo.Andamento, IReadOnlyList<Trato>? tratos = null, DateOnly? encerrada = null,
        IReadOnlyList<FasePlanejada>? fases = null)
    {
        var ciclo = new CicloConfinamento(Guid.NewGuid(), Guid.NewGuid(), Dados(), status, "Garrotes", "Curral 1", [], DateTimeOffset.UnixEpoch)
        {
            EncerradoEm = encerrada,
        };
        var projecao = ServicoProjecao.Projetar(ciclo.Dados, fases ?? Fases, P, null, null);
        return new(ciclo, 20, fases ?? Fases, tratos ?? [], null, projecao.DataSaida);
    }

    private static Trato Lancado(DateOnly dia, FaseDieta fase, params ItemDoTrato[] itens) =>
        new(1, Guid.Empty, new NovoTrato(dia, fase, 20, new LeituraDoTrato(1, 3, null, 0, true), 1m, false, itens), "Zé", DateTimeOffset.UnixEpoch);

    private static decimal Kg(IEnumerable<ItemDoTrato> itens, long alimento) => itens.Where(i => i.IngredienteId == alimento).Sum(i => i.KgMnLote);

    [Fact]
    public void Dias_OLancadoValeEOSemTratoSegueAsFasesDoPlano()
    {
        var engorda = Engorda(tratos: [Lancado(Entrada.AddDays(2), FaseDieta.Adaptacao1, new ItemDoTrato(1, 700m), new ItemDoTrato(2, 20m))]);
        var dias = ServicoComidaDaEngorda.Dias(engorda, P, Entrada.AddDays(8));

        Assert.Equal(8, dias.Count);
        Assert.Equal((true, 700m, 20m), (dias[2].Lancado, Kg(dias[2].Itens, 1), Kg(dias[2].Itens, 2)));
        // O primeiro dia é o que o app falaria no primeiro trato
        var primeiro = ServicoTrato.Itens(ServicoTrato.Sugerir(engorda.Ciclo.Dados, 20, Fases, [], Entrada, 1, 3, P));
        Assert.Equal(primeiro, dias[0].Itens);
        Assert.False(dias[0].Lancado);
        // Cumpridos os cinco dias da adaptação com o cocho na meta, a dieta final entra: o milho sobe
        Assert.True(Kg(dias[5].Itens, 2) > 2 * Kg(dias[4].Itens, 2));
        Assert.Equal(Kg(dias[3].Itens, 2), Kg(dias[4].Itens, 2), 0);
    }

    [Fact]
    public void NoEstoque_OQueJaComeuSaiDoDeposito_EOTratoTomaOLugarDoQueEleCome()
    {
        var hojeLancado = Lancado(Hoje, FaseDieta.Terminacao, new ItemDoTrato(1, 800m), new ItemDoTrato(2, 90m), new ItemDoTrato(3, 50m));
        var engorda = Engorda(tratos: [hojeLancado]);
        var consumos = new List<ConsumoRacao>
        {
            new(Palma, 30m, 20, new DateOnly(2026, 9, 1), null, Lote),
            new(Sal, 0.1m, 20, new DateOnly(2026, 9, 1), null, Lote),
            new(Palma, 25m, 10, new DateOnly(2026, 9, 1), null, Guid.NewGuid()),
        };
        var (novos, saidas) = ServicoComidaDaEngorda.NoEstoque(consumos, [], [engorda], Produtos, P, Hoje);

        // A palma do "O que ele come" do lote vale só até a entrada; o sal (fora da dieta) e o outro lote continuam
        Assert.Contains(novos, c => c.LoteId == Lote && c.Produto == Palma && c.Ate == Entrada);
        Assert.Contains(novos, c => c.LoteId == Lote && c.Produto == Sal && c.Ate is null);
        Assert.Contains(novos, c => c.LoteId != Lote && c.Produto == Palma && c.Ate is null);
        // Daqui para a frente o lote come o trato de hoje (o bagaço não está ligado ao estoque: fica fora)
        Assert.Equal(800m, novos.Single(c => c.LoteId == Lote && c.Produto == Palma && c.Desde == Hoje).KgDiaPorAnimal * 20);
        Assert.Equal(90m, novos.Single(c => c.LoteId == Lote && c.Produto == Milho && c.Desde == Hoje).KgDiaPorAnimal * 20);

        // Saiu do depósito: dez dias antes de hoje (o que o app falaria) e o trato de hoje, lançado
        var dias = ServicoComidaDaEngorda.Dias(engorda, P, Hoje);
        Assert.Equal(11, saidas.Select(s => s.Data).Distinct().Count());
        Assert.Equal(dias.Sum(d => Kg(d.Itens, 1)) + 800m, saidas.Where(s => s.Produto == Palma).Sum(s => s.Kg));
        Assert.Equal(dias.Sum(d => Kg(d.Itens, 2)) + 90m, saidas.Where(s => s.Produto == Milho).Sum(s => s.Kg));

        // Na conta do estoque: 30.000 kg de palma comprados antes da entrada
        var estoque = new ServicoEstoque(Frases.Padrao).Calcular([new CompraRacao(1, Palma, 30000m, 3000m, new DateOnly(2026, 9, 25))], [], novos, Hoje, saidas);
        var palma = estoque.Single(s => s.Produto == Palma);
        // O lote comeu 600 kg por dia de 25 de setembro até a entrada (6 dias) e o outro lote 250 kg por dia em 16 dias
        Assert.Equal(Math.Round(30000m - 600m * 6 - 250m * 16 - dias.Sum(d => Kg(d.Itens, 1)) - 800m), palma.SaldoKg);
        Assert.Equal(800m + 250m, palma.ConsumoKgDia);
    }

    [Fact]
    public void NoEstoque_EngordaEncerrada_ComeuAteOFimEOQueEleComeVoltaDepois()
    {
        var fim = new DateOnly(2026, 10, 6);
        var engorda = Engorda(StatusCiclo.Encerrado, encerrada: fim);
        var (novos, saidas) = ServicoComidaDaEngorda.NoEstoque([new(Palma, 30m, 20, new DateOnly(2026, 9, 1), null, Lote)], [], [engorda], Produtos, P, Hoje);

        Assert.Equal([(new DateOnly(2026, 9, 1), (DateOnly?)Entrada), (fim, null)], novos.Select(c => (c.Desde, c.Ate)));
        Assert.Equal(Enumerable.Range(0, 6).Select(d => Entrada.AddDays(d)), saidas.Select(s => s.Data).Distinct().Order());
        Assert.DoesNotContain(novos, c => c.Produto == Milho);
    }

    [Fact]
    public void LoteNoCurral_BebeNaFonteDoCurral_ComOsLitrosDoConfinamento()
    {
        var garrotes = new LoteBebendo(Lote, "Garrotes", 20, 400m);
        var outro = new LoteBebendo(Guid.NewGuid(), "Vacas", 10, 450m);
        var curral = new Curral(Guid.NewGuid(), Guid.NewGuid(), "Curral 1", 20m, 10m, 200m, 20m, false, null, null, null,
            new FonteDoCurral(null, 7, "Cisterna do curral", TipoEstrutura.Cisterna, 16000), null, DateTimeOffset.UnixEpoch,
            [new LoteNoCurral(Lote, "Garrotes", 20, Entrada)]);
        var represa = Guid.NewGuid();

        var (noCurral, represaDoLote, estrutura) = ServicoCurral.BebeNoCurral(garrotes, represa, null, [curral], P);
        Assert.Equal((50m, (Guid?)null, (long?)7), (noCurral.LitrosCabecaDia!.Value, represaDoLote, estrutura));
        Assert.Equal((outro, (Guid?)represa, (long?)null), ServicoCurral.BebeNoCurral(outro, represa, null, [curral], P));
        // Sem fonte marcada no curral, continua bebendo onde o lote bebe
        Assert.Equal(represa, ServicoCurral.BebeNoCurral(garrotes, represa, null, [curral with { Fonte = null }], P).RepresaId);

        // 20 cabeças x 50 litros = 1 m³ por dia, com ou sem ganho de peso (no pasto seriam 400 kg / 450 x 50 litros)
        var agua = new ServicoRepresa(Frases.Padrao, new ConfiguracaoRepresa(), new ConfiguracaoGado());
        Assert.Equal(1.0, agua.ConsumoM3Dia([noCurral]), 6);
        Assert.Equal(1.0, agua.ConsumoM3Dia([noCurral with { GanhoKgDia = 1.4m, DataPeso = Entrada }], Hoje.AddDays(30)), 6);
        Assert.Equal(20 * 400 / 450.0 * 50 / 1000, agua.ConsumoM3Dia([garrotes]), 6);
    }

    [Fact]
    public void AguaDoLote_AFonteDoLote_OuAReservaQuandoAPrincipalAcaba()
    {
        var fazenda = Guid.NewGuid();
        var represa = Guid.NewGuid();
        FonteDaFazenda Fonte(string nome, string link, bool comReserva = false) =>
            new(TipoFonte.Agua, nome, OrigemDado.Produtor, null, null, Hoje.AddDays(10), Hoje.AddDays(12), false, null, null, link, comReserva);
        var entradas = new EntradasAutonomia(fazenda, Hoje, [], [], [], [], [], [],
            [new LoteNaConta(new LoteBebendo(Lote, "Garrotes", 20, 400m), null, 7, represa)]);
        var principal = Fonte("Cisterna do curral", ServicoAutonomia.LinkDaEstrutura(fazenda, 7));
        var reserva = Fonte("Açude", ServicoAutonomia.LinkDaRepresa(fazenda, represa));

        var sem = new AutonomiaDaFazenda(null, principal, [principal, reserva], [], []);
        Assert.Equal("Cisterna do curral", ServicoAlertasDaEngorda.AguaDoLote(sem, entradas, Lote)!.Nome);
        var com = sem with { Fontes = [principal with { ComReserva = true }, reserva] };
        Assert.Equal("Açude", ServicoAlertasDaEngorda.AguaDoLote(com, entradas, Lote)!.Nome);
        Assert.Null(ServicoAlertasDaEngorda.AguaDoLote(com, entradas, Guid.NewGuid()));
    }

    private static FonteDaFazenda Acude(int dias) =>
        new(TipoFonte.Agua, "Açude", OrigemDado.Satelite, null, null, Hoje.AddDays(dias), Hoje.AddDays(dias + 3), false, null, null, "/agua");

    private static SituacaoEstoque Tem(ProdutoRacao produto, decimal kg) => new(produto, kg, 0m, null, null, NivelEstoque.Bom, null, "");

    private static AlertasDaEngorda Avaliar(EngordaNaConta engorda, FonteDaFazenda? agua, IReadOnlyList<SituacaoEstoque> estoque,
        IReadOnlyList<ConsumoRacao>? consumos = null, PrecoDeReferencia? arroba = null, bool dinheiro = true) =>
        ServicoAlertasDaEngorda.Avaliar(engorda, ServicoProjecao.Projetar(engorda.Ciclo.Dados, engorda.Fases, P, arroba, null), "Garrotes", agua, estoque,
            consumos ?? [], Produtos, P, Textos, Hoje, dinheiro);

    [Fact]
    public void Agua_MenosDe15Dias_AlertaGrave_AFraseDoDocumento()
    {
        var engorda = Engorda();
        var muito = new List<SituacaoEstoque> { Tem(Palma, 1_000_000m), Tem(Milho, 1_000_000m) };

        var alerta = Assert.Single(Avaliar(engorda, Acude(12), muito).Alertas);
        Assert.Equal((TipoAlertaEngorda.Agua, true, "Açude"), (alerta.Tipo, alerta.Grave, alerta.Fonte));
        Assert.Equal("A água de Açude dá para mais 12 dias com o lote Garrotes no curral, até 23 de outubro.", alerta.Frase);
        Assert.Equal("A água de Açude dá só para amanhã com o lote Garrotes no curral.", Avaliar(engorda, Acude(1), muito).Alertas[0].Frase);
        Assert.StartsWith("Pela conta, a água de Açude já acabou", Avaliar(engorda, Acude(0), muito).Alertas[0].Frase, StringComparison.Ordinal);
        // 15 dias ou mais, poço, sem fonte: sem alerta (o que falta vai para o técnico)
        Assert.Empty(Avaliar(engorda, Acude(15), muito).Alertas);
        Assert.Empty(Avaliar(engorda, Acude(12) with { NaoAcaba = true, De = null }, muito).Alertas);
        var semFonte = Avaliar(engorda, null, muito);
        Assert.Empty(semFonte.Alertas);
        Assert.Contains(semFonte.Tecnico, l => l.StartsWith("Água: o lote não tem fonte", StringComparison.Ordinal));

        var ponto = Assert.Single(ServicoAlertasDaEngorda.Pontos(Avaliar(engorda, Acude(12), muito), engorda.Ciclo, Textos, Hoje));
        Assert.Equal((RecursoAtencao.Confinamento, 4, engorda.Ciclo.Id, "Garrotes da seca", "Água da engorda"),
            (ponto.Recurso, ponto.Gravidade, ponto.AreaId, ponto.Onde, ponto.Rotulo));
    }

    [Fact]
    public void Comida_AcabaAntesDaSaida_DizQuandoEQuantoFalta()
    {
        var engorda = Engorda();
        var futuro = ServicoComidaDaEngorda.Dias(engorda, P, engorda.Saida).Where(d => d.Dia >= Hoje).ToList();
        var precisaPalma = futuro.Sum(d => Kg(d.Itens, 1));
        var precisaMilho = futuro.Sum(d => Kg(d.Itens, 2));

        // Palma para até a saída e milho para pouco mais de 20 dias: só o milho vira alerta, sem ser grave
        var vinteDias = futuro.Take(20).Sum(d => Kg(d.Itens, 2)) + 1m;
        var alertas = Avaliar(engorda, Acude(200), [Tem(Palma, precisaPalma), Tem(Milho, vinteDias)]);
        var comida = Assert.Single(alertas.Alertas);
        Assert.Equal((TipoAlertaEngorda.Comida, false), (comida.Tipo, comida.Grave));
        var faltam = Math.Ceiling((precisaMilho - vinteDias) / 10m) * 10m;
        Assert.Equal($"Antes da saída do lote, em {Datas.PorExtenso(engorda.Saida, Hoje)}, acaba milho por volta de 31 de outubro " +
            $"(faltam cerca de {Numeros.Kg(faltam)}).", comida.Frase);
        Assert.Contains(alertas.Tecnico, l => l.StartsWith("Palma: ", StringComparison.Ordinal) && l.EndsWith("dá até a saída.", StringComparison.Ordinal));

        // Os outros lotes também comem do mesmo estoque: com eles, a palma acaba antes da saída
        var outros = new List<ConsumoRacao> { new(Palma, 10m, 10, Hoje.AddDays(-30), null, Guid.NewGuid()) };
        Assert.Contains("palma por volta de", Avaliar(engorda, Acude(200), [Tem(Palma, precisaPalma), Tem(Milho, 1_000_000m)], outros).Alertas[0].Frase,
            StringComparison.Ordinal);

        // Acaba em menos de 7 dias: grave; já acabou: a frase diz
        Assert.True(Avaliar(engorda, Acude(200), [Tem(Palma, precisaPalma), Tem(Milho, futuro.Take(3).Sum(d => Kg(d.Itens, 2)))]).Alertas[0].Grave);
        Assert.Contains("milho, que já acabou pela conta", Avaliar(engorda, Acude(200), [Tem(Palma, precisaPalma), Tem(Milho, 0m)]).Alertas[0].Frase,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Comida_AlimentoForaDoEstoque_VaiParaOTecnico()
    {
        var comBagaco = new List<FasePlanejada> { new(FaseDieta.Terminacao, null, [new ItemDieta(PalmaNaDieta, 40m), new ItemDieta(Bagaco, 60m)]) };
        var engorda = Engorda(fases: comBagaco);
        var r = Avaliar(engorda, Acude(200), []);
        Assert.Empty(r.Alertas);
        Assert.Contains(r.Tecnico, l => l.Contains("Sem produto do estoque ligado", StringComparison.Ordinal) && l.Contains("Bagaço de cana", StringComparison.Ordinal));
        Assert.Contains(r.Tecnico, l => l.StartsWith("Palma: sem compra nem contagem", StringComparison.Ordinal));
    }

    private static PrecoDeReferencia Arroba(decimal preco) =>
        new(new Cotacao(1, null, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, null, "Feira de Santana", "feira de santana", "BA", Hoje, preco,
            OrigemCotacao.Manual, "Teste", null, null, DateTimeOffset.UnixEpoch), 0, false);

    [Fact]
    public void Margem_PrecoAbaixoDoQueEmpata_GraveMaisDe10PorCentoAbaixo()
    {
        var engorda = Engorda();
        var muito = new List<SituacaoEstoque> { Tem(Palma, 1_000_000m), Tem(Milho, 1_000_000m) };
        var equilibrio = ServicoProjecao.Projetar(engorda.Ciclo.Dados, Fases, P, Arroba(300m), null).PrecoEquilibrio!.Value;

        Assert.Empty(Avaliar(engorda, Acude(200), muito, arroba: Arroba(equilibrio + 5m)).Alertas);
        var abaixo = Assert.Single(Avaliar(engorda, Acude(200), muito, arroba: Arroba(equilibrio * 0.95m)).Alertas);
        Assert.Equal((TipoAlertaEngorda.Margem, false), (abaixo.Tipo, abaixo.Grave));
        Assert.Equal($"No preço de hoje, {ServicoProjecao.Redondo(equilibrio * 0.95m, 1)} a arroba, a engorda não se paga: o preço que empata é " +
            $"{ServicoProjecao.Redondo(equilibrio, 1)} a arroba.", abaixo.Frase);
        Assert.True(Avaliar(engorda, Acude(200), muito, arroba: Arroba(equilibrio * 0.85m)).Alertas[0].Grave);
        // O vaqueiro não vê dinheiro; sem cotação, sem conta
        Assert.Empty(Avaliar(engorda, Acude(200), muito, arroba: Arroba(equilibrio * 0.85m), dinheiro: false).Alertas);
        Assert.Empty(Avaliar(engorda, Acude(200), muito).Alertas);
    }

    [Fact]
    public void Ganho_AbaixoDoPlano_DizOsDiasAMaisEAsDiarias()
    {
        var engorda = Engorda();
        var muito = new List<SituacaoEstoque> { Tem(Palma, 1_000_000m), Tem(Milho, 1_000_000m) };
        // Pesados no dia 40 com 424 kg: 1,1 kg por dia; faltam 76 kg, 70 dias nesse ritmo (o dia 110, o plano era o 86)
        var ganho = ServicoGanhoDoCiclo.Medir(Dados(), Fases, P, [new Pesagem(Entrada.AddDays(40), 424m, 20, 1)], Entrada.AddDays(40));
        var planejada = ServicoProjecao.Projetar(Dados(), Fases, P, null, null);
        var refeita = ServicoProjecao.Projetar(ganho.Ajustado!, Fases, P, null, null);
        AlertasDaEngorda Com(bool dinheiro) => ServicoAlertasDaEngorda.Avaliar(engorda, refeita, "Garrotes", Acude(200), muito, [], Produtos, P, Textos, Hoje,
            dinheiro, ganho, planejada);

        var alerta = Assert.Single(Com(true).Alertas);
        Assert.Equal((TipoAlertaEngorda.Ganho, false), (alerta.Tipo, alerta.Grave));
        var dias = refeita.Dias - planejada.Dias;
        Assert.Equal(24, dias);
        // 24 dias × 20 cabeças = 480 diárias a R$ 15
        Assert.StartsWith("O lote está ganhando 1,1 kg por dia, e o plano era ", alerta.Frase, StringComparison.Ordinal);
        Assert.Contains("precisa de mais 24 dias no curral", alerta.Frase, StringComparison.Ordinal);
        Assert.EndsWith(": 480 diárias, cerca de R$ 7.200.", alerta.Frase, StringComparison.Ordinal);
        Assert.Contains(Com(true).Tecnico, l => l.StartsWith("Ganho abaixo do plano", StringComparison.Ordinal));
        // O vaqueiro vê os dias, sem os reais
        var vaqueiro = Assert.Single(Com(false).Alertas);
        Assert.Contains("24 dias", vaqueiro.Frase, StringComparison.Ordinal);
        Assert.DoesNotContain("R$", vaqueiro.Frase, StringComparison.Ordinal);
        // Sem o ganho medido, sem o alerta; e a frase do peso não repete o "ganhando menos que o plano"
        Assert.Empty(Avaliar(engorda, Acude(200), muito).Alertas);
        Assert.DoesNotContain(ServicoGanhoDoCiclo.Frases(ganho, Dados(), refeita, Textos, Hoje, comAlerta: true),
            f => f.StartsWith("Está ganhando menos que o plano", StringComparison.Ordinal));
    }

    [Fact]
    public void Ganho_SaidaPorData_DizOsQuilosAMenosEOValor()
    {
        var dados = Dados() with { PesoAlvoKg = null, DataSaida = Entrada.AddDays(86) };
        var ganho = ServicoGanhoDoCiclo.Medir(dados, Fases, P, [new Pesagem(Entrada.AddDays(40), 424m, 20, 1)], Entrada.AddDays(40));
        var planejada = ServicoProjecao.Projetar(dados, Fases, P, Arroba(300m), null);
        var refeita = ServicoProjecao.Projetar(ganho.Ajustado!, Fases, P, Arroba(300m), null);

        var atraso = ServicoGanhoDoCiclo.Atraso(ganho, dados, planejada, refeita)!;
        Assert.Equal(0, atraso.DiasAMais);
        Assert.Equal(Math.Round((planejada.PesoFinalKg - refeita.PesoFinalKg) * 20, 0), atraso.KgAMenos);
        Assert.True(atraso.KgAMenos > 0);
        Assert.Equal(Math.Round((planejada.Hoje!.ReceitaCabeca - refeita.Hoje!.ReceitaCabeca) * 20, 2), atraso.ValorAMenos);
        Assert.Contains("a menos na venda", ServicoAlertasDaEngorda.FraseDoAtraso(atraso, Textos, Hoje, true), StringComparison.Ordinal);
    }

    [Fact]
    public void SoEngordaEmAndamento_TemAlerta_EOGraveVemPrimeiro()
    {
        var pouco = new List<SituacaoEstoque> { Tem(Palma, 1_000_000m), Tem(Milho, 10m) };
        Assert.Same(AlertasDaEngorda.Nenhum, Avaliar(Engorda(StatusCiclo.Encerrado, encerrada: Hoje), Acude(2), pouco));
        var tudo = Avaliar(Engorda(), Acude(20), pouco, arroba: Arroba(100m));
        Assert.Equal([TipoAlertaEngorda.Comida, TipoAlertaEngorda.Margem], tudo.Alertas.Select(a => a.Tipo));
        Assert.All(tudo.Alertas, a => Assert.True(a.Grave));
        Assert.DoesNotContain(tudo.Alertas, a => a.Frase.Contains("MS", StringComparison.Ordinal) || a.Frase.Contains('%'));
    }
}
