using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>A faixa do sal pela tabela da Embrapa Semiárido e os avisos da ficha da fonte de água.</summary>
public sealed class QualidadeAguaTestes
{
    private static readonly FrasesQualidadeAgua F = Frases.Padrao.QualidadeAgua;
    private static readonly DateOnly Dia = new(2026, 12, 16);

    [Theory]
    // Condutividade em dS/m (mS/cm), Runyan e Bader: o limite entra na faixa de cima
    [InlineData(1.49, UnidadeSal.MsCm, FaixaSal.Excelente)]
    [InlineData(1.5, UnidadeSal.MsCm, FaixaSal.MuitoBoa)]
    [InlineData(4.99, UnidadeSal.MsCm, FaixaSal.MuitoBoa)]
    [InlineData(5, UnidadeSal.MsCm, FaixaSal.ServeParaOGado)]
    [InlineData(8, UnidadeSal.MsCm, FaixaSal.Limitada)]
    [InlineData(11, UnidadeSal.MsCm, FaixaSal.MuitoLimitada)]
    [InlineData(16, UnidadeSal.MsCm, FaixaSal.MuitoLimitada)]
    [InlineData(16.1, UnidadeSal.MsCm, FaixaSal.NaoUse)]
    // O mesmo em µS/cm (mil vezes)
    [InlineData(1200, UnidadeSal.UsCm, FaixaSal.Excelente)]
    [InlineData(6600, UnidadeSal.UsCm, FaixaSal.ServeParaOGado)]
    [InlineData(9000, UnidadeSal.UsCm, FaixaSal.Limitada)]
    // Sólidos em ppm, Bagley e outros (sem o "uso limitado")
    [InlineData(999, UnidadeSal.Ppm, FaixaSal.Excelente)]
    [InlineData(1000, UnidadeSal.Ppm, FaixaSal.MuitoBoa)]
    [InlineData(5000, UnidadeSal.Ppm, FaixaSal.ServeParaOGado)]
    [InlineData(7000, UnidadeSal.Ppm, FaixaSal.MuitoLimitada)]
    [InlineData(10000, UnidadeSal.Ppm, FaixaSal.MuitoLimitada)]
    [InlineData(10001, UnidadeSal.Ppm, FaixaSal.NaoUse)]
    public void Faixa_PelaTabelaDaEmbrapaSemiarido(double valor, UnidadeSal unidade, FaixaSal esperada) =>
        Assert.Equal(esperada, RegraQualidadeAgua.Faixa((decimal)valor, unidade));

    [Fact]
    public void Texto_CadaFaixaUsadaTemFrase_NasDuasTabelas()
    {
        foreach (var faixa in Enum.GetValues<FaixaSal>())
        {
            Assert.False(string.IsNullOrWhiteSpace(F.Faixas.Da(faixa)), faixa.ToString());
            Assert.False(string.IsNullOrWhiteSpace(RegraQualidadeAgua.Texto(faixa, UnidadeSal.MsCm, F)), faixa.ToString());
            if (faixa != FaixaSal.Limitada)
                Assert.False(string.IsNullOrWhiteSpace(RegraQualidadeAgua.Texto(faixa, UnidadeSal.Ppm, F)), faixa.ToString());
        }
        // A tabela dos sólidos não tem o "uso limitado": nenhuma leitura em ppm cai nele
        Assert.DoesNotContain(Enumerable.Range(0, 200).Select(i => RegraQualidadeAgua.Faixa(i * 100m, UnidadeSal.Ppm)), f => f == FaixaSal.Limitada);
    }

    [Fact]
    public void Cuidado_ComVacaEBezerro_ComecaNaFaixaDeCadaTabela()
    {
        // Condutividade: a partir de 8 dS/m (evitar para gestação e lactação); sólidos: a partir de 5.000 ppm
        Assert.False(RegraQualidadeAgua.PedeCuidadoComVacaEBezerro(FaixaSal.ServeParaOGado, UnidadeSal.MsCm));
        Assert.True(RegraQualidadeAgua.PedeCuidadoComVacaEBezerro(FaixaSal.Limitada, UnidadeSal.UsCm));
        Assert.True(RegraQualidadeAgua.PedeCuidadoComVacaEBezerro(FaixaSal.ServeParaOGado, UnidadeSal.Ppm));
        Assert.False(RegraQualidadeAgua.PedeCuidadoComVacaEBezerro(FaixaSal.MuitoBoa, UnidadeSal.Ppm));
        Assert.False(RegraQualidadeAgua.TrocarAosPoucos(FaixaSal.Excelente));
        Assert.True(RegraQualidadeAgua.TrocarAosPoucos(FaixaSal.MuitoBoa));
        Assert.False(RegraQualidadeAgua.TrocarAosPoucos(FaixaSal.NaoUse));
    }

    [Fact]
    public void Leitura_ComoOAparelhoMostra()
    {
        Assert.Equal("1.200 µS/cm", RegraQualidadeAgua.Leitura(1200m, UnidadeSal.UsCm));
        Assert.Equal("2,5 mS/cm", RegraQualidadeAgua.Leitura(2.5m, UnidadeSal.MsCm));
        Assert.Equal("850 ppm", RegraQualidadeAgua.Leitura(850.00m, UnidadeSal.Ppm));
    }

