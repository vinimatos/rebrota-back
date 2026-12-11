using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class LinhaDoTempoTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ConfiguracaoGado Configuracao = new();
    private static readonly LinhaDoTempo Linha = new(Frases.Padrao, new ServicoGado(Frases.Padrao, Configuracao), new ServicoGanho(Frases.Padrao, Configuracao));

    private static LoteNaLinha Vacas() => new("Vacas paridas", new(2025, 9, 1),
        [new LoteLocal { Id = 1, AreaNome = "Área aberta", Desde = new(2025, 9, 1), Ate = new(2026, 3, 1) },
         new LoteLocal { Id = 2, AreaNome = "Caatinga", Desde = new(2026, 3, 1) }],
        [new Pesagem(new(2026, 9, 1), 300, 40, 1), new Pesagem(new(2026, 10, 1), 315, 40, 2)],
        [new Suplemento(1, TipoSuplemento.Proteinado, null, 1, 2, new(2026, 8, 1), null)]);

    [Fact]
    public void Montar_AgrupaPorAnoDoMaisNovoParaOMaisAntigo()
    {
        var anos = Linha.Montar([Vacas()], [], [], Hoje);

        Assert.Equal([2026, 2025], anos.Select(a => a.Ano));
        Assert.Contains(anos[1].Eventos, e => e.Texto == "Vacas paridas: Lote criado em Área aberta" && e.Tipo == TipoEventoFazenda.Gado);
        Assert.Equal(anos[0].Eventos.OrderByDescending(e => e.Data).Select(e => e.Data), anos[0].Eventos.Select(e => e.Data));
    }

    [Fact]
    public void Montar_EventosDoGadoPesagemERacao()
    {
        var eventos = Linha.Montar([Vacas()], [], [], Hoje)[0].Eventos;

        Assert.Contains(eventos, e => e is { Tipo: TipoEventoFazenda.Gado, Texto: "Vacas paridas: Lote mudou de área: Caatinga" });
        Assert.Contains(eventos, e => e is { Tipo: TipoEventoFazenda.Pesagem, Texto: "Vacas paridas: Pesagem: 315 kg de média (40 pesados)" });
        Assert.Contains(eventos, e => e is { Tipo: TipoEventoFazenda.Racao, Texto: "Vacas paridas: Mudou a ração: começou proteinado (1 kg por animal por dia)" });
    }

    [Fact]
    public void Montar_ResumoDoAnoComChuvaEGanhoPorDia()
    {
        ChuvaDia[] chuva = [new(new(2026, 2, 1), 35), new(new(2026, 2, 2), 5), new(new(2025, 12, 1), 10)];

        var anos = Linha.Montar([Vacas()], chuva, [], Hoje);

        Assert.Equal(["Em 2026, as chuvas que molharam o chão somaram 40 mm até agora.", "Vacas paridas: de 1 de setembro a 1 de outubro, ganhou 0,5 kg por dia."], anos[0].Resumo);
        Assert.Equal("Em 2025, as chuvas que molharam o chão somaram 10 mm.", anos[1].Resumo[0]);
        Assert.Contains(anos[0].Eventos, e => e is { Tipo: TipoEventoFazenda.Chuva, Texto: "Chuva forte: 35 mm" });
    }

    [Fact]
    public void Montar_PastoQueVerdejouDepoisDaChuva()
    {
        var pulso = new DateOnly(2026, 2, 1);
        var chuva = Enumerable.Range(0, 60).Select(i => new ChuvaDia(new DateOnly(2026, 1, 15).AddDays(i), i == 17 ? 50 : 0)).ToList();
        LeituraPonto[] leituras = [new(pulso.AddDays(-10), 0.20, 0.1), new(pulso.AddDays(12), 0.32, 0.1)];

        var anos = Linha.Montar([], chuva, [new AreaNaLinha("Área aberta", leituras)], Hoje);

        Assert.Contains(anos[0].Eventos, e => e is { Tipo: TipoEventoFazenda.Pasto, Texto: "Área aberta começou a verdejar, 12 dias depois de 50 mm de chuva" });
        Assert.Contains("As áreas verdejaram uma vez depois de chuva.", anos[0].Resumo);
    }

    /// <summary>Todos os dias de um mês (mês completo, como o satélite manda): sem chuva, salvo os dias informados.</summary>
    private static IEnumerable<ChuvaDia> MesInteiro(int ano, int mes, params (int Dia, double Mm)[] chuvas) =>
        Enumerable.Range(1, DateTime.DaysInMonth(ano, mes))
            .Select(d => new ChuvaDia(new DateOnly(ano, mes, d), chuvas.FirstOrDefault(c => c.Dia == d).Mm));

    [Fact]
    public void Montar_ChuvaDeCadaMesComAMediaDosAnosAnteriores()
    {
        // Março completo: 2024 = 62 mm; 2025 = 124 mm (média 93); 2026 = 31 mm que molharam e 2 mm de garoa
        var chuva = MesInteiro(2024, 3, (1, 30), (2, 32)).Concat(MesInteiro(2025, 3, (1, 60), (2, 64)))
            .Concat(MesInteiro(2026, 3, (1, 31), (3, 2))).ToList();

        var anos = Linha.Montar([], chuva, [], Hoje);
        var marco = anos[0].Chuva[2];

        Assert.Equal(12, anos[0].Chuva.Count);
        Assert.Equal(31, marco.Mm);
        Assert.Equal(2, marco.Garoa);
        Assert.False(marco.Parcial);
        Assert.Equal(93, marco.Media);
        Assert.Equal(2, marco.AnosNaMedia);
        Assert.Null(anos[0].Chuva[3].Mm);
        // O ano mais antigo não tem com quem comparar
        Assert.Null(anos[^1].Chuva[2].Media);
        Assert.Equal(["Em março de 2026, as chuvas que molharam o chão somaram 31 mm.",
            "Mais 2 mm de garoa (dias com menos de 5 mm), que quase não molha o chão.",
            "Choveu menos que a média de março dos anos anteriores (93 mm)."], anos[0].ResumoDo(3));
    }

    [Fact]
    public void Montar_MesIncompletoNaoEntraNaMediaENaoSeCompara()
    {
        // 2025: só 3 dias de pluviômetro em março (mês incompleto); 2026: mês em curso (novembro)
        ChuvaDia[] chuva = [new(new(2025, 3, 5), 40), new(new(2025, 3, 6), 10), new(new(2025, 3, 7), 5),
            .. MesInteiro(2025, 11, (1, 90)), new(new(2026, 3, 1), 12), new(new(2026, 11, 2), 8)];

        var ano = Linha.Montar([], chuva, [], Hoje)[0];

        Assert.Null(ano.Chuva[2].Media);
        Assert.True(ano.Chuva[10].Parcial);
        Assert.Equal(["Em novembro de 2026, as chuvas que molharam o chão somaram 8 mm até agora.",
            "Nos anos anteriores, a chuva que molhou o chão em novembro foi de 90 mm em média."], ano.ResumoDo(11));
        Assert.Equal("Sem dados de chuva em dezembro de 2026.", ano.ResumoDo(12)[0]);
    }

    [Fact]
    public void EventosDo_FiltraPeloMesESemMesDevolveOAnoInteiro()
    {
        var ano = Linha.Montar([Vacas()], [], [], Hoje)[0];

        Assert.All(ano.EventosDo(9), e => Assert.Equal(9, e.Data.Month));
        Assert.Contains(ano.EventosDo(10), e => e.Tipo == TipoEventoFazenda.Pesagem);
        Assert.Equal(ano.Eventos, ano.EventosDo(null));
        Assert.Equal(ano.Resumo, ano.ResumoDo(null));
        // O ganho do período (setembro a outubro) aparece nos dois meses, não em agosto
        Assert.Contains(ano.ResumoDo(9), f => f.StartsWith("Vacas paridas: de 1 de setembro", StringComparison.Ordinal));
        Assert.DoesNotContain(ano.ResumoDo(8), f => f.StartsWith("Vacas paridas", StringComparison.Ordinal));
    }

    [Fact]
    public void Montar_AtividadeComCategoriaEAntesEDepois()
    {
        var lote = Vacas() with { };
        var comEdicao = new LoteNaLinha(lote.Nome, lote.CriadoEm, lote.Locais, lote.Pesagens, lote.Suplementos)
        {
            Alteracoes = [new AlteracaoLote(new(2026, 11, 2), "quantidade", "40", "38")],
            Lote = new Lote { Nome = "Vacas paridas" },
        };
        var juncao = new JuncaoArea { NomeA = "Manga 1", NomeB = "Manga 2", NomeNova = "Manga grande", Data = new(2026, 10, 5) };

        var eventos = Linha.Montar([comEdicao], [], [], Hoje, juncoes: [juncao])[0].Eventos;

        var edicao = Assert.Single(eventos, e => e.Atividade == TipoAtividade.LoteAlterado);
        Assert.Equal(("Vacas paridas", "Quantidade mudou", "40", "38"), (edicao.Lote, edicao.Descricao, edicao.Antes, edicao.Depois));
        Assert.Equal(CategoriaAtividade.Rebanho, edicao.Atividade!.Value.Categoria());
        var cerca = Assert.Single(eventos, e => e.Atividade == TipoAtividade.CercaTirada);
        Assert.Equal(("Manga 1 e Manga 2", "Manga grande", CategoriaAtividade.Pastos), (cerca.Antes, cerca.Depois, cerca.Atividade!.Value.Categoria()));
        Assert.Contains(eventos, e => e is { Atividade: TipoAtividade.Pesagem, Descricao: "Pesagem: 315 kg de média (40 pesados)" });
        Assert.Equal("Cerca tirada", Frases.Padrao.LinhaDoTempo.Nome(TipoAtividade.CercaTirada));
        Assert.Equal("Pastos", Frases.Padrao.LinhaDoTempo.Nome(CategoriaAtividade.Pastos));
    }

    [Fact]
    public void Montar_ChuvaFortePastoNaoSaoAtividade()
    {
        ChuvaDia[] chuva = [new(new(2026, 2, 1), 35)];

        var eventos = Linha.Montar([], chuva, [], Hoje)[0].Eventos;

        Assert.All(eventos, e => Assert.Null(e.Atividade));
    }

    [Fact]
    public void Montar_ResumoDoClimaSemOGanhoDePeso()
    {
        ChuvaDia[] chuva = [new(new(2026, 2, 1), 35), new(new(2026, 9, 2), 12)];

        var ano = Linha.Montar([Vacas()], chuva, [], Hoje)[0];

        Assert.Equal(["Em 2026, as chuvas que molharam o chão somaram 47 mm até agora."], ano.ResumoClima);
        Assert.DoesNotContain(ano.ResumoClimaDo(9), f => f.StartsWith("Vacas paridas", StringComparison.Ordinal));
        Assert.Equal(ano.ResumoDo(9).Where(f => !f.StartsWith("Vacas paridas", StringComparison.Ordinal)), ano.ResumoClimaDo(9));
        var ganho = Assert.Single(ano.Ganhos);
        Assert.Equal(("Vacas paridas", new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1)), (ganho.Lote, ganho.Inicio, ganho.Fim));
        Assert.Equal("Vacas paridas: de 1 de setembro a 1 de outubro, ganhou 0,5 kg por dia.", ganho.Texto);
    }
}
