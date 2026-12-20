using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Rebrota.Api.Tests;

/// <summary>A compra e as metas do lote (grava, reenvio, corrige, outro corrigiu antes) e "É uma boa compra?".</summary>
[Collection(ColecaoApi.Nome)]
public sealed class ContaDoLoteApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Conta_GravaReenvioCorrigeEConflito()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}/conta";

        var primeira = (await CorpoAsync(await cliente.GetAsync($"{rota}?valor=75000.5&recria="))).GetProperty("data");
        Assert.True(primeira.GetProperty("primeira").GetBoolean());
        Assert.Equal("75000,5", primeira.GetProperty("campos").GetProperty("valor").GetString());
        Assert.Equal(JsonValueKind.Null, primeira.GetProperty("campos").GetProperty("metaRecria").ValueKind);
        Assert.Equal("18", primeira.GetProperty("campos").GetProperty("metaVenda").GetString());

        var ruim = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { valor = "abc", animais = "30", peso = "280", data = c.Hoje, metaVenda = "18" }));
        Assert.True(ruim.GetProperty("campos").TryGetProperty("valor", out _), ruim.ToString());
        var envio = Guid.NewGuid();
        var conta = new { valor = "75.000", animais = "30", peso = "280", data = c.Hoje.AddDays(-60), metaVenda = "18", envio, versao = (DateTimeOffset?)null };
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync(rota, conta));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync(rota, conta))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var lancada = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.False(lancada.GetProperty("primeira").GetBoolean());
        var versao = lancada.GetProperty("versao").GetDateTimeOffset();
        var corrigiu = await CorpoAsync(await cliente.PostAsJsonAsync(rota, conta with { valor = "78.000", envio = Guid.NewGuid(), versao = (DateTimeOffset?)versao }));
        Assert.True(corrigiu.GetProperty("success").GetBoolean(), corrigiu.ToString());
        var atrasada = await cliente.PostAsJsonAsync(rota, conta with { valor = "80.000", envio = Guid.NewGuid(), versao = (DateTimeOffset?)versao });
        Assert.Equal(HttpStatusCode.Conflict, atrasada.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/lotes/{c.LoteLeite}/conta")).StatusCode);
    }

    [FatoComApi]
    public async Task Compra_FaltaErroEResposta()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/gado/compra";

        var vazia = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.False(vazia.GetProperty("enviado").GetBoolean());
        Assert.Equal("15", vazia.GetProperty("campos").GetProperty("recria").GetString());
        // A arroba de hoje vem em número (o exemplo do campo); sem cotação, nula
        if (vazia.GetProperty("arrobaHoje").ValueKind == JsonValueKind.Number)
            Assert.Contains(Rebrota.Core.Dominio.Numeros.Reais(vazia.GetProperty("arrobaHoje").GetDecimal()), vazia.GetProperty("ajudaArroba").GetString());
        else Assert.DoesNotContain("R$", vazia.GetProperty("ajudaArroba").GetString());

        var falta = (await CorpoAsync(await cliente.GetAsync($"{rota}?animais=30&preco=abc"))).GetProperty("data");
        Assert.Equal(2, falta.GetProperty("faltam").GetArrayLength());
        Assert.True(falta.GetProperty("erros").TryGetProperty("preco", out _), falta.ToString());
        Assert.Equal(JsonValueKind.Null, falta.GetProperty("resposta").ValueKind);

        var conta = (await CorpoAsync(await cliente.GetAsync($"{rota}?categoria=garrote&animais=30&preco=2500&peso=200&ganho=0,6&arroba=300"))).GetProperty("data");
        Assert.Equal("garrote", conta.GetProperty("categoria").GetString());
        var resposta = conta.GetProperty("resposta");
        Assert.Equal(JsonValueKind.Object, resposta.ValueKind);
        Assert.False(string.IsNullOrEmpty(resposta.GetProperty("titulo").GetString()));
        Assert.NotEqual(0, resposta.GetProperty("custos").GetArrayLength());
        Assert.StartsWith($"/fazenda/{c.Fazenda}/gado/novo?categoria=garrote&quantidade=30", conta.GetProperty("linkCadastrar").GetString());
    }
}
