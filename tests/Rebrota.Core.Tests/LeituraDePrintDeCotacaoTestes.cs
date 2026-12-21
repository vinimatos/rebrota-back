using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public sealed class LeituraDePrintDeCotacaoTestes
{
    // O que o Tesseract leu de um print da tabela do Agrolink (boi gordo na Bahia, 21/12/2026), sem mexer: a estrela
    // vira "sr" ou "“", a seta ▼ vira "v" e às vezes a vírgula da variação some ("v24%" é 2,4%)
    private const string PrintAgrolink = """
        21/12/2026
        Alagoinhas (BA) 410,00 v24% 21/12/26 Diário | Histórico
        “Angical (BA) 388,00 v0,8% 21/12/26 Diário | Histórico
        Baianópolis (BA) 388,00 v0,8% 21/12/26 Diário | Histórico
        Barreiras (BA) 388,00 v0,8% 21/12/26 Diário | Histórico
        Cristópolis (BA) 388,00 v0,8% 21/12/26 Diário | Histórico
        — sr Eunápolis (BA) 388,00 v0,8% 21/12/26 Diário | Histórico
        Eunápolis (BA) 384,00 v0,5% 21/12/26 Diário | Histórico
        |
        Feira de Santana (BA) 405,00 v36% 21/12/26 Diário | Histórico
        “4
        """;

    private static readonly DateOnly Hoje = new(2026, 12, 21);

    private static Cotacao Ultima(string praca, decimal preco, DateOnly data) =>
        new(1, null, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, null, praca, ServicoCotacao.ChavePraca(praca), "BA", data, preco,
            OrigemCotacao.Manual, "Agrolink", null, null, DateTimeOffset.UnixEpoch);

    [Fact]
    public void Ler_PegaPracaPrecoVariacaoEDia_DoTextoDoPrint()
    {
        var lido = LeituraDePrintDeCotacao.Ler(PrintAgrolink);

        Assert.Equal(8, lido.Linhas.Count);
        Assert.Equal(0, lido.NaoLidas);
        Assert.Equal(new LinhaDoPrint("Alagoinhas", "BA", 410m, 2.4m, -1, Hoje), lido.Linhas[0]);
        Assert.Equal("Angical", lido.Linhas[1].Praca);
        Assert.Equal(new LinhaDoPrint("Eunápolis", "BA", 388m, 0.8m, -1, Hoje), lido.Linhas[5]);
        Assert.Equal(new LinhaDoPrint("Feira de Santana", "BA", 405m, 3.6m, -1, Hoje), lido.Linhas[7]);
    }

    [Theory]
    [InlineData("Jequié (BA) 1.410,00 ▲1,2% 19/12/2026", 1410, 1.2, 1)]
    [InlineData("Jequié (BA) 410.00 a1,2% 19/12/26", 410, 1.2, 1)]
    [InlineData("Jequié (BA) 410,00 0,0% 19/12/26", 410, 0.0, 0)]
    [InlineData("Jequié (BA) 410,00", 410, null, 0)]
    public void Ler_FormatosDoPrecoEDaSeta(string linha, double preco, double? variacao, int sentido)
    {
        var lida = Assert.Single(LeituraDePrintDeCotacao.Ler(linha).Linhas);
        Assert.Equal((decimal)preco, lida.Preco);
        Assert.Equal(variacao is null ? null : (decimal)variacao.Value, lida.Variacao);
        Assert.Equal(sentido, lida.Sentido);
    }

    [Fact]
    public void Ler_LinhaDePracaQueNaoDeuParaLer_EntraNaConta_ECabecalhoNao()
    {
        var lido = LeituraDePrintDeCotacao.Ler("""
            Praça Preço (R$) Variação Atualização Freq. Ver
            Alagoinhas (8A) 410,00 v2,4% 21/12/26
            Alagoinhas (XX) 410,00 v2,4% 21/12/26
            Seção de notícias 21/12/2026
            """);
        Assert.Empty(lido.Linhas);
        Assert.Equal(2, lido.NaoLidas);
    }

    [Fact]
    public void Montar_LigaAPracaConhecida_ERepetidaComPrecosDiferentesVemDesmarcada()
    {
        var ultimas = new[]
        {
            Ultima("Alagoinhas", 420m, new(2026, 12, 16)),
            Ultima("Eunápolis", 391m, new(2026, 12, 16)),
            Ultima("Feira de Santana", 410m, new(2026, 12, 16)),
            Ultima("Salvador", 400m, new(2026, 12, 16)),
        };
        var dia = LeituraDePrintDeCotacao.Montar([LeituraDePrintDeCotacao.Ler(PrintAgrolink)], ultimas, Hoje);

        Assert.Equal(Hoje, dia.Data);
        Assert.Equal(8, dia.Lidas);
        var alagoinhas = Assert.Single(dia.Linhas, l => l.Praca == "Alagoinhas");
        Assert.True(alagoinhas.Lancar);
        Assert.Equal("▼ 2,4%", alagoinhas.Variacao);
        Assert.Null(alagoinhas.Confira);

        var eunapolis = dia.Linhas.Where(l => l.Praca == "Eunápolis").ToList();
        Assert.Equal([388m, 384m], eunapolis.Select(l => l.Preco));
        Assert.All(eunapolis, l => Assert.False(l.Lancar));
        Assert.All(eunapolis, l => Assert.Equal("Apareceu 2 vezes no print (R$ 388,00 e R$ 384,00): marque a certa.", l.Confira));

        var angical = Assert.Single(dia.Linhas, l => l.Praca == "Angical");
        Assert.Equal((false, true, null), (angical.Lancar, angical.Nova, angical.Confira));
        Assert.All(dia.Linhas.Where(l => l.Praca == "Eunápolis"), l => Assert.False(l.Nova));

        // A praça acompanhada que não estava no print vem por último, desmarcada e com o último preço
        var salvador = dia.Linhas[^1];
        Assert.Equal(("Salvador", false, false, 400m), (salvador.Praca, salvador.Lancar, salvador.DoPrint, salvador.Preco));
    }

    [Fact]
    public void Montar_PracaNovaRepetida_VemComOMotivoDaRepeticao()
    {
        var dia = LeituraDePrintDeCotacao.Montar([LeituraDePrintDeCotacao.Ler("Coribe (BA) 388,00 21/12/26\nCoribe (BA) 384,00 21/12/26")], [], Hoje);
        Assert.All(dia.Linhas, l => Assert.Equal((false, true, "Apareceu 2 vezes no print (R$ 388,00 e R$ 384,00): marque a certa."), (l.Lancar, l.Nova, l.Confira)));
    }

    [Fact]
    public void Montar_DoisPrintsQueSeCruzam_ViramUmaLinhaSo()
    {
        var a = LeituraDePrintDeCotacao.Ler("Alagoinhas (BA) 410,00 v2,4% 21/12/26\nBarreiras (BA) 388,00 v0,8% 21/12/26");
        var b = LeituraDePrintDeCotacao.Ler("Barreiras (BA) 388,00 v0,8% 21/12/26\nCocos (BA) 388,00 v0,8% 21/12/26");
        var dia = LeituraDePrintDeCotacao.Montar([a, b], [], Hoje);
        Assert.Equal(["Alagoinhas", "Barreiras", "Cocos"], dia.Linhas.Select(l => l.Praca));
    }

    [Fact]
    public void Montar_OutroDia_JaLancada_EMuitoLongeDoUltimo_VemDesmarcadas()
    {
        var ultimas = new[]
        {
            Ultima("Alagoinhas", 410m, Hoje),
            Ultima("Barreiras", 300m, new(2026, 12, 18)),
            Ultima("Cocos", 390m, new(2026, 12, 18)),
            Ultima("Coribe", 390m, new(2026, 12, 22)),
        };
        var dia = LeituraDePrintDeCotacao.Montar([LeituraDePrintDeCotacao.Ler("""
            Alagoinhas (BA) 410,00 v2,4% 21/12/26
            Barreiras (BA) 388,00 v0,8% 21/12/26
            Cocos (BA) 388,00 v0,8% 18/12/26
            Coribe (BA) 388,00 v0,8% 21/12/26
            Correntina (BA) 388,00 v0,8% 21/12/26
            """)], ultimas, Hoje);

        string? Confira(string praca) => Assert.Single(dia.Linhas, l => l.Praca == praca).Confira;
        Assert.Equal("Já lançada com esse preço nesse dia.", Confira("Alagoinhas"));
        Assert.Equal("Bem longe do último (R$ 300,00 em 18/12): confira no print.", Confira("Barreiras"));
        Assert.Equal("No print, atualizada em 18/12, não no dia do lançamento.", Confira("Cocos"));
        Assert.Equal("Já tem uma cotação mais nova (R$ 390,00 em 22/12).", Confira("Coribe"));
        Assert.All(dia.Linhas, l => Assert.False(l.Lancar));
    }

    [Fact]
    public void Montar_DiaDepoisDeHoje_NaoViraODia_EVemDesmarcada()
    {
        var dia = LeituraDePrintDeCotacao.Montar([LeituraDePrintDeCotacao.Ler("Alagoinhas (BA) 410,00 v2,4% 22/12/26")], [], Hoje);
        Assert.Equal(Hoje, dia.Data);
        Assert.Equal("No print, atualizada em 22/12, depois de hoje: confira o dia do print.", Assert.Single(dia.Linhas).Confira);
    }

    [Fact]
    public void Montar_SemNadaLido_ODiaEHoje()
    {
        var dia = LeituraDePrintDeCotacao.Montar([LeituraDePrintDeCotacao.Ler("nada aqui")], [], Hoje);
        Assert.Equal((Hoje, 0), (dia.Data, dia.Linhas.Count));
    }
}
