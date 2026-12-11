using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class EdicaoLoteTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ServicoGado Servico = new(Frases.Padrao, new ConfiguracaoGado());
    private static readonly Lote Vacas = new() { Id = Guid.NewGuid(), Nome = "Vacas paridas", Categoria = CategoriaLote.Vaca, Quantidade = 40, Ativo = true };

    [Fact]
    public void Alteracoes_SoOQueMudouComValoresDeLer()
    {
        Assert.Empty(ServicoGado.Alteracoes(Vacas, " Vacas paridas ", CategoriaLote.Vaca, 40));
        Assert.Equal(
            [("categoria", "Vacas", "Misto"), ("quantidade", "40", "1.038")],
            ServicoGado.Alteracoes(Vacas, "Vacas paridas", CategoriaLote.Misto, 1038));
        Assert.Equal([("nome", "Vacas paridas", "Vacas da manga")], ServicoGado.Alteracoes(Vacas, "Vacas da manga", CategoriaLote.Vaca, 40));
    }

    [Theory]
    [InlineData("40", 40, false)]
    [InlineData("1.200", 1200, false)]
    [InlineData("0", null, true)]
    [InlineData("12,5", null, true)]
    [InlineData("", null, true)]
    public void LerQuantidade(string texto, int? esperado, bool erro)
    {
        var (quantidade, mensagem) = ServicoGado.LerQuantidade(texto);
        Assert.Equal(esperado, quantidade);
        Assert.Equal(erro, mensagem is not null);
    }

    [Fact]
    public void ValidarNome()
    {
        Assert.Null(ServicoGado.ValidarNome("Garrotes"));
        Assert.NotNull(ServicoGado.ValidarNome("  "));
        Assert.NotNull(ServicoGado.ValidarNome(new string('a', 61)));
    }

    [Fact]
    public void Encerramento_DataAteHojeENaoAntesDeChegarOndeEsta()
    {
        Assert.Null(ServicoGado.ValidarEncerramento(Hoje, Hoje, new DateOnly(2026, 10, 1)));
        Assert.NotNull(ServicoGado.ValidarEncerramento(null, Hoje, null));
        Assert.NotNull(ServicoGado.ValidarEncerramento(Hoje.AddDays(1), Hoje, null));
        Assert.NotNull(ServicoGado.ValidarEncerramento(new DateOnly(2026, 9, 30), Hoje, new DateOnly(2026, 10, 1)));
    }

    [Fact]
    public void Historico_EdicoesEEncerramento()
    {
        var encerrado = new Lote { Nome = "Vacas paridas", Ativo = false, EncerradoEm = Hoje, MotivoEncerramento = MotivoEncerramento.Vendido };

        var eventos = Servico.HistoricoDeEdicoes([new AlteracaoLote(new DateOnly(2026, 11, 2), "quantidade", "40", "38")], encerrado);

        Assert.Equal(
        [
            new EventoLote(new DateOnly(2026, 11, 2), TipoEventoLote.Alterado, "Quantidade mudou: 40 → 38") { Campo = "Quantidade mudou", Antes = "40", Depois = "38" },
            new EventoLote(Hoje, TipoEventoLote.Encerrado, "Lote encerrado: vendido"),
        ], eventos);
    }
}
