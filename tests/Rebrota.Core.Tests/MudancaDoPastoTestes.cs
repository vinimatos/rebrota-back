using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class MudancaDoPastoTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 21);
    private static readonly DateOnly De = new(2026, 11, 8);
    private static readonly DateOnly Ate = new(2026, 11, 20);
    private static readonly Guid Fazenda = Guid.NewGuid();
    private static readonly ServicoMudancaDoPasto Regra = new();

    private static AreaParaComparar Area(string nome, double antes, double depois, TipoArea tipo = TipoArea.Pasto,
        IReadOnlyList<FaixaMes>? faixas = null, bool depoisValida = true) =>
        new(Guid.NewGuid(), nome, tipo, [new LeituraPonto(De, antes, 0.1), new LeituraPonto(Ate, depois, 0.1, depoisValida)], faixas ?? []);

    private static FaixaMes Novembro(double p25, double p75) =>
        new(Indice.Ndvi, 11, p25, (p25 + p75) / 2, p75, p25 - 0.05, p75 + 0.05, new Dictionary<int, double> { [2025] = p25 });

    private static readonly IReadOnlyList<ChuvaDia> ChuvaDe46 =
        [.. Enumerable.Range(9, 12).Select(d => new ChuvaDia(new(2026, 11, d), d switch { 11 => 10, 13 => 22, 15 => 8, 17 => 6, _ => 0 }))];

    [Theory]
    [InlineData(0.20, Mudanca.BemMaisVerde)]
    [InlineData(0.15, Mudanca.BemMaisVerde)]
    [InlineData(0.08, Mudanca.MaisVerde)]
    [InlineData(0.079, Mudanca.Parecido)]
    [InlineData(0.05, Mudanca.Parecido)]
    [InlineData(-0.05, Mudanca.Parecido)]
    [InlineData(-0.08, Mudanca.MaisSeco)]
    [InlineData(-0.15, Mudanca.BemMaisSeco)]
    public void Classificar_PelasFaixas(double diferenca, Mudanca esperada) =>
        Assert.Equal(esperada, ServicoMudancaDoPasto.Classificar(diferenca));

    [Fact]
    public void Comparar_ResumoContaOsPastosEDizAChuva()
    {
        var areas = new[] { Area("Baixa", 0.20, 0.40), Area("Piquete 3", 0.20, 0.30), Area("Curral", 0.20, 0.22), Area("Alto", 0.30, 0.20) };

        var c = Regra.Comparar(areas, ChuvaDe46, null, De, Ate, Hoje);

        Assert.Equal(12, c.Dias);
        Assert.Equal("Em 12 dias, com 46 mm de chuva, 2 dos 4 pastos ficaram mais verdes. 1 ficou parecido e 1 ficou mais seco.", c.Resumo);
        Assert.Equal("Choveu 46 mm entre as duas fotos, em 4 dias de chuva. A maior foi de 22 mm, em 13 de novembro.", c.FraseChuva);
        Assert.Equal(["Baixa", "Piquete 3", "Curral", "Alto"], c.Pastos.Select(p => p.Nome));
        Assert.Equal([Mudanca.BemMaisVerde, Mudanca.MaisVerde, Mudanca.Parecido, Mudanca.MaisSeco], c.Pastos.Select(p => p.Mudanca));
        Assert.False(c.ChuvaIncompleta);
        // Sem o rebanho (administrador comum), nada de gado
        Assert.All(c.Pastos, p => Assert.Null(p.FraseGado));
        Assert.Null(c.DescansoXGado);
    }

    [Fact]
    public void Comparar_SemChuvaTodosOuNenhum()
    {
        var semChuva = Enumerable.Range(9, 12).Select(d => new ChuvaDia(new(2026, 11, d), 2)).ToList();

        Assert.Equal("Em 12 dias, sem chuva que molhasse o chão, nenhum pasto ficou mais verde. 2 ficaram parecidos.",
            Regra.Comparar([Area("A", 0.2, 0.2), Area("B", 0.2, 0.21)], semChuva, null, De, Ate, Hoje).Resumo);
        Assert.Equal("Em 12 dias, com 46 mm de chuva, todos os 2 pastos ficaram mais verdes.",
            Regra.Comparar([Area("A", 0.2, 0.4), Area("B", 0.2, 0.3)], ChuvaDe46, null, De, Ate, Hoje).Resumo);
        Assert.Equal("Não teve chuva que molhasse o chão entre as duas fotos.",
            Regra.Comparar([Area("A", 0.2, 0.2)], semChuva, null, De, Ate, Hoje).FraseChuva);
    }

    [Fact]
    public void Comparar_PastoComNuvemFicaPorUltimoSemInventarValor()
    {
        var c = Regra.Comparar([Area("Nublado", 0.2, 0.5, depoisValida: false), Area("Baixa", 0.2, 0.3)], ChuvaDe46, null, De, Ate, Hoje);

        Assert.Equal(["Baixa", "Nublado"], c.Pastos.Select(p => p.Nome));
        Assert.Equal(Mudanca.SemFoto, c.Pastos[1].Mudanca);
        Assert.Null(c.Pastos[1].Diferenca);
        Assert.Equal("Em 12 dias, com 46 mm de chuva, 1 dos 1 pastos ficou mais verde. 1 pasto ficou sem foto boa numa das datas, por causa de nuvem.", c.Resumo);
    }

    [Fact]
    public void Comparar_NenhumPastoComFotoNasDuasDatas() =>
        Assert.StartsWith("Nenhum pasto tem foto boa",
            Regra.Comparar([Area("A", 0.2, 0.5, depoisValida: false)], ChuvaDe46, null, De, Ate, Hoje).Resumo);

    [Fact]
    public void Comparar_CaatingaSeparadaERepresaDeFora()
    {
        var c = Regra.Comparar([Area("Pasto", 0.2, 0.3), Area("Caatinga", 0.3, 0.5, TipoArea.Caatinga), Area("Represa", 0.0, 0.1, TipoArea.Represa)],
            ChuvaDe46, null, De, Ate, Hoje);

        Assert.Equal(["Pasto"], c.Pastos.Select(p => p.Nome));
        Assert.Equal(["Caatinga"], c.Caatinga.Select(p => p.Nome));
        Assert.Contains("1 dos 1 pastos", c.Resumo);
    }

    [Fact]
    public void Comparar_SituacaoParaAEpocaEmCadaFoto()
    {
        var c = Regra.Comparar([Area("Baixa", 0.27, 0.40, faixas: [Novembro(0.30, 0.45)]), Area("Alto", 0.35, 0.36, faixas: [Novembro(0.30, 0.45)])],
            ChuvaDe46, null, De, Ate, Hoje);

        Assert.Equal("Para a época: mais seco que o normal → normal para a época", c.Pastos[0].FraseEpoca);
        Assert.Equal("Para a época: normal para a época nas duas fotos", c.Pastos[1].FraseEpoca);
    }

    [Fact]
    public void Comparar_ChuvaQueAindaNaoChegou()
    {
        var c = Regra.Comparar([Area("A", 0.2, 0.3)], ChuvaDe46.Take(5).ToList(), null, De, Ate, Hoje);

        Assert.True(c.ChuvaIncompleta);
        Assert.EndsWith("a estimativa do satélite sai com atraso.", c.FraseChuva);
    }

    // ------------------------------------------------------------------ gado no período

    private static readonly Guid Pasto = Guid.NewGuid();

    [Fact]
    public void Gado_DescansandoComOsDiasDesdeASaida()
    {
        var (gado, frase) = Regra.Gado([new OcupacaoDaArea(Pasto, "Garrotes", 40, new(2026, 9, 1), new(2026, 10, 16))], De, Ate, Hoje);

        Assert.Equal(GadoNoPeriodo.Descansando, gado);
        Assert.Equal("Sem gado: descansando há 35 dias", frase);
    }

    [Fact]
    public void Gado_SaiuNoDiaDaPrimeiraFotoContaComoDescanso() =>
        Assert.Equal(GadoNoPeriodo.Descansando, Regra.Gado([new OcupacaoDaArea(Pasto, "Garrotes", 40, new(2026, 9, 1), De)], De, Ate, Hoje).Item1);

    [Fact]
    public void Gado_SemNenhumRegistro() =>
        Assert.Equal((GadoNoPeriodo.Descansando, "Sem gado registrado no período"), Regra.Gado([], De, Ate, Hoje));

    [Fact]
    public void Gado_OTempoTodo() =>
        Assert.Equal((GadoNoPeriodo.ComGado, "Com gado o tempo todo: Vacas (1 cabeça), Garrotes (40 cabeças)"),
            Regra.Gado([new OcupacaoDaArea(Pasto, "Vacas", 1, new(2026, 10, 1), null), new OcupacaoDaArea(Pasto, "Garrotes", 40, new(2026, 11, 10), null)],
                De, Ate, Hoje));

    [Fact]
    public void Gado_EntrouSaiuOuOsDois()
    {
        Assert.Equal((GadoNoPeriodo.Entrou, "Gado entrou em 15 de novembro: Garrotes (40 cabeças)"),
            Regra.Gado([new OcupacaoDaArea(Pasto, "Garrotes", 40, new(2026, 11, 15), null)], De, Ate, Hoje));
        Assert.Equal((GadoNoPeriodo.Saiu, "Gado saiu em 12 de novembro: Garrotes (40 cabeças)"),
            Regra.Gado([new OcupacaoDaArea(Pasto, "Garrotes", 40, new(2026, 10, 1), new(2026, 11, 12))], De, Ate, Hoje));
        Assert.Equal(GadoNoPeriodo.EntrouESaiu,
            Regra.Gado([new OcupacaoDaArea(Pasto, "Garrotes", 40, new(2026, 11, 10), new(2026, 11, 14))], De, Ate, Hoje).Item1);
    }

    [Fact]
    public void DescansoXGado_SoComDoisPastosEmCadaGrupo()
    {
        var a = Area("A", 0.2, 0.40); var b = Area("B", 0.2, 0.38); var c = Area("C", 0.2, 0.22); var d = Area("D", 0.2, 0.25);
        List<OcupacaoDaArea> comGado = [new(c.Id, "Garrotes", 40, new(2026, 10, 1), null), new(d.Id, "Vacas", 20, new(2026, 10, 1), null)];

        var comparacao = Regra.Comparar([a, b, c, d], ChuvaDe46, comGado, De, Ate, Hoje);
        Assert.StartsWith("Os 2 pastos sem gado ficaram, em média, mais verdes que os 2 com gado.", comparacao.DescansoXGado);

        var poucos = Regra.Comparar([a, c, d], ChuvaDe46, comGado, De, Ate, Hoje);
        Assert.Null(poucos.DescansoXGado);

        var parecidos = Regra.Comparar([Area("E", 0.2, 0.26), Area("F", 0.2, 0.27), c, d], ChuvaDe46, comGado, De, Ate, Hoje);
        Assert.Equal("Os 2 pastos sem gado e os 2 com gado mudaram parecido entre as duas fotos.", parecidos.DescansoXGado);
    }

    // ------------------------------------------------------------------ escolha das datas

    private static readonly IReadOnlyList<FotoDaFazenda> Datas =
        ServicoMudancaDoPasto.Fotos([new AreaParaComparar(Guid.NewGuid(), "A", TipoArea.Pasto,
            [.. new[] { new DateOnly(2025, 11, 18), new(2026, 10, 14), new(2026, 10, 21), new(2026, 11, 8), new(2026, 11, 20) }
                .Select(d => new LeituraPonto(d, 0.2, 0.1))], [])]);

    [Fact]
    public void Escolher_SemNadaAUltimaEAAnterior() =>
        Assert.Equal((new DateOnly(2026, 11, 8), new DateOnly(2026, 11, 20)), ServicoMudancaDoPasto.Escolher(Datas, null, null, null));

    [Fact]
    public void Escolher_Atalhos()
    {
        // 30 dias antes de 20 de novembro: a foto de 21 de outubro (a de 14 é mais velha que um mês)
        Assert.Equal((new DateOnly(2026, 10, 21), new DateOnly(2026, 11, 20)), ServicoMudancaDoPasto.Escolher(Datas, null, null, AtalhoComparacao.UmMes));
        Assert.Equal((new DateOnly(2025, 11, 18), new DateOnly(2026, 11, 20)), ServicoMudancaDoPasto.Escolher(Datas, null, null, AtalhoComparacao.AnoPassado));
        Assert.True(ServicoMudancaDoPasto.TemAnoPassado(Datas, new(2026, 11, 20)));
        Assert.False(ServicoMudancaDoPasto.TemAnoPassado(Datas, new(2026, 10, 14)));
    }

    [Fact]
    public void Escolher_DataSemFotoVaiParaAMaisPertoETrocadasDesviram()
    {
        Assert.Equal((new DateOnly(2026, 10, 21), new DateOnly(2026, 11, 20)), ServicoMudancaDoPasto.Escolher(Datas, new(2026, 10, 22), new(2026, 11, 21), null));
        Assert.Equal((new DateOnly(2026, 10, 21), new DateOnly(2026, 11, 8)), ServicoMudancaDoPasto.Escolher(Datas, new(2026, 11, 8), new(2026, 10, 21), null));
        // As duas no mesmo dia: compara com a anterior
        Assert.Equal((new DateOnly(2026, 10, 21), new DateOnly(2026, 11, 8)), ServicoMudancaDoPasto.Escolher(Datas, new(2026, 11, 8), new(2026, 11, 8), null));
        Assert.Null(ServicoMudancaDoPasto.Escolher([Datas[0]], null, null, null));
    }

    // ------------------------------------------------------------------ notificações

    [Fact]
    public void Notificacoes_FotoNovaDescansoENaoRespondeu()
    {
        var baixa = Area("Pasto da Baixa", 0.2, 0.4); var curral = Area("Curral", 0.2, 0.21); var alto = Area("Alto", 0.2, 0.3);
        var c = Regra.Comparar([baixa, curral, alto], ChuvaDe46, [new(curral.Id, "Garrotes", 40, new(2026, 10, 1), null), new(alto.Id, "Vacas", 10, new(2026, 10, 1), null)],
            De, Ate, Hoje);

        var lista = Regra.Notificacoes(Fazenda, c, Hoje);

        Assert.Equal([TipoNotificacao.FotoNova, TipoNotificacao.DescansoRespondeu, TipoNotificacao.NaoRespondeu], lista.Select(n => n.Tipo));
        Assert.Equal("Foto nova do satélite: 20 de novembro", lista[0].Titulo);
        Assert.Equal(c.Resumo, lista[0].Texto);
        Assert.Equal($"/fazenda/{Fazenda}/pastos/mudou?de=2026-11-08&ate=2026-11-20", lista[0].Link);
        Assert.Equal(["foto:2026-11-20", "descanso:2026-11-20", "nao-respondeu:2026-11-20"], lista.Select(n => n.Chave));
        Assert.StartsWith("Pasto da Baixa, sem gado entre 8 de novembro e 20 de novembro, ficou mais verde.", lista[1].Texto);
        Assert.StartsWith("Curral não ficou mais verde, mesmo com 46 mm de chuva", lista[2].Texto);
    }

    [Fact]
    public void Notificacoes_NadaDeFotoAntigaNemDeNaoRespondeuQuandoNenhumRespondeu()
    {
        var c = Regra.Comparar([Area("A", 0.2, 0.21), Area("B", 0.2, 0.2)], ChuvaDe46, null, De, Ate, Hoje);

        Assert.Equal([TipoNotificacao.FotoNova], Regra.Notificacoes(Fazenda, c, Hoje).Select(n => n.Tipo));
        Assert.Empty(Regra.Notificacoes(Fazenda, c, Ate.AddDays(ServicoMudancaDoPasto.DiasParaAvisarFoto + 1)));
    }

    [Fact]
    public void NotificacoesDeChuva_SoChuvaForteRecente()
    {
        var chuva = new List<ChuvaDia> { new(new(2026, 11, 1), 40), new(new(2026, 11, 13), 22), new(new(2026, 11, 15), 8) };

        var lista = Regra.NotificacoesDeChuva(Fazenda, chuva, Hoje);

        var aviso = Assert.Single(lista);
        Assert.Equal("Chuva forte: 22 mm em 13 de novembro", aviso.Titulo);
        Assert.Equal("chuva:2026-11-13", aviso.Chave);
        Assert.Equal($"/fazenda/{Fazenda}/chuva", aviso.Link);
    }

    [Fact]
    public void NotificacaoDoisSatelites_UmaVezSoQuandoChegaFotoDoLandsat()
    {
        Assert.Empty(Regra.NotificacaoDoisSatelites(Fazenda, temFotoDoLandsat: false, Hoje));

        var aviso = Assert.Single(Regra.NotificacaoDoisSatelites(Fazenda, temFotoDoLandsat: true, Hoje));

        Assert.Equal(TipoNotificacao.DoisSatelites, aviso.Tipo);
        Assert.Equal("Mais fotos do seu pasto", aviso.Titulo);
        Assert.Equal("Agora o app junta as fotos de dois satélites. No tempo nublado, sai foto boa do seu pasto mais vezes.", aviso.Texto);
        // Chave fixa (sem data): gerar de novo em outro dia não repete o aviso
        Assert.Equal(aviso.Chave, Assert.Single(Regra.NotificacaoDoisSatelites(Fazenda, true, Hoje.AddDays(30))).Chave);
        Assert.Equal($"/fazenda/{Fazenda}", aviso.Link);
        // Nada de nome de satélite, sigla ou número técnico na tela do produtor
        Assert.DoesNotContain("Landsat", aviso.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Sentinel", aviso.Texto, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ série real da Campo Formoso

    [Fact]
    public void SerieReal_RespostaDeVerdadeEBemMaisVerdeERuidoNaoMudaMuito()
    {
        var cenas = ResultadoDoScript.Ler(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Dados", "serie_cenas.csv")))
            .Where(c => c.Zona == "area_aberta" && c.PctLimpa >= 80 && c.Ndvi is not null)
            .GroupBy(c => c.Data).Select(g => g.First()).OrderBy(c => c.Data).ToList();
        var verde = cenas.ToDictionary(c => c.Data, c => c.Ndvi!.Value);

        // Abril para maio de 2021: o pasto respondeu às chuvas
        Assert.Equal(Mudanca.BemMaisVerde, ServicoMudancaDoPasto.Classificar(verde[new(2021, 5, 8)] - verde[new(2021, 4, 13)]));
        // 11 → 14 de outubro de 2026, três dias sem chuva: o verde caiu quase 0,05 só por ruído e continua "parecido"
        Assert.Equal(Mudanca.Parecido, ServicoMudancaDoPasto.Classificar(verde[new(2026, 10, 14)] - verde[new(2026, 10, 11)]));
        // No período das chuvas (nov a abr), entre fotos seguidas de até 20 dias, quase nada passa do limiar sem motivo
        var pares = cenas.Zip(cenas.Skip(1)).Where(p => p.Second.Data.DayNumber - p.First.Data.DayNumber <= 20 && p.Second.Data.Month is >= 11 or <= 4).ToList();
        var mudaram = pares.Count(p => ServicoMudancaDoPasto.Classificar(p.Second.Ndvi!.Value - p.First.Ndvi!.Value) != Mudanca.Parecido);
        Assert.True(mudaram * 10 <= pares.Count, $"{mudaram} de {pares.Count} pares mudaram");
    }
}

public class GruposDaMudancaTestes
{
    private static MudancaDaArea Pasto(string nome, Mudanca mudanca, double? diferenca) =>
        new(Guid.NewGuid(), nome, TipoArea.Pasto, mudanca) { Diferenca = diferenca };

    [Fact]
    public void Agrupar_MaisSecosPrimeiro_DoQueMaisPerdeu_EGrupoVazioNaoEntra()
    {
        var grupos = ServicoMudancaDoPasto.Agrupar(
        [
            Pasto("Verde", Mudanca.MaisVerde, 0.09),
            Pasto("Bem verde", Mudanca.BemMaisVerde, 0.2),
            Pasto("Parecido sobe", Mudanca.Parecido, 0.03),
            Pasto("Seco", Mudanca.MaisSeco, -0.09),
            Pasto("Parecido cai", Mudanca.Parecido, -0.04),
            Pasto("Bem seco", Mudanca.BemMaisSeco, -0.2),
        ]);

        Assert.Equal([GrupoDaMudanca.MaisSecos, GrupoDaMudanca.MaisVerdes, GrupoDaMudanca.Parecidos], grupos.Select(g => g.Grupo));
        Assert.Equal(["Bem seco", "Seco"], grupos[0].Pastos.Select(p => p.Nome));
        Assert.Equal(["Bem verde", "Verde"], grupos[1].Pastos.Select(p => p.Nome));
        Assert.Equal(["Parecido cai", "Parecido sobe"], grupos[2].Pastos.Select(p => p.Nome));
    }

    [Fact]
    public void Agrupar_SemFotoNoFim_NaOrdemRecebida()
    {
        var grupos = ServicoMudancaDoPasto.Agrupar(
            [Pasto("B", Mudanca.SemFoto, null), Pasto("Parecido", Mudanca.Parecido, 0), Pasto("A", Mudanca.SemFoto, null)]);

        Assert.Equal([GrupoDaMudanca.Parecidos, GrupoDaMudanca.SemFoto], grupos.Select(g => g.Grupo));
        Assert.Equal(["B", "A"], grupos[1].Pastos.Select(p => p.Nome));
    }

    [Theory]
    [InlineData(Mudanca.BemMaisSeco, GrupoDaMudanca.MaisSecos)]
    [InlineData(Mudanca.MaisSeco, GrupoDaMudanca.MaisSecos)]
    [InlineData(Mudanca.Parecido, GrupoDaMudanca.Parecidos)]
    [InlineData(Mudanca.MaisVerde, GrupoDaMudanca.MaisVerdes)]
    [InlineData(Mudanca.BemMaisVerde, GrupoDaMudanca.MaisVerdes)]
    [InlineData(Mudanca.SemFoto, GrupoDaMudanca.SemFoto)]
    public void Grupo_SegueAClassificacaoDoSelo(Mudanca mudanca, GrupoDaMudanca grupo) =>
        Assert.Equal(grupo, ServicoMudancaDoPasto.Grupo(mudanca));

    [Fact]
    public void Frases_DoResultadoEDosGrupos_VemDoArquivo_EAExplicacaoTemOLimite()
    {
        var regra = new ServicoMudancaDoPasto();
        foreach (var m in Enum.GetValues<Mudanca>()) Assert.False(string.IsNullOrWhiteSpace(regra.Resultado(m)));
        foreach (var g in Enum.GetValues<GrupoDaMudanca>()) Assert.False(string.IsNullOrWhiteSpace(regra.Titulo(g)));
        Assert.Contains("0,08", regra.ExplicaVerde());
        Assert.DoesNotContain("{", regra.ExplicaVerde());
    }

    [Theory]
    [InlineData(0.4249, "0,42")]
    [InlineData(0.425, "0,43")]
    [InlineData(0.3, "0,30")]
    public void Verde_DuasCasas(double valor, string texto) => Assert.Equal(texto, Numeros.Verde(valor));

    [Theory]
    [InlineData(0.031, "+0,03")]
    [InlineData(-0.02, "−0,02")]
    [InlineData(0.004, "0,00")]
    [InlineData(-0.004, "0,00")]
    public void VerdeComSinal_MaisOuMenos(double diferenca, string texto) => Assert.Equal(texto, Numeros.VerdeComSinal(diferenca));
}
