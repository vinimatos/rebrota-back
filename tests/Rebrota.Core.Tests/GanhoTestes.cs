using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class GanhoTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 15);
    private static readonly ServicoGanho Servico = new(Frases.Padrao, new ConfiguracaoGado());

    private static Pesagem P(int mes, int dia, decimal peso, int ano = 2026) => new(new DateOnly(ano, mes, dia), peso, 40);

    private static Suplemento S(long id, TipoSuplemento tipo, string? nome, decimal kgDia, decimal? preco, DateOnly desde, DateOnly? ate = null) =>
        new(id, tipo, nome, kgDia, preco, desde, ate);

    [Fact]
    public void Ganho_DuasPesagens()
    {
        // 30 dias, 15 kg: 0,5 kg por dia
        var ganho = Servico.GanhoRecente([P(9, 1, 300m), P(10, 1, 315m)])!;

        Assert.Equal(30, ganho.Dias);
        Assert.Equal(15m, ganho.GanhoKg);
        Assert.Equal(0.5m, ganho.GanhoPorDia);
        Assert.Equal("De 1 de setembro a 1 de outubro, cada animal deste lote ganhou 0,5 kg por dia.", Servico.FraseGanho(ganho, Hoje));
    }

    [Fact]
    public void Ganho_TresPesagensUsaAsDuasMaisRecentes()
    {
        var ganho = Servico.GanhoRecente([P(8, 1, 280m), P(9, 1, 300m), P(10, 1, 312m)])!;

        Assert.Equal(new DateOnly(2026, 9, 1), ganho.Inicio);
        Assert.Equal(0.4m, ganho.GanhoPorDia);
    }

    [Fact]
    public void Ganho_TerceiraPesagemPertoDemaisPulaParaAAnteriorComIntervalo()
    {
        // 1/10 está a 10 dias de 11/10: o início vira 1/9
        var ganho = Servico.GanhoRecente([P(9, 1, 300m), P(10, 1, 315m), P(10, 11, 320m)])!;

        Assert.Equal(new DateOnly(2026, 9, 1), ganho.Inicio);
        Assert.Equal(new DateOnly(2026, 10, 11), ganho.Fim);
    }

    [Fact]
    public void Ganho_IntervaloCurtoDevolveSemDado()
    {
        var ganho = Servico.GanhoRecente([P(10, 1, 300m), P(10, 10, 305m)]);

        Assert.Null(ganho);
        Assert.Equal("Pese o lote mais uma vez para ver quanto ele está ganhando por dia.", Servico.FraseGanho(ganho, Hoje));
    }

    [Fact]
    public void Ganho_UmaPesagemSoDevolveSemDado()
    {
        Assert.Null(Servico.GanhoRecente([P(10, 1, 300m)]));
        Assert.Null(Servico.GanhoRecente([]));
    }

    [Fact]
    public void Ganho_IntervaloMinimoVemDaConfiguracao()
    {
        var servico = new ServicoGanho(Frases.Padrao, new ConfiguracaoGado { IntervaloMinimoPesagemDias = 7 });
        Assert.NotNull(servico.GanhoRecente([P(10, 1, 300m), P(10, 10, 305m)]));
    }

    [Fact]
    public void Ganho_PerdaDePesoViraFraseDePerda()
    {
        var ganho = Servico.GanhoRecente([P(9, 1, 300m), P(10, 1, 291m)]);

        Assert.Equal("De 1 de setembro a 1 de outubro, cada animal deste lote perdeu 0,3 kg por dia.", Servico.FraseGanho(ganho, Hoje));
    }

    [Fact]
    public void Periodos_UmAtrasDoOutroComIntervaloMinimo()
    {
        var periodos = Servico.Periodos([P(8, 1, 280m), P(8, 5, 281m), P(9, 1, 300m), P(10, 1, 315m)]);

        Assert.Equal(2, periodos.Count);
        Assert.Equal((new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 1)), (periodos[0].Inicio, periodos[0].Fim));
        Assert.Equal((new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1)), (periodos[1].Inicio, periodos[1].Fim));
    }

    [Fact]
    public void Custo_UmaRacaoNoPeriodoTodo()
    {
        // 30 dias × 1 kg × R$ 2,00 = R$ 60 por animal; ganhou 15 kg = 0,5 arroba → R$ 120 por arroba
        var periodo = new GanhoNoPeriodo(new(2026, 9, 1), new(2026, 10, 1), 300m, 315m);
        var custo = Servico.CustoPorArroba(periodo, [S(1, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 8, 1))]);

        Assert.Equal(120m, custo);
        Assert.Equal("Custo para ganhar uma arroba, só com a ração: R$ 120,00.", Servico.FraseCusto(custo!.Value));
    }

    [Fact]
    public void Custo_TrocaDeRacaoNoMeioDoPeriodo()
    {
        // 1/9 a 16/9: 15 dias × 1 kg × R$ 2,00 = R$ 30; 16/9 a 1/10: 15 dias × 2 kg × R$ 1,50 = R$ 45
        // R$ 75 por animal, ganhou 30 kg = 1 arroba → R$ 75 por arroba
        var periodo = new GanhoNoPeriodo(new(2026, 9, 1), new(2026, 10, 1), 300m, 330m);
        Suplemento[] suplementos =
        [
            S(1, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 8, 1), new(2026, 9, 16)),
            S(2, TipoSuplemento.ProteicoEnergetico, null, 2m, 1.5m, new(2026, 9, 16)),
        ];

        Assert.Equal(75m, Servico.CustoPorArroba(periodo, suplementos));
    }

    [Fact]
    public void Custo_RegistroForaDoPeriodoNaoEntra()
    {
        var periodo = new GanhoNoPeriodo(new(2026, 9, 1), new(2026, 10, 1), 300m, 315m);
        Suplemento[] suplementos =
        [
            S(1, TipoSuplemento.Racao, null, 5m, null, new(2026, 6, 1), new(2026, 8, 1)),
            S(2, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 8, 1)),
        ];

        Assert.Equal(120m, Servico.CustoPorArroba(periodo, suplementos));
    }

    [Fact]
    public void Custo_SuplementoSemPrecoNaoGeraCusto()
    {
        var periodo = new GanhoNoPeriodo(new(2026, 9, 1), new(2026, 10, 1), 300m, 315m);
        Suplemento[] suplementos =
        [
            S(1, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 8, 1)),
            S(2, TipoSuplemento.SalMineral, null, 0.1m, null, new(2026, 8, 1)),
        ];

        Assert.Null(Servico.CustoPorArroba(periodo, suplementos));
        Assert.True(ServicoGanho.FaltaPreco(periodo, suplementos));
    }

    [Fact]
    public void Custo_SemGanhoOuSemRacaoNaoGeraCusto()
    {
        var parado = new GanhoNoPeriodo(new(2026, 9, 1), new(2026, 10, 1), 300m, 300m);
        var ganhou = new GanhoNoPeriodo(new(2026, 9, 1), new(2026, 10, 1), 300m, 315m);

        Assert.Null(Servico.CustoPorArroba(parado, [S(1, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 8, 1))]));
        Assert.Null(Servico.CustoPorArroba(ganhou, []));
    }

    [Fact]
    public void Custo_KgPorArrobaVemDaConfiguracao()
    {
        var servico = new ServicoGanho(Frases.Padrao, new ConfiguracaoGado { KgPorArroba = 15m });
        var periodo = new GanhoNoPeriodo(new(2026, 9, 1), new(2026, 10, 1), 300m, 315m);

        // R$ 60 por animal; 15 kg = 1 arroba de 15 kg
        Assert.Equal(60m, servico.CustoPorArroba(periodo, [S(1, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 8, 1))]));
    }

    [Fact]
    public void Comparacao_DuasRacoesDoMesmoLote()
    {
        // Proteinado de 1/7 a 1/9: 0,2 kg/dia; Boi Forte de 1/9 em diante: 0,5 kg/dia
        Pesagem[] pesagens = [P(7, 1, 280m), P(8, 1, 286m), P(9, 1, 292m), P(10, 1, 307m)];
        Suplemento[] suplementos =
        [
            S(1, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 7, 1), new(2026, 9, 1)),
            S(2, TipoSuplemento.ProteicoEnergetico, "Boi Forte", 2m, 1.5m, new(2026, 9, 1)),
        ];

        Assert.Equal("Com a ração Boi Forte, o animal ganhou mais por dia do que com proteinado.",
            Servico.Comparacao(pesagens, suplementos, []));
    }

    [Fact]
    public void Comparacao_RacoesDadasAoMesmoTempoNaoSeComparam()
    {
        Pesagem[] pesagens = [P(8, 1, 280m), P(9, 1, 292m), P(10, 1, 307m)];
        Suplemento[] suplementos =
        [
            S(1, TipoSuplemento.SalMineral, null, 0.1m, 3m, new(2026, 8, 1)),
            S(2, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 8, 1)),
        ];

        Assert.Null(Servico.Comparacao(pesagens, suplementos, []));
    }

    [Fact]
    public void Comparacao_SemDoisPeriodosComDadoNaoDizNada()
    {
        Pesagem[] pesagens = [P(9, 1, 292m), P(10, 1, 307m)];
        Suplemento[] suplementos =
        [
            S(1, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 7, 1), new(2026, 9, 1)),
            S(2, TipoSuplemento.ProteicoEnergetico, null, 2m, 1.5m, new(2026, 9, 1)),
        ];

        Assert.Null(Servico.Comparacao(pesagens, suplementos, []));
    }

    [Fact]
    public void Comparacao_ComLoteParecidoQuandoOProprioNaoTemOutroPeriodo()
    {
        Pesagem[] meus = [P(9, 1, 292m), P(10, 1, 307m)];
        Suplemento[] minhaRacao = [S(1, TipoSuplemento.ProteicoEnergetico, "Boi Forte", 2m, 1.5m, new(2026, 9, 1))];
        var outro = new OutroLote("Garrotes de cima", [P(9, 1, 250m), P(10, 1, 256m)],
            [S(9, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 8, 1))]);

        Assert.Equal("Com a ração Boi Forte, o animal ganhou mais por dia do que com proteinado, no lote Garrotes de cima.",
            Servico.Comparacao(meus, minhaRacao, [outro]));
    }

    [Fact]
    public void Referencia_ComPesoDoLote()
    {
        Assert.Equal("Proteico-energético: perto de 0,3% a 0,5% do peso vivo por dia, cerca de 1,2 a 2 kg por animal de 400 kg.",
            Servico.Referencia(TipoSuplemento.ProteicoEnergetico, 400m));
        Assert.Equal("Proteinado: perto de 0,1% do peso vivo por dia.", Servico.Referencia(TipoSuplemento.Proteinado, null));
        Assert.Null(Servico.Referencia(TipoSuplemento.Palma, 400m));
    }

    [Fact]
    public void Historico_PesagemEMudancaDeRacao()
    {
        var eventos = Servico.Historico([P(9, 1, 300m)],
            [S(1, TipoSuplemento.Proteinado, null, 1m, 2m, new(2026, 8, 1), new(2026, 9, 16))]);

        Assert.Contains(new EventoLote(new(2026, 9, 1), TipoEventoLote.Pesagem, "Pesagem: 300 kg de média (40 pesados)"), eventos);
        Assert.Contains(new EventoLote(new(2026, 8, 1), TipoEventoLote.MudouARacao, "Mudou a ração: começou proteinado (1 kg por animal por dia)"), eventos);
        Assert.Contains(new EventoLote(new(2026, 9, 16), TipoEventoLote.MudouARacao, "Mudou a ração: parou proteinado"), eventos);
    }
}