    [Fact]
    public void Avisos_BichoMortoPrimeiro_GadoNaRepresaJuntaBarroEBebedouro()
    {
        var ficha = new FichaFonte(Dia, GadoEntra: true, CorAgua.Barrenta, BichoMorto: true, EstadoBebedouro.NaoTem, Piso: null, Sombra: false);
        var avisos = RegraQualidadeAgua.Avisos(ficha, represa: true, F.Avisos);
        Assert.Equal(["bicho_morto", "gado_entra", "sem_sombra"], avisos.Select(a => a.Codigo));
        Assert.True(avisos[0].Urgente);
        Assert.All(avisos, a => Assert.False(string.IsNullOrWhiteSpace(a.Titulo + a.OQueFazer + a.Porque)));
    }

    [Fact]
    public void Avisos_CisternaComBebedouroSujoESemPiso()
    {
        var ficha = new FichaFonte(Dia, null, CorAgua.Verde, false, EstadoBebedouro.Sujo, Piso: false, Sombra: true);
        Assert.Equal(["cor_verde", "bebedouro_sujo", "sem_piso"], RegraQualidadeAgua.Avisos(ficha, represa: false, F.Avisos).Select(a => a.Codigo));
        // Barro na cisterna: o que fazer não é cercar (o gado não pisa dentro)
        var barro = RegraQualidadeAgua.Avisos(ficha with { Cor = CorAgua.Barrenta }, represa: false, F.Avisos)[0];
        Assert.Equal(("cor_barrenta", F.Avisos.CorBarrentaFonte.OQueFazer), (barro.Codigo, barro.OQueFazer));
        Assert.NotEqual(F.Avisos.CorBarrenta.OQueFazer, barro.OQueFazer);
        var boa = new FichaFonte(Dia, false, CorAgua.Limpa, false, EstadoBebedouro.Limpo, true, true);
        Assert.Empty(RegraQualidadeAgua.Avisos(boa, represa: true, F.Avisos));
    }

    [Fact]
    public void Situacao_SemFicha_EmDia_Cuidar_EUrgenteComOTituloDoAviso()
    {
        Assert.Equal(("sem_ficha", F.ResumoSemFicha), RegraQualidadeAgua.Situacao(null, [], F));
        var boa = new FichaFonte(Dia, false, CorAgua.Limpa, false, EstadoBebedouro.Limpo, true, true);
        Assert.Equal(("em_dia", F.ResumoEmDia), RegraQualidadeAgua.Situacao(boa, [], F));
        var suja = boa with { Bebedouro = EstadoBebedouro.Sujo, Sombra = false };
        Assert.Equal(("cuidar", "2 coisas para cuidar"), RegraQualidadeAgua.Situacao(suja, RegraQualidadeAgua.Avisos(suja, true, F.Avisos), F));
        var morto = suja with { BichoMorto = true };
        Assert.Equal(("urgente", F.Avisos.BichoMorto.Titulo), RegraQualidadeAgua.Situacao(morto, RegraQualidadeAgua.Avisos(morto, true, F.Avisos), F));
    }

    [Fact]
    public void Ler_RespostasDoFormulario_EIdaEVolta()
    {
        var (ficha, erros) = RegraQualidadeAgua.Ler(Dia, new Dictionary<string, string?>
        {
            ["gadoEntra"] = "sim", ["cor"] = "barrenta", ["bebedouro"] = "nao_tem", ["sombra"] = "nao", ["bichoMorto"] = "",
        }, represa: true, F);
        Assert.Empty(erros);
        Assert.Equal(new FichaFonte(Dia, true, CorAgua.Barrenta, null, EstadoBebedouro.NaoTem, null, false), ficha);
        Assert.Equal(new Dictionary<string, string> { ["gadoEntra"] = "sim", ["cor"] = "barrenta", ["bebedouro"] = "nao_tem", ["sombra"] = "nao" },
            RegraQualidadeAgua.Respostas(ficha!));
    }

    [Fact]
    public void Ler_RecusaPerguntaDaRepresaNaCisterna_ValorEstranho_PisoSemBebedouro_EFichaVazia()
    {
        var (ficha, erros) = RegraQualidadeAgua.Ler(Dia, new Dictionary<string, string?>
        {
            ["gadoEntra"] = "sim", ["cor"] = "azul", ["bebedouro"] = "nao_tem", ["piso"] = "sim", ["outra"] = "x",
        }, represa: false, F);
        Assert.Null(ficha);
        Assert.Equal(["cor", "gadoEntra", "outra", "piso"], erros.Keys.Order());
        Assert.Equal(["respostas"], RegraQualidadeAgua.Ler(Dia, new Dictionary<string, string?>(), true, F).Erros.Keys);
        Assert.Equal(["respostas"], RegraQualidadeAgua.Ler(Dia, null, true, F).Erros.Keys);
    }

    [Fact]
    public void Perguntas_TodasAsChavesQueALeituraConhece()
    {
        Assert.Equal(["gadoEntra", "cor", "bichoMorto", "bebedouro", "piso", "sombra"], F.Perguntas.Select(p => p.Chave));
        Assert.All(F.Perguntas, p => Assert.All(p.Opcoes, o => Assert.False(string.IsNullOrWhiteSpace(o.Texto))));
        Assert.Equal(["us_cm", "ms_cm", "ppm"], F.Unidades.Select(u => u.Valor));
        Assert.Equal(Enum.GetValues<UnidadeSal>().Select(u => u.Banco()), F.Unidades.Select(u => u.Valor));
        Assert.Equal(2, F.Referencias.Count);
    }
}
