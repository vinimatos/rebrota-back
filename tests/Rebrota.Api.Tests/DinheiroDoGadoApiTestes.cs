using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>O dinheiro do rebanho: comparar, o suplemento se paga, vender (parte, reenvio, todos) e as vendas com a margem.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class DinheiroDoGadoApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task CompararESuplemento()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}";

        var comparar = (await CorpoAsync(await cliente.GetAsync($"{raiz}/lotes/{c.Lote}/comparar"))).GetProperty("data");
        Assert.True(comparar.GetProperty("semConta").ValueKind == JsonValueKind.String || comparar.GetProperty("comparacao").ValueKind == JsonValueKind.Object,
            comparar.ToString());
        var leite = (await CorpoAsync(await cliente.GetAsync($"{raiz}/lotes/{c.LoteLeite}/comparar?plano="))).GetProperty("data");
        Assert.Equal("Vacas de leite", leite.GetProperty("lote").GetString());

        var doLote = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado/suplemento?lote={c.Lote}"))).GetProperty("data");
        Assert.Equal(c.Lote, doLote.GetProperty("lote").GetGuid());
        Assert.False(doLote.GetProperty("enviado").GetBoolean());
        var conta = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado/suplemento?preco=2,80&peso=300&pct=0,3&arroba=300&com=0,6&sal=0,2"))).GetProperty("data");
        var resposta = conta.GetProperty("resposta");
        Assert.Equal(JsonValueKind.Object, resposta.ValueKind);
        Assert.True(resposta.GetProperty("sePaga").GetBoolean(), resposta.ToString());
        Assert.NotEqual(0, resposta.GetProperty("tabela").GetArrayLength());
        var errado = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado/suplemento?preco=2,80&peso=300&pct=0,3&arroba=abc"))).GetProperty("data");
        Assert.True(errado.GetProperty("erros").TryGetProperty("arroba", out _), errado.ToString());
    }

    [FatoComApi]
    public async Task Vender_ParteReenvioTodosEMargem()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}";

        var tela = (await CorpoAsync(await cliente.GetAsync($"{raiz}/lotes/{c.Lote}/venda?animais=10&arroba=310.5"))).GetProperty("data");
        Assert.Equal("10", tela.GetProperty("animais").GetString());
        Assert.Equal("310,5", tela.GetProperty("precoArroba").GetString());
        var demais = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/lotes/{c.Lote}/vendas",
            new { animais = "99", peso = "300", precoArroba = "310", data = c.Hoje }));
        Assert.True(demais.GetProperty("campos").TryGetProperty("animais", out _), demais.ToString());

        var venda = new { animais = "10", peso = "300", precoArroba = "310", comprador = "Frigorífico", data = c.Hoje, envio = Guid.NewGuid() };
        var vendeu = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/lotes/{c.Lote}/vendas", venda));
        Assert.True(vendeu.GetProperty("success").GetBoolean(), vendeu.ToString());
        Assert.Contains("20 animais", vendeu.GetProperty("data").GetProperty("detalhe").GetString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/lotes/{c.Lote}/vendas", venda))).GetProperty("data").GetProperty("jaRegistrado")
            .GetBoolean());
        Assert.Equal(20, (await new RepositorioGado(api.Fabrica).ObterAsync(c.Lote))!.Quantidade);

        var todos = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/lotes/{c.Lote}/vendas",
            new { animais = "20", valor = "60.000", data = c.Hoje, envio = Guid.NewGuid() }));
        Assert.Contains("encerrado", todos.GetProperty("data").GetProperty("detalhe").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{raiz}/lotes/{c.Lote}/venda")).StatusCode);

        var vendas = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado/vendas"))).GetProperty("data");
        Assert.Equal(2, vendas.GetProperty("vendas").GetArrayLength());
        var margem = Assert.Single(vendas.GetProperty("margens").EnumerateArray());
        Assert.Equal(c.Lote, margem.GetProperty("loteId").GetGuid());
        Assert.Equal(91_000m, margem.GetProperty("receita").GetDecimal());
    }

    [FatoComApi]
    public async Task VenderPeloBrinco_ContaFechaEReenvio()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";
        var outro = await new RepositorioAnimais(api.Fabrica).CriarAsync(c.Fazenda, c.Lote, "102", null, null, null, c.Dono)
            ?? throw new InvalidOperationException("Animal não gravou.");

        var tela = (await CorpoAsync(await cliente.GetAsync($"{raiz}/venda/animais"))).GetProperty("data");
        Assert.Equal(2, tela.GetProperty("animais").GetArrayLength());
        Assert.Equal(28, tela.GetProperty("semBrinco").GetInt32());
        var primeiro = tela.GetProperty("animais")[0];
        Assert.Equal(("101", 310m, false), (primeiro.GetProperty("brinco").GetString(), primeiro.GetProperty("pesoKg").GetDecimal(),
            primeiro.GetProperty("pesoVelho").GetBoolean()));
        Assert.Equal("arroba_carcaca", tela.GetProperty("padroes").GetProperty("forma").GetString());

        // (310 + 290) / 30 = 20 arrobas x R$ 330 = R$ 6.600, menos 1,5% de funrural
        var conta = (await CorpoAsync(await cliente.GetAsync(
            $"{raiz}/venda/animais/conta?peso=310&peso=290&forma=arroba_viva&preco=330&funrural=1,5&comissao=0"))).GetProperty("data");
        Assert.Empty(conta.GetProperty("erros").EnumerateObject());
        Assert.Equal(6501m, conta.GetProperty("conta").GetProperty("liquido").GetDecimal());
        Assert.Equal(2, conta.GetProperty("conta").GetProperty("linhas").GetArrayLength());
        var semRendimento = (await CorpoAsync(await cliente.GetAsync($"{raiz}/venda/animais/conta?peso=310&forma=arroba_carcaca&preco=318")))
            .GetProperty("data");
        Assert.True(semRendimento.GetProperty("erros").TryGetProperty("rendimento", out _), semRendimento.ToString());

        var venda = new
        {
            animais = new[] { new { id = c.Animal, peso = "310" }, new { id = outro, peso = "290" } },
            forma = "arroba_viva", preco = "330", funrural = "1,5", comissao = "0", frete = "", parcelas = "2", primeiraParcela = c.Hoje.AddDays(30),
            comprador = "Frigorífico", data = c.Hoje, envio = Guid.NewGuid(),
        };
        var vendeu = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/vendas/animais", venda));
        Assert.True(vendeu.GetProperty("success").GetBoolean(), vendeu.ToString());
        Assert.Contains("28 animais", vendeu.GetProperty("data").GetProperty("detalhe").GetString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/vendas/animais", venda))).GetProperty("data").GetProperty("jaRegistrado")
            .GetBoolean());
        Assert.Equal(28, (await new RepositorioGado(api.Fabrica).ObterAsync(c.Lote))!.Quantidade);
        Assert.Empty(await new RepositorioAnimais(api.Fabrica).DoLoteAsync(c.Lote));

        // O brinco que já saiu não é vendido de novo
        var deNovo = await cliente.PostAsJsonAsync($"{raiz}/vendas/animais", venda with { envio = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, deNovo.StatusCode);
        Assert.True((await CorpoAsync(deNovo)).GetProperty("campos").TryGetProperty("animais", out _));
        var vendas = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/gado/vendas"))).GetProperty("data");
        Assert.Equal(6501m, Assert.Single(vendas.GetProperty("vendas").EnumerateArray()).GetProperty("valor").GetDecimal());
    }

    [FatoComApi]
    public async Task VenderBezerros_PracasDoBoiSoParaComparar()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var gado = new RepositorioGado(api.Fabrica);
        var praca = "Praca Bezerro " + new string([.. Guid.NewGuid().ToString("N").Where(char.IsLetter).Take(8)]);
        Assert.True(await new RepositorioCotacoes(api.Fabrica).LancarAsync(null, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, null, praca, "BA",
            c.Hoje, 321.5m, "Teste", null, c.Dono));
        var bezerros = await gado.CriarAsync(c.Fazenda, "Bezerros", CategoriaLote.Bezerro, 20, 150, c.Pasto, c.Hoje.AddDays(-30));
        var cabras = await gado.CriarAsync(c.Fazenda, "Cabras", CategoriaLote.Cabra, 15, 40, c.Pasto, c.Hoje.AddDays(-30));
        async Task<JsonElement> TelaAsync(Guid lote) =>
            (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/lotes/{lote}/venda/animais"))).GetProperty("data");

        // Bezerro ainda não tem cotação: as praças do boi gordo, só para comparar, e o campo do preço fica para a pessoa
        var tela = await TelaAsync(bezerros);
        var pracas = tela.GetProperty("pracas");
        Assert.True(pracas.GetProperty("referenciaParaBezerro").GetBoolean(), pracas.ToString());
        Assert.Equal("BoiGordo", pracas.GetProperty("categoria").GetString());
        Assert.Equal(JsonValueKind.Null, pracas.GetProperty("sugerida").ValueKind);
        Assert.Contains(pracas.GetProperty("pracas").EnumerateArray(), p => p.GetProperty("cotacao").GetProperty("praca").GetString() == praca);
        Assert.Equal(JsonValueKind.Null, tela.GetProperty("padroes").GetProperty("preco").ValueKind);
        Assert.Equal(JsonValueKind.Null, tela.GetProperty("sugeridoTexto").ValueKind);

        // Garrote se vende pela arroba do boi: a lista normal; cabras, nenhuma
        Assert.False((await TelaAsync(c.Lote)).GetProperty("pracas").GetProperty("referenciaParaBezerro").GetBoolean());
        Assert.Equal(JsonValueKind.Null, (await TelaAsync(cabras)).GetProperty("pracas").ValueKind);
    }

    [FatoComApi]
    public async Task VenderPelaQuantidade_SemBrinco_ComSimulacaoEValorDoLote()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";
        await new RepositorioAnimais(api.Fabrica).CriarAsync(c.Fazenda, c.Lote, "102", null, null, null, c.Dono);

        var tela = (await CorpoAsync(await cliente.GetAsync($"{raiz}/venda/animais"))).GetProperty("data");
        Assert.Equal("305", tela.GetProperty("pesoMedio").GetString());
        Assert.True(tela.GetProperty("ganhoKgDia").GetDecimal() > 0, tela.ToString());

        // 10 x 305 kg = 3.050 kg / 30 = 101,67 arrobas x R$ 330 = R$ 33.551,10
        var conta = (await CorpoAsync(await cliente.GetAsync(
            $"{raiz}/venda/animais/conta?quantidade=10&medio=305&forma=arroba_viva&preco=330&funrural=0"))).GetProperty("data");
        Assert.Empty(conta.GetProperty("erros").EnumerateObject());
        Assert.Equal(33551.10m, conta.GetProperty("conta").GetProperty("liquido").GetDecimal());
        Assert.Equal(JsonValueKind.Null, conta.GetProperty("simulacao").ValueKind);

        // Mais à frente: a simulação projeta o peso pelo ganho do lote, e a venda não grava
        var dia = c.Hoje.AddDays(60).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var simulada = (await CorpoAsync(await cliente.GetAsync(
            $"{raiz}/venda/animais/conta?quantidade=10&medio=305&forma=arroba_viva&preco=330&funrural=0&data={dia}"))).GetProperty("data");
        Assert.Contains("Simulação", simulada.GetProperty("simulacao").GetString());
        Assert.True(simulada.GetProperty("conta").GetProperty("liquido").GetDecimal() > 33551.10m);

        // Sem peso, só por cabeça ou pelo valor do lote; com 2 brincos, pela quantidade saem no máximo 28 de 30
        var semPeso = (await CorpoAsync(await cliente.GetAsync($"{raiz}/venda/animais/conta?quantidade=10&forma=arroba_viva&preco=330"))).GetProperty("data");
        Assert.True(semPeso.GetProperty("erros").TryGetProperty("peso", out _), semPeso.ToString());
        var brincos = (await CorpoAsync(await cliente.GetAsync($"{raiz}/venda/animais/conta?quantidade=29&forma=total&preco=90000"))).GetProperty("data");
        Assert.Contains("28", brincos.GetProperty("erros").GetProperty("quantidade").GetString());

        var venda = new
        {
            quantidade = "10", peso = "", forma = "total", preco = "40.000", funrural = "1,5", comissao = "0", frete = "", parcelas = "1",
            comprador = "Seu Antônio", data = c.Hoje.AddDays(5), envio = Guid.NewGuid(),
        };
        var futura = await cliente.PostAsJsonAsync($"{raiz}/vendas/animais", venda);
        Assert.Equal(HttpStatusCode.BadRequest, futura.StatusCode);
        Assert.True((await CorpoAsync(futura)).GetProperty("campos").TryGetProperty("data", out _));
        var vendeu = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/vendas/animais", venda with { data = c.Hoje }));
        Assert.True(vendeu.GetProperty("success").GetBoolean(), vendeu.ToString());
        Assert.Contains("Saíram 10 animais", vendeu.GetProperty("data").GetProperty("detalhe").GetString());
        Assert.Equal(20, (await new RepositorioGado(api.Fabrica).ObterAsync(c.Lote))!.Quantidade);
        Assert.Equal(2, (await new RepositorioAnimais(api.Fabrica).DoLoteAsync(c.Lote)).Count);
        var vendas = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/gado/vendas"))).GetProperty("data");
        Assert.Equal(39400m, Assert.Single(vendas.GetProperty("vendas").EnumerateArray()).GetProperty("valor").GetDecimal());
    }
}
