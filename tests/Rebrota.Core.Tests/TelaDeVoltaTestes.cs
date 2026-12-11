using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>O "Voltar" dos Avisos: a tela de onde a pessoa veio, nunca um arquivo nem endereço de fora.</summary>
public sealed class TelaDeVoltaTestes
{
    private const string Avisos = "/notificacoes";

    [Theory]
    [InlineData("/fazenda/aaaa/pastos", null, "/fazenda/aaaa/pastos")]
    [InlineData("/fazenda/aaaa/gado?lote=3", "/conta", "/fazenda/aaaa/gado?lote=3")]   // a pedida vale primeiro
    [InlineData(null, "/fazenda/aaaa", "/fazenda/aaaa")]                               // sem pedida, a de origem
    [InlineData("", "/fazenda/aaaa/area/v2.1", "/")]                                    // ponto no fim do caminho parece arquivo
    [InlineData(null, "/fazenda/aaaa/historico?de=1.5", "/fazenda/aaaa/historico?de=1.5")] // ponto só na consulta
    public void EscolheATelaDeOndeVeio(string? pedida, string? origem, string esperado) =>
        Assert.Equal(esperado, TelaDeVolta.Escolher(pedida, origem, Avisos));

    [Theory]
    [InlineData("/sw.js")]              // a busca antecipada do service worker chega com ele como origem
    [InlineData("/js/app.js")]
    [InlineData("/css/app.css?v=3")]
    [InlineData("/notificacoes")]       // a própria tela
    [InlineData("/notificacoes/car/1")]
    [InlineData("/NOTIFICACOES?voltar=/x")]
    [InlineData("/entrar")]
    [InlineData("//golpe.com/fazenda")] // de fora
    [InlineData("/\\golpe.com")]
    [InlineData("https://golpe.com/")]
    [InlineData("fazenda/aaaa")]
    [InlineData("/fazenda\r\n/x")]
    [InlineData("")]
    [InlineData(null)]
    public void NuncaArquivoNemAPropriaTelaNemDeFora(string? caminho)
    {
        Assert.False(TelaDeVolta.Aceita(caminho, Avisos));
        Assert.Equal(TelaDeVolta.Inicio, TelaDeVolta.Escolher(caminho, caminho, Avisos));
    }

    [Fact]
    public void PedidaRuimCaiNaDeOrigem() =>
        Assert.Equal("/fazenda/aaaa/estoque", TelaDeVolta.Escolher("/sw.js", "/fazenda/aaaa/estoque", Avisos));

    [Fact]
    public void TelaParecidaComAPropriaVale() =>
        Assert.True(TelaDeVolta.Aceita("/notificacoes-antigas", Avisos));
}
