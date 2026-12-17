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
