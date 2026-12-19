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
    public void Quantidade_MotivoEDiaDaMudanca()
    {
        Assert.False(ServicoGado.LerMotivoDaQuantidade("mudou"));
        Assert.True(ServicoGado.LerMotivoDaQuantidade(" Corrigiu "));
        Assert.Null(ServicoGado.LerMotivoDaQuantidade(null));
        Assert.Null(ServicoGado.LerMotivoDaQuantidade("outro"));

        // O limite: o dia em que o lote chegou na fazenda (o primeiro lugar dele)
        var chegou = new LoteLocal { Desde = new DateOnly(2026, 9, 1), Ate = new DateOnly(2026, 10, 1) };
        var agora = new LoteLocal { Desde = new DateOnly(2026, 10, 1) };
        var limite = ServicoGado.QuantidadeMudaDesde([agora, chegou]);
        Assert.Equal(new DateOnly(2026, 9, 1), limite);
        Assert.Null(ServicoGado.QuantidadeMudaDesde([]));

        Assert.Null(ServicoGado.ValidarMudancaDaQuantidade(Hoje, Hoje, limite));
        Assert.Null(ServicoGado.ValidarMudancaDaQuantidade(new DateOnly(2026, 9, 1), Hoje, limite));
        Assert.Null(ServicoGado.ValidarMudancaDaQuantidade(new DateOnly(2026, 1, 1), Hoje, null));
        Assert.Equal("Informe quando o gado entrou ou saiu.", ServicoGado.ValidarMudancaDaQuantidade(null, Hoje, limite));
        Assert.Equal("A data não pode ser depois de hoje.", ServicoGado.ValidarMudancaDaQuantidade(Hoje.AddDays(1), Hoje, limite));
        Assert.Contains("quando o lote chegou na fazenda", ServicoGado.ValidarMudancaDaQuantidade(new DateOnly(2026, 8, 31), Hoje, limite));
    }

    [Fact]
    public void Historico_CorrecaoDoNumeroAparecePorNome()
    {
        var ativo = new Lote { Nome = "Garrotes", Ativo = true };
        var evento = Assert.Single(Servico.HistoricoDeEdicoes([new AlteracaoLote(new DateOnly(2026, 11, 2), "quantidade", "1.200", "1.000", Correcao: true)], ativo));
        Assert.Equal("Quantidade corrigida: 1.200 → 1.000", evento.Texto);
        Assert.Equal("Quantidade corrigida", evento.Campo);
    }

    [Fact]
    public void Historico_QuantidadeComoOLoteEstavaNoDia()
    {
        // A edição tirou 10 em 1/12 (100 → 90); dias depois lançou a morte de 1 em 20/11, gravada como "90 → 89". No dia
        // 20/11 o lote tinha 100: o histórico mostra 100 → 99 e, em 1/12, 99 → 89
        var lote = new Lote { Nome = "Garrotes", Ativo = true, Quantidade = 89 };
        var eventos = Servico.HistoricoDeEdicoes(
            [new AlteracaoLote(new DateOnly(2026, 11, 20), "quantidade", "90", "89"), new AlteracaoLote(new DateOnly(2026, 12, 1), "quantidade", "100", "90")], lote);
        Assert.Equal([("100", "99"), ("99", "89")], eventos.Select(e => (e.Antes, e.Depois)));

        // Em ordem, os números ficam os gravados, sempre com o ponto do milhar (a morte e a venda gravam "1200")
        var emOrdem = ServicoGado.QuantidadeNoDia(
            [new AlteracaoLote(new DateOnly(2026, 11, 1), "quantidade", "1200", "1199"), new AlteracaoLote(new DateOnly(2026, 11, 2), "nome", "A", "B"),
             new AlteracaoLote(new DateOnly(2026, 11, 5), "quantidade", "1.199", "1.000", Correcao: true)], 1000);
        Assert.Equal([("1.200", "1.199"), ("A", "B"), ("1.199", "1.000")], emOrdem.Select(a => (a.Antes, a.Depois)));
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
