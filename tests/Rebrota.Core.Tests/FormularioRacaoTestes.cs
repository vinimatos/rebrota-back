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

    private static readonly DateOnly Hoje = new(2026, 12, 13);

    private static Suplemento Registro(long id, DateOnly desde, DateOnly? ate = null, TipoSuplemento tipo = TipoSuplemento.ProteicoEnergetico) =>
        new(id, tipo, null, 0.46m, 2.8m, desde, ate);

    [Fact]
    public void Inicio_NuncaDepoisDeHoje_NemSemData()
    {
        Assert.Equal("Informe desde quando.", FormularioRacao.ErroDoInicio(null, Hoje, null, null, []));
        Assert.Equal("A data não pode ser depois de hoje.", FormularioRacao.ErroDoInicio(Hoje.AddDays(1), Hoje, null, null, []));
        Assert.Null(FormularioRacao.ErroDoInicio(Hoje.AddDays(-60), Hoje, null, null, []));
    }

    [Fact]
    public void Inicio_NaCorrecao_PodeVoltarNoTempo_MasNaoAntesDoRegistroAnteriorDoMesmoTipo()
    {
        // Lançou hoje o proteico que começou no dia 1º: a correção aceita a data certa
        var hojeLancado = Registro(2, Hoje);
        Assert.Null(FormularioRacao.ErroDoInicio(new DateOnly(2026, 12, 1), Hoje, null, hojeLancado, [hojeLancado]));

        // Outro proteico foi dado até o dia 5: o novo não pode começar antes (os dois contariam juntos no estoque)
        var anterior = Registro(1, new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 5));
        var erro = FormularioRacao.ErroDoInicio(new DateOnly(2026, 12, 1), Hoje, null, hojeLancado, [anterior, hojeLancado]);
        Assert.Equal("Até 5 de dezembro o lote comia outro proteico-energético: o início não pode ser antes disso.", erro);
        Assert.Null(FormularioRacao.ErroDoInicio(new DateOnly(2026, 12, 5), Hoje, null, hojeLancado, [anterior, hojeLancado]));

        // O sal que parou no mesmo dia não trava a data do proteico (outro tipo)
        var sal = Registro(3, new DateOnly(2026, 10, 1), Hoje, TipoSuplemento.SalMineral);
        Assert.Null(FormularioRacao.ErroDoInicio(new DateOnly(2026, 12, 1), Hoje, null, hojeLancado, [sal, hojeLancado]));
    }

    [Fact]
    public void Inicio_NaTroca_NaoAntesDoQueEleComeAgora()
    {
        var emUso = Registro(1, new DateOnly(2026, 12, 1));
        Assert.StartsWith("A troca não pode ser antes de 1 de dezembro",
            FormularioRacao.ErroDoInicio(new DateOnly(2026, 11, 30), Hoje, emUso, null, [emUso]));
    }
}
