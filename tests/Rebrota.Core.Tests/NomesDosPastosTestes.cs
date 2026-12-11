using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>"Nomes dos pastos": trocar o nome de uma ou de várias áreas de uma vez.</summary>
public class NomesDosPastosTestes
{
    private static readonly Guid Aberta = Guid.NewGuid(), Caatinga = Guid.NewGuid(), Velha = Guid.NewGuid();
    private static readonly Dictionary<Guid, string> Atuais = new() { [Aberta] = "Área aberta 11111", [Caatinga] = "Caatinga" };
    private static readonly NomeEmUso[] EmUso =
        [new(Aberta, "Área aberta 11111"), new(Aberta, "Área aberta"), new(Caatinga, "Caatinga"), new(Velha, "Manga velha")];

    [Fact]
    public void Conferir_SoOQueMudou()
    {
        var (novos, erros) = NomesDosPastos.Conferir(new Dictionary<Guid, string?> { [Aberta] = "  Manga do riacho ", [Caatinga] = "Caatinga" }, Atuais, EmUso);
        Assert.Empty(erros);
        Assert.Equal("Manga do riacho", Assert.Single(novos).Value);
    }

    [Fact]
    public void Conferir_PodeVoltarAoNomeOriginalDaPropriaArea()
    {
        var (novos, erros) = NomesDosPastos.Conferir(new Dictionary<Guid, string?> { [Aberta] = "Área aberta" }, Atuais, EmUso);
        Assert.Empty(erros);
        Assert.Single(novos);
    }

    [Fact]
    public void Conferir_NomeDeOutraAreaOuRepetidoNaMesmaVez_DaErroNoCampo()
    {
        var (_, erros) = NomesDosPastos.Conferir(new Dictionary<Guid, string?> { [Aberta] = "caatinga" }, Atuais, EmUso);
        Assert.Contains("Caatinga", erros[Aberta], StringComparison.OrdinalIgnoreCase);

        var (novos, repetidos) = NomesDosPastos.Conferir(new Dictionary<Guid, string?> { [Aberta] = "Manga", [Caatinga] = "MANGA" }, Atuais, EmUso);
        Assert.Equal(2, repetidos.Count);
        Assert.Empty(novos);

        // O nome de uma área desativada que volta se a divisão for desfeita também está tomado
        Assert.True(NomesDosPastos.Conferir(new Dictionary<Guid, string?> { [Caatinga] = "Manga velha" }, Atuais, EmUso).Erros.ContainsKey(Caatinga));
    }

    [Fact]
    public void Conferir_NomeVazioOuAreaDeFora_NaoPassa()
    {
        var (novos, erros) = NomesDosPastos.Conferir(new Dictionary<Guid, string?> { [Aberta] = " ", [Guid.NewGuid()] = "Outra" }, Atuais, EmUso);
        Assert.True(erros.ContainsKey(Aberta));
        Assert.Empty(novos);
    }
}
