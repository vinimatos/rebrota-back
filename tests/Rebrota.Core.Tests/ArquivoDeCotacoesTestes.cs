using System.Text;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public sealed class ArquivoDeCotacoesTestes
{
    // Como o job gera (boi gordo na Bahia, 21/12/2026), cortado: Eunápolis veio duas vezes com preços diferentes
    private const string ArquivoDoJob = """
        {
          "produto": "Boi gordo (15 kg)",
          "estado": "BA",
          "fonte": "https://www.agrolink.com.br/cotacoes/boi-gordo-15kg/ba",
          "ultima_coleta": "2026-12-21T00:20:26-03:00",
          "registros": [
            { "data_cotacao": "2026-12-21", "praca": "Alagoinhas", "uf": "BA", "preco_arroba": 410.0, "variacao_pct": -2.4, "repetida_no_dia": false },
            { "data_cotacao": "2026-12-21", "praca": "Angical", "uf": "BA", "preco_arroba": 388.0, "variacao_pct": -0.8, "repetida_no_dia": false },
            { "data_cotacao": "2026-12-21", "praca": "Eunápolis", "uf": "BA", "preco_arroba": 384.0, "variacao_pct": -0.5, "repetida_no_dia": true },
            { "data_cotacao": "2026-12-21", "praca": "Eunápolis", "uf": "BA", "preco_arroba": 388.0, "variacao_pct": -0.8, "repetida_no_dia": true },
            { "data_cotacao": "2026-12-21", "praca": "Feira de Santana", "uf": "BA", "preco_arroba": 405.0, "variacao_pct": -3.6, "repetida_no_dia": false }
          ]
        }
        """;

    private static readonly DateOnly Hoje = new(2026, 12, 21);
    private static readonly Guid Envio = Guid.Parse("8d3b1f0e-5a4c-4c1e-9f6a-2b7d9e0c1a23");

    private static byte[] Bytes(string json) => Encoding.UTF8.GetBytes(json);

    private static ArquivoLido Lido(string json) => ArquivoDeCotacoes.Ler(Bytes(json)).Lido!;

    private static Cotacao Cotacao(string praca, decimal preco, DateOnly data, DateTimeOffset? excluida = null) =>
        new(1, null, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, null, praca, ServicoCotacao.ChavePraca(praca), "BA", data, preco,
            OrigemCotacao.Manual, "Agrolink", null, null, DateTimeOffset.UnixEpoch, excluida);

    private static string Registros(params string[] registros) =>
        $$"""{ "produto": "Boi gordo (15 kg)", "estado": "BA", "registros": [{{string.Join(",", registros)}}] }""";

    [Fact]
    public void Ler_OArquivoDoJob_ComOsRegistrosEOEnderecoDaFonte()
    {
        var (lido, problema) = ArquivoDeCotacoes.Ler(Bytes(ArquivoDoJob));

        Assert.Null(problema);
        Assert.Equal("Boi gordo (15 kg)", lido!.Produto);
        Assert.Equal("https://www.agrolink.com.br/cotacoes/boi-gordo-15kg/ba", lido.Url);
        Assert.Equal(5, lido.Registros.Count);
        Assert.Equal(new RegistroDoArquivo("Alagoinhas", "BA", Hoje, 410m), lido.Registros[0]);
        Assert.Equal(new RegistroDoArquivo("Eunápolis", "BA", Hoje, 384m), lido.Registros[2]);
    }

    [Fact]
    public void Ler_AceitaBomPrecoEmTextoDataBrasileiraEUfDoEstado()
    {
        var json = Registros("""{ "data": "21/12/2026", "praca": "Itapetinga", "preco": "375,50" }""");
        var lido = ArquivoDeCotacoes.Ler([.. Encoding.UTF8.Preamble, .. Bytes(json)]).Lido!;

        Assert.Equal(new RegistroDoArquivo("Itapetinga", "BA", Hoje, 375.5m), Assert.Single(lido.Registros));
        Assert.Null(lido.Url);
    }

    [Theory]
    [InlineData("", "Escolha o arquivo JSON das cotações.")]
    [InlineData("praça;preço\nAlagoinhas;410", "Não deu para ler o arquivo: mande o JSON das cotações, como o job gera.")]
    [InlineData("""[{ "praca": "Alagoinhas" }]""", "O arquivo não tem a lista \"registros\": mande o JSON das cotações, como o job gera.")]
    [InlineData("""{ "registros": [] }""", "O arquivo não tem nenhuma cotação.")]
    public void Ler_ArquivoQueNaoEDoJob_DizOProblema(string conteudo, string esperado)
    {
        var (lido, problema) = ArquivoDeCotacoes.Ler(Bytes(conteudo));

        Assert.Null(lido);
        Assert.Equal(esperado, problema);
    }

    [Fact]
    public void Ler_ArquivoGrandeDemais_NemLe()
    {
        var (lido, problema) = ArquivoDeCotacoes.Ler(new byte[ArquivoDeCotacoes.MaximoDeBytes + 1]);

        Assert.Null(lido);
        Assert.Equal("O arquivo passa de 1 MB: mande o JSON das cotações, como o job gera.", problema);
    }

    [Theory]
    [InlineData("Boi gordo (15 kg)", CategoriaCotacao.BoiGordo)]
    [InlineData("Vaca gorda", CategoriaCotacao.VacaGorda)]
    [InlineData("NOVILHA GORDA (15 kg)", CategoriaCotacao.NovilhaGorda)]
    [InlineData("Boi magro", CategoriaCotacao.BoiMagro)]
    [InlineData("Arroba", null)]
    [InlineData(null, null)]
    public void CategoriaDoProduto_PeloNome(string? produto, CategoriaCotacao? esperada) =>
        Assert.Equal(esperada, ArquivoDeCotacoes.CategoriaDoProduto(produto));

    [Fact]
    public void Envio_OMesmoParaOMesmoArquivo_DiferenteEntreCategorias()
    {
        var boi = ArquivoDeCotacoes.Envio(CategoriaCotacao.BoiGordo, Bytes(ArquivoDoJob));

        Assert.Equal(boi, ArquivoDeCotacoes.Envio(CategoriaCotacao.BoiGordo, Bytes(ArquivoDoJob)));
        Assert.NotEqual(boi, ArquivoDeCotacoes.Envio(CategoriaCotacao.VacaGorda, Bytes(ArquivoDoJob)));
        Assert.NotEqual(boi, ArquivoDeCotacoes.Envio(CategoriaCotacao.BoiGordo, Bytes(ArquivoDoJob + " ")));
    }

    [Fact]
    public void Separar_LancaSemConferir_SoARepetidaComPrecosDiferentesFicaParaEscolher()
    {
        // Feira de Santana caiu bem mais de 15% do último: no arquivo não há conferência, vai assim mesmo
        var ultimas = new[] { Cotacao("Feira de Santana", 500m, Hoje.AddDays(-1)), Cotacao("Eunápolis", 386m, Hoje.AddDays(-1)) };

        var separado = ArquivoDeCotacoes.Separar(CategoriaCotacao.BoiGordo, Lido(ArquivoDoJob), [], ultimas, Envio, Hoje);

        Assert.Equal(["Alagoinhas", "Angical", "Feira de Santana"], separado.Lancar.Select(c => c.Praca));
        Assert.All(separado.Lancar, c => Assert.Equal((Hoje, "BA"), (c.Data, c.Uf)));
        Assert.Equal(405m, separado.Lancar[2].Preco);
        var repetida = Assert.Single(separado.Repetidas);
        Assert.Equal(("Eunápolis", "BA", Hoje), (repetida.Praca, repetida.Uf, repetida.Data));
        Assert.Equal([384m, 388m], repetida.Precos);
        Assert.Equal(386m, repetida.Ultima!.Preco);
        Assert.Equal(0, separado.JaEstavam);
        Assert.Empty(separado.DeFora);
        Assert.Equal(2, separado.Novas); // Alagoinhas e Angical o sistema ainda não acompanhava
    }

    [Fact]
    public void Separar_AMesmaPracaComOMesmoPreco_VaiUmaVezSo()
    {
        var json = Registros(
            """{ "data_cotacao": "2026-12-21", "praca": "Salvador", "uf": "BA", "preco_arroba": 410 }""",
            """{ "data_cotacao": "2026-12-21", "praca": "SALVADOR ", "uf": "ba", "preco_arroba": 410.00 }""");

        var separado = ArquivoDeCotacoes.Separar(CategoriaCotacao.BoiGordo, Lido(json), [], [], Envio, Hoje);

        Assert.Equal(410m, Assert.Single(separado.Lancar).Preco);
        Assert.Empty(separado.Repetidas);
    }

    [Fact]
    public void Separar_ComONomeDeCostumeDaPraca_EUmCodigoPorPracaEDia()
    {
        var json = Registros(
            """{ "data_cotacao": "2026-12-20", "praca": "FEIRA DE SANTANA", "uf": "BA", "preco_arroba": 404 }""",
            """{ "data_cotacao": "2026-12-21", "praca": "FEIRA DE SANTANA", "uf": "BA", "preco_arroba": 405 }""");

        var separado = ArquivoDeCotacoes.Separar(CategoriaCotacao.BoiGordo, Lido(json), [], [Cotacao("Feira de Santana", 400m, Hoje.AddDays(-5))], Envio, Hoje);

        Assert.Equal(["Feira de Santana", "Feira de Santana"], separado.Lancar.Select(c => c.Praca));
        Assert.NotEqual(separado.Lancar[0].Envio, separado.Lancar[1].Envio);
        Assert.Equal(ServicoCotacao.EnvioDaPraca(Envio, "BA|feira de santana|2026-12-21"), separado.Lancar[1].Envio);
        Assert.Equal(0, separado.Novas);
    }

    [Fact]
    public void Separar_OQueJaEstaNoSistemaComOMesmoPreco_NaoVaiDeNovo()
    {
        // Alagoinhas já lançada com o mesmo preço; Angical com outro (vai: é o preço novo); Eunápolis já tem um dos dois
        // preços (a pessoa já escolheu); Feira de Santana com o mesmo preço, mas excluída (vai)
        var noSistema = new[]
        {
            Cotacao("Alagoinhas", 410m, Hoje), Cotacao("Angical", 390m, Hoje), Cotacao("Eunápolis", 388m, Hoje),
            Cotacao("Feira de Santana", 405m, Hoje, excluida: DateTimeOffset.UnixEpoch),
        };

        var separado = ArquivoDeCotacoes.Separar(CategoriaCotacao.BoiGordo, Lido(ArquivoDoJob), noSistema, [], Envio, Hoje);

        Assert.Equal(["Angical", "Feira de Santana"], separado.Lancar.Select(c => c.Praca));
        Assert.Empty(separado.Repetidas);
        Assert.Equal(2, separado.JaEstavam);
    }

    [Fact]
    public void Separar_AColetaDaNoite_ComODiaDeAmanha_Entra()
    {
        // Coletado às 23h22 do dia 20, já com o dia 21
        var separado = ArquivoDeCotacoes.Separar(CategoriaCotacao.BoiGordo, Lido(ArquivoDoJob), [], [], Envio, Hoje.AddDays(-1));

        Assert.Empty(separado.DeFora);
        Assert.Equal(["Alagoinhas", "Angical", "Feira de Santana"], separado.Lancar.Select(c => c.Praca));
        Assert.All(separado.Lancar, c => Assert.Equal(Hoje, c.Data));
        Assert.Equal("Eunápolis", Assert.Single(separado.Repetidas).Praca);
        // Dois dias antes, não
        Assert.Equal(5, ArquivoDeCotacoes.Separar(CategoriaCotacao.BoiGordo, Lido(ArquivoDoJob), [], [], Envio, Hoje.AddDays(-2)).DeFora.Count);
    }

    [Fact]
    public void Separar_ORegistroComProblema_FicaDeForaComOMotivo()
    {
        var json = Registros(
            """{ "data_cotacao": "2026-12-21", "praca": "Itabuna", "uf": "BA", "preco_arroba": 4100 }""",
            """{ "data_cotacao": "2026-12-23", "praca": "Jequié", "uf": "BA", "preco_arroba": 388 }""",
            """{ "data_cotacao": "2026-12-21", "praca": "", "uf": "BA", "preco_arroba": 388 }""",
            """{ "data_cotacao": "2026-12-21", "praca": "Ilhéus", "uf": "XX", "preco_arroba": null }""",
            """ "Salvador 410" """,
            """{ "data_cotacao": "2026-12-21", "praca": "Salvador", "uf": "BA", "preco_arroba": 410 }""");

        var separado = ArquivoDeCotacoes.Separar(CategoriaCotacao.BoiGordo, Lido(json), [], [], Envio, Hoje);

        Assert.Equal("Salvador", Assert.Single(separado.Lancar).Praca);
        Assert.Equal(
            [new("Itabuna", "preço"), new("Jequié", "dia"), new(null, "praça"), new("Ilhéus", "UF, preço"), new(null, "praça, UF, dia, preço")],
            separado.DeFora);
    }
}
