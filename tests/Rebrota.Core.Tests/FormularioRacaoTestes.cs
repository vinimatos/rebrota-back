using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class FormularioRacaoTestes
{
    private static ItemRacaoDigitado Item(TipoSuplemento tipo, bool marcado = true, string? kg = "1", string? preco = null, string? nome = null) =>
        new(tipo, marcado, nome, kg, preco);

    [Fact]
    public void VariosDeUmaVez()
    {
        var (itens, erros) = FormularioRacao.Validar(
        [
            Item(TipoSuplemento.SalMineral, kg: "0,1", preco: "3,50"),
            Item(TipoSuplemento.Proteinado, kg: "0.4"),
            Item(TipoSuplemento.Silagem, marcado: false, kg: null),
            Item(TipoSuplemento.Palma, kg: "15", nome: " Gigante "),
        ], []);

        Assert.Empty(erros);
        Assert.Equal(
        [
            new NovoSuplemento(TipoSuplemento.SalMineral, null, 0.1m, 3.5m),
            new NovoSuplemento(TipoSuplemento.Proteinado, null, 0.4m, null),
            new NovoSuplemento(TipoSuplemento.Palma, "Gigante", 15m, null),
        ], itens);
    }

    [Fact]
    public void NadaMarcadoPedeParaMarcar()
    {
        var (itens, erros) = FormularioRacao.Validar([Item(TipoSuplemento.Racao, marcado: false)], []);

        Assert.Empty(itens);
        Assert.Equal("Marque pelo menos uma coisa que ele come.", erros[FormularioRacao.CampoItens]);
    }

    [Fact]
    public void ErroFicaNoCampoDoItemCertoENadaEGravado()
    {
        var (itens, erros) = FormularioRacao.Validar(
            [Item(TipoSuplemento.SalMineral, kg: "0,1"), Item(TipoSuplemento.Proteinado, kg: ""), Item(TipoSuplemento.Racao, kg: "2", preco: "abc")], []);

        Assert.Empty(itens);
        Assert.Equal(["Itens[1].Kg", "Itens[2].Preco"], erros.Keys.Order());
        Assert.Contains("proteinado", erros["Itens[1].Kg"]);
    }

    [Fact]
    public void TipoQueJaEstaEmUsoNaoEntraDeNovo()
    {
        var (itens, erros) = FormularioRacao.Validar([Item(TipoSuplemento.SalMineral), Item(TipoSuplemento.Proteinado)], [TipoSuplemento.SalMineral]);

        Assert.Empty(itens);
        Assert.StartsWith("Ele já come sal mineral.", erros["Itens[0].Marcado"]);
    }
}
