using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using static Rebrota.Core.Tests.Montagem;

namespace Rebrota.Core.Tests;

/// <summary>Resumo da fazenda no topo do painel, data da foto e aviso de foto antiga nos cartões.</summary>
public class ResumoDaFazendaTestes
{
    private readonly LeituraDoPastoService _servico = new();
    private static readonly List<FaixaMes> Faixas = AnoInteiro(0.30);

    private SituacaoArea Area(string nome, TipoArea tipo, double verde, double capim = 0.12, int dia = 8) =>
        _servico.Avaliar(new AreaParaLeitura(Guid.NewGuid(), nome, tipo, 10m), [L(2026, 11, 2, 0.30), L(2026, 11, dia, verde, capim)], Faixas, Hoje);

    [Fact]
    public void QualquerAreaSeca_FazendaMaisSeca_AcaoDaMaisCritica()
    {
        var manga = Area("Manga de baixo", TipoArea.Pasto, 0.20, capim: 0.05);
        var caatinga = Area("Caatinga", TipoArea.Caatinga, 0.28);
        var outra = Area("Pasto novo", TipoArea.Pasto, 0.32);

        var resumo = _servico.Resumir([caatinga, outra, manga], Hoje);

        Assert.Equal("A fazenda está mais seca que o normal para novembro.", resumo.Frase);
        Assert.Equal("Esta semana: confira em Manga de baixo se o pasto está rapado e quanto gado está nele.", resumo.Acao);
        Assert.Equal(Selo.Critico, resumo.Selo);
        // O botão do painel leva ao cartão da área de onde saiu a ação
        Assert.Equal(manga.AreaId, resumo.AreaDaAcao);
    }

    [Fact]
    public void MaisSecas_AMesmaContagemDoInicio_DaPiorParaAMelhor()
    {
        var atencao = Area("Baixada", TipoArea.Pasto, 0.27);
        var critico = Area("Manga de baixo", TipoArea.Pasto, 0.20, capim: 0.05);
        var normal = Area("Pasto novo", TipoArea.Pasto, 0.30);
        var semFoto = _servico.Avaliar(new AreaParaLeitura(Guid.NewGuid(), "Sem foto", TipoArea.Pasto, 5m), [], Faixas, Hoje);
        Assert.Equal(Selo.Atencao, atencao.Selo);

        var resumo = _servico.Resumir([atencao, normal, critico, semFoto], Hoje);

        Assert.Equal([critico.AreaId, atencao.AreaId], resumo.MaisSecas);
        // O total conta todas as áreas, como o número do Início
        Assert.Equal("2 de 4 pastos mais secos que nos outros anos, nesta época.", resumo.Contagem);
    }

    [Fact]
    public void NenhumaMaisSeca_SemContagem()
    {
        var resumo = _servico.Resumir([Area("A", TipoArea.Pasto, 0.30), Area("B", TipoArea.Pasto, 0.35)], Hoje);

        Assert.Null(resumo.Contagem);
        Assert.Empty(resumo.MaisSecas!);
    }

