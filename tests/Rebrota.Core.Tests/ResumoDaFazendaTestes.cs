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
        Assert.Equal("Esta semana: confira se o pasto da Manga de baixo está rapado e quanto gado está nele.", resumo.Acao);
        Assert.Equal(Selo.Critico, resumo.Selo);
        // O botão do painel leva ao cartão da área de onde saiu a ação
        Assert.Equal(manga.AreaId, resumo.AreaDaAcao);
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
    [InlineData(8, "Foto do satélite de 8 de novembro (há 7 dias)")]
    [InlineData(14, "Foto do satélite de 14 de novembro (de ontem)")]
    [InlineData(15, "Foto do satélite de 15 de novembro (de hoje)")]
    public void FotoDoTopo_ComTempoRelativo(int dia, string frase)
    {
        var resumo = _servico.Resumir([Area("A", TipoArea.Pasto, 0.30, dia: dia)], Hoje);

        Assert.Equal(frase, resumo.FraseFoto);
    }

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
