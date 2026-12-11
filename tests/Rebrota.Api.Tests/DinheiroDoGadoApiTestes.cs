using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dados;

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
}