    [Fact]
    public void Resumo_NuncaRepeteAFrasePrincipalDeUmCartao()
    {
        SituacaoArea[] areas =
        [
            Area("Área aberta", TipoArea.Pasto, 0.20), Area("Caatinga", TipoArea.Caatinga, 0.28),
            Area("Piquete", TipoArea.Piquete, 0.30), Area("Outro", TipoArea.Pasto, 0.35),
        ];

        var resumo = _servico.Resumir(areas, Hoje);

        Assert.All(areas, a =>
        {
            Assert.NotEqual(a.FrasePrincipal, resumo.Frase);
            Assert.DoesNotContain(a.FrasePrincipal, resumo.Frase!, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void TodasNormais_DentroDoNormal_SemAcao()
    {
        var resumo = _servico.Resumir([Area("A", TipoArea.Pasto, 0.30), Area("B", TipoArea.Caatinga, 0.31)], Hoje);

        Assert.Equal("A fazenda está dentro do normal para novembro.", resumo.Frase);
        Assert.Null(resumo.Acao);
    }

    [Fact]
    public void MaioriaMaisVerde_FazendaMaisVerde()
    {
        var maioria = _servico.Resumir([Area("A", TipoArea.Pasto, 0.35), Area("B", TipoArea.Pasto, 0.32), Area("C", TipoArea.Pasto, 0.30)], Hoje);
        var metade = _servico.Resumir([Area("A", TipoArea.Pasto, 0.35), Area("B", TipoArea.Pasto, 0.30)], Hoje);

        Assert.Equal("A fazenda está mais verde que o normal para novembro.", maioria.Frase);
        Assert.Equal("A fazenda está dentro do normal para novembro.", metade.Frase);
    }

    [Fact]
    public void SemNenhumaAreaComSelo_SemResumo()
    {
        var semFoto = _servico.Avaliar(AreaAberta, [], Faixas, Hoje);

        var resumo = _servico.Resumir([semFoto], Hoje);

        Assert.Null(resumo.Frase);
        Assert.Null(resumo.Acao);
        Assert.Null(resumo.FraseFoto);
    }

    [Theory]
    [InlineData(8, "Foto do satélite: 8 nov · há 7 dias")]
    [InlineData(14, "Foto do satélite: 14 nov · ontem")]
    [InlineData(15, "Foto do satélite: 15 nov · hoje")]
    public void FotoDoTopo_ComTempoRelativo(int dia, string frase)
    {
        var resumo = _servico.Resumir([Area("A", TipoArea.Pasto, 0.30, dia: dia)], Hoje);

        Assert.Equal(frase, resumo.FraseFoto);
    }

    [Fact]
    public void ProximaPassagem_CadaSentinel2VoltaEm10Dias_ValeAMaisProxima()
    {
        DateOnly D(int dia) => new(2026, 12, dia);

        // A Campo Formoso em dezembro de 2026: 2C em 8, 2A em 10, 2B em 13 (a mesma órbita, a cada 10 dias cada um)
        Assert.Equal(D(18), LeituraDoPastoService.ProximaPassagem([D(3), D(8), D(10), D(13)], D(17)));
        // A passagem de hoje que ainda não chegou ao banco (a de 10 dias atrás volta hoje)
        Assert.Equal(D(18), LeituraDoPastoService.ProximaPassagem([D(8), D(10), D(13)], D(18)));
        // A de hoje já no banco: a próxima é a do outro satélite
        Assert.Equal(D(20), LeituraDoPastoService.ProximaPassagem([D(8), D(10), D(13), D(18)], D(18)));
        // A foto de hoje já chegou (do Landsat, ou antes da passagem ser gravada): a próxima nunca é "hoje"
        Assert.Equal(D(20), LeituraDoPastoService.ProximaPassagem([D(8), D(10), D(13)], D(18), ultimaFoto: D(18)));
        // Foto de outro dia não muda nada
        Assert.Equal(D(18), LeituraDoPastoService.ProximaPassagem([D(8), D(10), D(13)], D(18), ultimaFoto: D(13)));
        // Dias sem passagem na conta: a de 30 dias atrás ou mais não prevê nada, a de depois de hoje também não
        Assert.Null(LeituraDoPastoService.ProximaPassagem([new DateOnly(2026, 11, 17)], D(17)));
        Assert.Null(LeituraDoPastoService.ProximaPassagem([D(20)], D(17)));
        Assert.Null(LeituraDoPastoService.ProximaPassagem([], D(17)));
    }

    [Fact]
    public void ProximaPassagem_ComAFotoDeHoje_NoChipEUmDiaQueAindaVem()
    {
        // Hoje é 15/11 e a foto boa é de hoje; o Sentinel-2 que passou em 5 voltaria hoje: o chip diz o seguinte, em 16
        var deHoje = _servico.Avaliar(new AreaParaLeitura(Guid.NewGuid(), "A", TipoArea.Pasto, 10m),
            [L(2026, 11, 2, 0.30), L(2026, 11, 15, 0.30)], Faixas, Hoje);
        var resumo = _servico.Resumir([deHoje], Hoje, [], [new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 6)]);

        Assert.Equal("Foto do satélite: 15 nov · hoje", resumo.FraseFoto);
        Assert.Equal(new DateOnly(2026, 11, 16), resumo.ProximaPassagem);
        Assert.Equal("Próxima passagem: amanhã", resumo.ProximaPassagemCurta);
    }

    [Fact]
    public void ProximaPassagem_NoChipENaFraseDasNuvens()
    {
        var area = Area("A", TipoArea.Pasto, 0.30, dia: 8);
        DateOnly D(int mes, int dia) => new(2026, mes, dia);
        DateOnly[] sentinel2 = [D(11, 6), D(11, 8), D(11, 10), D(11, 13)];

        // Hoje é 15/11: o que passou em 6 volta em 16 (amanhã), antes dos outros
        var resumo = _servico.Resumir([area], Hoje, [D(11, 10), D(11, 13)], sentinel2);
        Assert.Equal(D(11, 16), resumo.ProximaPassagem);
        Assert.Equal("Próxima passagem: amanhã", resumo.ProximaPassagemCurta);
        Assert.Equal("O satélite passou em 10 e 13 de novembro, mas as nuvens cobriram a fazenda. Vale a última foto boa. Ele volta amanhã.",
            resumo.FraseNuvens);

        // Mais longe: o dia curto no chip e por extenso na frase
        var depois = _servico.Resumir([area], Hoje, [D(11, 13)], [D(11, 13)]);
        Assert.Equal("Próxima passagem: 23 nov", depois.ProximaPassagemCurta);
        Assert.EndsWith("Ele volta em 23 de novembro.", depois.FraseNuvens);

        // Hoje mesmo
        Assert.Equal("Próxima passagem: hoje", _servico.Resumir([area], Hoje, [], [D(11, 5)]).ProximaPassagemCurta);

        // Sem passagens recentes, nem chip nem frase a mais
        var sem = _servico.Resumir([area], Hoje, [D(11, 13)]);
        Assert.Null(sem.ProximaPassagem);
        Assert.Null(sem.ProximaPassagemCurta);
        Assert.Equal("O satélite passou em 13 de novembro, mas as nuvens cobriram a fazenda. Vale a última foto boa.", sem.FraseNuvens);
    }

    [Fact]
    public void PassagensComNuvem_DepoisDaFotoDoTopo()
    {
        var area = Area("A", TipoArea.Pasto, 0.30, dia: 8);
        DateOnly D(int mes, int dia) => new(2026, mes, dia);

        // A passagem da própria foto, as de antes e as que ainda não chegaram (depois de hoje) não entram
        var duas = _servico.Resumir([area], Hoje, [D(11, 3), D(11, 8), D(11, 10), D(11, 13), D(11, 13), D(11, 18)]);
        Assert.Equal("Nublado em 10 e 13 nov", duas.NuvensCurta);
        Assert.Equal("O satélite passou em 10 e 13 de novembro, mas as nuvens cobriram a fazenda. Vale a última foto boa.", duas.FraseNuvens);

        var uma = _servico.Resumir([area], Hoje, [D(11, 13)]);
        Assert.Equal("Nublado em 13 nov", uma.NuvensCurta);
        Assert.Equal("O satélite passou em 13 de novembro, mas as nuvens cobriram a fazenda. Vale a última foto boa.", uma.FraseNuvens);

        // Mais de 3: o chip diz quantas, e a frase, desde quando e a última
        var muitas = _servico.Resumir([area], Hoje, [D(11, 9), D(11, 10), D(11, 13), D(11, 15)]);
        Assert.Equal("Nublado em 4 passagens", muitas.NuvensCurta);
        Assert.Equal("Desde 8 de novembro, o satélite passou 4 vezes e as nuvens cobriram a fazenda em todas (a última em 15 de novembro). Vale a última foto boa.",
            muitas.FraseNuvens);

        // Sem passagem depois da foto (ou sem saber das passagens), nada de aviso
        Assert.Null(_servico.Resumir([area], Hoje, [D(11, 8)]).FraseNuvens);
        Assert.Null(_servico.Resumir([area], Hoje, [D(11, 8)]).NuvensCurta);
        Assert.Null(_servico.Resumir([area], Hoje).FraseNuvens);
        // Sem foto nenhuma, a frase da foto e a das nuvens somem juntas
        Assert.Null(_servico.Resumir([_servico.Avaliar(AreaAberta, [], Faixas, Hoje)], Hoje, [D(11, 13)]).FraseNuvens);
    }

    [Theory]
    [InlineData("2026-12-10,2026-12-13", "10 e 13 de dezembro")]
    [InlineData("2026-11-28,2026-12-03,2026-12-10", "28 de novembro, 3 e 10 de dezembro")]
    [InlineData("2025-12-30,2026-01-02", "30 de dezembro de 2025 e 2 de janeiro")]
    [InlineData("2026-12-13,2026-12-10,2026-12-13", "10 e 13 de dezembro")]
    [InlineData("2026-12-10", "10 de dezembro")]
    public void ListaDeDias_MesUmaVezSo(string datas, string esperado) =>
        Assert.Equal(esperado, Datas.ListaDeDias(datas.Split(',').Select(DateOnly.Parse), new DateOnly(2026, 12, 16)));

    [Theory]
    [InlineData("2026-12-10,2026-12-13", "10 e 13 dez")]
    [InlineData("2026-11-28,2026-12-03,2026-12-10", "28 nov, 3 e 10 dez")]
    [InlineData("2025-12-30,2026-01-02", "30 dez 2025 e 2 jan")]
    public void ListaDeDias_Curta(string datas, string esperado) =>
        Assert.Equal(esperado, Datas.ListaDeDias(datas.Split(',').Select(DateOnly.Parse), new DateOnly(2026, 12, 16), curta: true));

    [Fact]
    public void AvisoDeFoto_SoNoCartaoComOutraFotoOuFotoVelha()
    {
        var igual = Area("Igual ao topo", TipoArea.Pasto, 0.30, dia: 8);
        var nublada = _servico.Avaliar(new AreaParaLeitura(Guid.NewGuid(), "Nublada", TipoArea.Pasto, 5m),
            [L(2026, 10, 20, 0.30), L(2026, 10, 28, 0.30)], Faixas, Hoje);

        var resumo = _servico.Resumir([igual, nublada], Hoje);
        var tudoVelho = _servico.Resumir([nublada], Hoje);

        Assert.Equal(new DateOnly(2026, 11, 8), resumo.UltimaFoto);
        Assert.False(resumo.AvisoFoto.ContainsKey(igual.AreaId));
        Assert.Equal("Última foto boa desta área: 28 de outubro. O tempo nublado atrapalhou.", resumo.AvisoFoto[nublada.AreaId]);
        // Mesma foto do topo, mas com mais de 10 dias
        Assert.True(tudoVelho.AvisoFoto.ContainsKey(nublada.AreaId));
    }
}
