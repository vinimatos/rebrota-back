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
    public void TemUreia_SoNosTiposQuePodemTer()
    {
        var (itens, erros) = FormularioRacao.Validar(
        [
            Item(TipoSuplemento.SalMineral, kg: "0,1") with { TemUreia = true },
            Item(TipoSuplemento.Proteinado, kg: "0,4") with { TemUreia = false },
            Item(TipoSuplemento.Racao, kg: "2"),
            Item(TipoSuplemento.Silagem, kg: "15") with { TemUreia = true },
        ], []);

        Assert.Empty(erros);
        Assert.Equal([true, false, null, null], itens.Select(i => i.TemUreia));
    }

    [Theory]
    [InlineData(TipoSuplemento.SalMineral, null, true, true)]
    [InlineData(TipoSuplemento.SalMineral, null, false, false)]
    [InlineData(TipoSuplemento.SalMineral, null, null, false)]
    [InlineData(TipoSuplemento.SalMineral, "Sal ureado", null, true)]
    [InlineData(TipoSuplemento.Outro, "Ureia pecuária", null, true)]
    [InlineData(TipoSuplemento.Outro, "Milho moído", null, false)]
    public void ComUreia_RespostaOuNome_NaoSeiNaoConta(TipoSuplemento tipo, string? nome, bool? temUreia, bool comUreia) =>
        Assert.Equal(comUreia, new Suplemento(1, tipo, nome, 0.1m, null, Hoje, null, TemUreia: temUreia).ComUreia);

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
        var (itens, erros) = FormularioRacao.Validar([Item(TipoSuplemento.SalMineral), Item(TipoSuplemento.Proteinado)], [new ProdutoRacao(TipoSuplemento.SalMineral, "Fosbovi")]);

        Assert.Empty(itens);
        Assert.StartsWith("Ele já come sal mineral.", erros["Itens[0].Marcado"]);
    }

    [Fact]
    public void Outro_SemNome_PedeQualInsumo_JuntoComOsOutrosErros()
    {
        var (itens, erros) = FormularioRacao.Validar([Item(TipoSuplemento.Outro, nome: "  ", kg: "")], []);

        Assert.Empty(itens);
        Assert.Equal(FormularioRacao.ErroOutroSemNome, erros["Itens[0].Nome"]);
        Assert.True(erros.ContainsKey("Itens[0].Kg"));
    }

    [Fact]
    public void Outro_VariosInsumosNoMesmoLote_CadaUmComONome()
    {
        var (itens, erros) = FormularioRacao.Validar(
            [Item(TipoSuplemento.Outro, nome: "Milho grão moído", kg: "2"), Item(TipoSuplemento.Outro, nome: "Caroço de algodão", kg: "1"),
             Item(TipoSuplemento.Outro, nome: "Ureia pecuária", kg: "0,05")],
            [new ProdutoRacao(TipoSuplemento.Outro, "Farelo de soja")]);

        Assert.Empty(erros);
        Assert.Equal(["Milho grão moído", "Caroço de algodão", "Ureia pecuária"], itens.Select(i => i.Nome));
    }

    [Fact]
    public void Outro_OMesmoInsumoNaoEntraDuasVezes_NemOQueOLoteJaCome()
    {
        var (itens, erros) = FormularioRacao.Validar(
            [Item(TipoSuplemento.Outro, nome: "Uréia"), Item(TipoSuplemento.Outro, nome: "Milho"), Item(TipoSuplemento.Outro, nome: " milho ")],
            [new ProdutoRacao(TipoSuplemento.Outro, "ureia")]);

        Assert.Empty(itens);
        Assert.StartsWith("Ele já come uréia.", erros["Itens[0].Nome"]);
        Assert.False(erros.ContainsKey("Itens[1].Nome"));
        Assert.Equal("Esse insumo já está na lista.", erros["Itens[2].Nome"]);
    }

    [Fact]
    public void Protocolo_SegueComOItem()
    {
        var item = Assert.Single(FormularioRacao.Validar([Item(TipoSuplemento.Racao) with { ProtocoloId = 7 }], []).Itens);
        Assert.Equal(7, item.ProtocoloId);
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

    // ------------------------------------------------------------------ pelo lote todo, em kg ou em sacos
    private static ItemRacaoDigitado PeloLote(string? quantidade, string? kgSaco = null) =>
        new(TipoSuplemento.ProteicoEnergetico, true, null, null, null, PeloLote: true, Quantidade: quantidade, KgSaco: kgSaco);

    [Fact]
    public void PeloLote_UmSacoDe30KgParaOs64_GuardaOTotalEOPorAnimal()
    {
        var (itens, erros) = FormularioRacao.Validar([PeloLote("1", "30")], [], animaisDoLote: 64);

        Assert.Empty(erros);
        var item = Assert.Single(itens);
        Assert.Equal((0.469m, (decimal?)30m, (decimal?)30m), (item.KgDiaPorAnimal, item.KgDiaDoLote, item.KgSaco));
    }

    [Fact]
    public void PeloLote_EmKg_SemPesoDeSaco()
    {
        var item = Assert.Single(FormularioRacao.Validar([PeloLote("45,5")], [], animaisDoLote: 100).Itens);
        Assert.Equal((0.455m, (decimal?)45.5m, (decimal?)null), (item.KgDiaPorAnimal, item.KgDiaDoLote, item.KgSaco));
    }

    [Theory]
    [InlineData("0", null, 64, "Itens[0].Quantidade")]
    [InlineData("1", "0", 64, "Itens[0].KgSaco")]
    [InlineData("1", "30", 0, "Itens[0].Quantidade")]
    [InlineData("300", "30", 2, "Itens[0].Quantidade")]
    public void PeloLote_Erros(string quantidade, string? kgSaco, int animais, string campo)
    {
        var (itens, erros) = FormularioRacao.Validar([PeloLote(quantidade, kgSaco)], [], animais);
        Assert.Empty(itens);
        Assert.True(erros.ContainsKey(campo), string.Join(" | ", erros));
    }

    [Fact]
    public void Quantidade_DoJeitoQueOProdutorInformou()
    {
        var t = Frases.Padrao.Gado;
        var porAnimal = new Suplemento(1, TipoSuplemento.ProteicoEnergetico, null, 0.46m, 2.8m, Hoje, null);
        Assert.Equal("0,46 kg por animal por dia", QuantidadeDaComida.Texto(porAnimal, t));
        Assert.Equal("1 saco de 30 kg por dia para o lote todo (0,47 kg por animal)",
            QuantidadeDaComida.Texto(porAnimal with { KgDiaPorAnimal = 0.469m, KgDiaDoLote = 30m, KgSaco = 30m }, t));
        Assert.Equal("45 kg por dia para o lote todo (0,45 kg por animal)",
            QuantidadeDaComida.Texto(porAnimal with { KgDiaPorAnimal = 0.45m, KgDiaDoLote = 45m }, t));
        Assert.Equal("2,5 sacos de 30 kg", QuantidadeDaComida.Sacos(2.5m, 30m, t));
    }
}
