using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>"Não bate com o que vejo" no cartão do pasto: quando o cartão mostra o aviso dado em vez do botão.</summary>
public sealed class AvisoDoPastoTestes
{
    private static readonly DateOnly Foto = new(2026, 11, 30);

    private static RetornoCampo Retorno(RespostaRetorno resposta, DateOnly data) => new() { Resposta = resposta, Data = data };

    [Fact]
    public void SemAvisoMostraOBotao() => Assert.False(AvisoDoPasto.Avisou(null, Foto));

    [Fact]
    public void AvisoDaFotoDeAgoraContinua()
    {
        Assert.True(AvisoDoPasto.Avisou(Retorno(RespostaRetorno.NaoBate, Foto), Foto));
        Assert.True(AvisoDoPasto.Avisou(Retorno(RespostaRetorno.NaoBate, Foto.AddDays(5)), Foto));
        Assert.True(AvisoDoPasto.Avisou(Retorno(RespostaRetorno.NaoBate, Foto), null));
    }

    [Fact]
    public void FotoNovaVoltaAoBotao() => Assert.False(AvisoDoPasto.Avisou(Retorno(RespostaRetorno.NaoBate, Foto.AddDays(-1)), Foto));

    [Theory]
    [InlineData(RespostaRetorno.Bate)]    // desfez o aviso
    [InlineData(RespostaRetorno.NaoSei)]  // da pergunta antiga
    public void OutraRespostaMostraOBotao(RespostaRetorno resposta) => Assert.False(AvisoDoPasto.Avisou(Retorno(resposta, Foto.AddDays(2)), Foto));
}
