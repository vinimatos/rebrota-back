using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Água do lote: o valor do formulário, o que pode salvar e o aviso depois de salvar.</summary>
public sealed class AguaDoLoteTestes
{
    private static readonly ServicoAguaDoLote Regra = new(Frases.Padrao);
    private static readonly Guid Represa1 = Guid.Parse("7c1a6b9e-1d2f-4a3b-9c8d-0e1f2a3b4c5d");
    private static readonly FonteDoLote NaRepresa = new(Represa1, null);
    private static readonly FonteDoLote NaCisterna = new(null, 42);

    [Fact]
    public void Valor_IdaEVolta()
    {
        Assert.Equal($"r:{Represa1}", NaRepresa.Valor);
        Assert.Equal("e:42", NaCisterna.Valor);
        Assert.Equal(FonteDoLote.ValorNenhuma, default(FonteDoLote).Valor);
        Assert.Equal(NaRepresa, FonteDoLote.Ler(NaRepresa.Valor));
        Assert.Equal(NaCisterna, FonteDoLote.Ler(NaCisterna.Valor));
        Assert.True(FonteDoLote.Ler(FonteDoLote.ValorNenhuma)!.Value.Vazia);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("r:")]
    [InlineData("r:abc")]
    [InlineData("e:-1")]
    [InlineData("x:42")]
    [InlineData("42")]
    public void Ler_ValorEstranho_Nulo(string? valor) => Assert.Null(FonteDoLote.Ler(valor));

    [Fact]
    public void Conferir_SemAguaDeHoje_PedeAPrincipal()
    {
        // O passo "Dizer onde cada lote bebe" só fica pronto com a água de hoje: a reserva sozinha não vale
        var problema = Regra.Conferir(default, NaCisterna);

        Assert.Equal(CampoAguaDoLote.Principal, problema!.Value.Campo);
        Assert.Equal(Frases.Padrao.AguaDoLote.EscolhaPrincipal, problema.Value.Mensagem);
    }

    [Fact]
    public void Conferir_ReservaIgualAHoje_Recusa()
    {
        var problema = Regra.Conferir(NaRepresa, NaRepresa);

        Assert.Equal(CampoAguaDoLote.Reserva, problema!.Value.Campo);
    }

    [Fact]
    public void Conferir_SoAAguaDeHoje_OuComReservaDiferente_Salva()
    {
        Assert.Null(Regra.Conferir(NaRepresa, default));
        Assert.Null(Regra.Conferir(NaRepresa, NaCisterna));
    }

    [Fact]
    public void Aviso_Mudou_DizOndeBebeEParaOndeVai()
    {
        var antes = new AguaDoLote(default, null, NaRepresa, "Represa 1");
        var depois = new AguaDoLote(NaRepresa, "Represa 1", NaCisterna, "Cisterna da casa");

        var aviso = Regra.Aviso(antes, depois, "Garrotes");

        Assert.True(aviso.Mudou);
        Assert.Equal("Água do lote Garrotes salva.", aviso.Titulo);
        Assert.Equal("Ele bebe em Represa 1. Se essa água acabar, ele vai para Cisterna da casa.", aviso.Mensagem);
        Assert.DoesNotContain("conta da fazenda", aviso.Mensagem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Aviso_SemReserva_DizQueNaoTem()
    {
        var aviso = Regra.Aviso(new AguaDoLote(default, null, default, null), new AguaDoLote(NaRepresa, "Represa 1", default, null), "Garrotes");

        Assert.Equal("Ele bebe em Represa 1. Não tem água de reserva.", aviso.Mensagem);
    }

    [Fact]
    public void Aviso_NadaMudou_JaEstavaAssim()
    {
        var agua = new AguaDoLote(NaRepresa, "Represa 1", NaCisterna, "Cisterna da casa");

        var aviso = Regra.Aviso(agua, agua, "Garrotes");

        Assert.False(aviso.Mudou);
        Assert.Equal("Já estava assim.", aviso.Titulo);
        Assert.StartsWith("Nada mudou na água do lote Garrotes.", aviso.Mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public void Frases_TodasPreenchidas()
    {
        var textos = Frases.Padrao.AguaDoLote;
        foreach (var propriedade in typeof(FrasesAguaDoLote).GetProperties())
            Assert.False(string.IsNullOrWhiteSpace((string?)propriedade.GetValue(textos)), $"Falta a frase aguaDoLote.{propriedade.Name}.");
        Assert.False(string.IsNullOrWhiteSpace(Frases.Padrao.Gado.Ganho.SemDadoCurto));
    }
}
