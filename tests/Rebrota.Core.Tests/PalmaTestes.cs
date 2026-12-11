using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Palma no trato: as referências públicas de consumo por espécie e o aviso de palma sem comida com fibra.</summary>
public sealed class PalmaTestes
{
    private static readonly ServicoPalma Servico = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 11, 21);

    private static Suplemento Item(TipoSuplemento tipo, DateOnly? ate = null) => new(1, tipo, null, 10, null, Hoje.AddDays(-30), ate);

    [Fact]
    public void Sugestoes_DaEspecieDoRebanho_ComTextoEBotao()
    {
        var gado = Assert.Single(Servico.Sugestoes([Especie.Bovino, Especie.Bovino]));
        Assert.Equal(60, gado.Kg);
        Assert.Equal("Palma: perto de 60 kg por dia para vaca de leite de 500 kg, sempre junto com comida de fibra.", gado.Texto);
        Assert.Equal("Usar 60 kg (vaca de leite de 500 kg)", gado.Usar);

        var pequenos = Servico.Sugestoes([Especie.Caprino, Especie.Ovino]);
        Assert.Equal(["cabra adulta", "ovelha adulta"], pequenos.Select(s => s.Usar[(s.Usar.IndexOf('(') + 1)..^1]));
        Assert.All(pequenos, s => Assert.Equal(3.5m, s.Kg));
        Assert.Contains("3,5 kg", pequenos[0].Texto);
    }

    [Fact]
    public void Sugestoes_SemEspecieInformada_MostraTodas()
    {
        Assert.Equal(3, Servico.Sugestoes([]).Count);
        Assert.Equal(3, Servico.Sugestoes([Especie.NaoInformada]).Count);
    }

    [Fact]
    public void SemFibra_SoQuandoAPalmaEstaSemComidaComFibra()
    {
        Assert.NotNull(Servico.SemFibra([Item(TipoSuplemento.Palma)]));
        Assert.NotNull(Servico.SemFibra([Item(TipoSuplemento.Palma), Item(TipoSuplemento.Proteinado), Item(TipoSuplemento.Racao)]));
        // Silagem, feno, capineira e "outro" (bagaço, restolho) contam como fibra
        foreach (var fibra in new[] { TipoSuplemento.Silagem, TipoSuplemento.Feno, TipoSuplemento.Capineira, TipoSuplemento.Outro })
            Assert.Null(Servico.SemFibra([Item(TipoSuplemento.Palma), Item(fibra)]));
        // Sem palma, ou com a palma encerrada, não há aviso; a silagem que já parou não conta como fibra
        Assert.Null(Servico.SemFibra([Item(TipoSuplemento.Proteinado)]));
        Assert.Null(Servico.SemFibra([Item(TipoSuplemento.Palma, Hoje.AddDays(-1))]));
        Assert.NotNull(Servico.SemFibra([Item(TipoSuplemento.Palma), Item(TipoSuplemento.Silagem, Hoje.AddDays(-1))]));
    }

    [Fact]
    public void Textos_SemSiglaNemNumeroTecnico()
    {
        var p = Frases.Padrao.Palma;
        foreach (var texto in new[] { p.Texto, p.Fonte, p.SoPalma, p.SemFibra, p.Usar })
        {
            Assert.False(string.IsNullOrWhiteSpace(texto));
            Assert.DoesNotContain("matéria seca", texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("%", texto);
        }
    }
}
