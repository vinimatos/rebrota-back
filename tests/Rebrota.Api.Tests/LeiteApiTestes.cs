using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Rebrota.Api.Tests;

/// <summary>O leite do dia do lote e as vendas do leite: um por dia, reenvio, correção com a versão e exclusão lógica.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class LeiteApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task LeiteDoDia_UmPorDia_ReenvioNaoDuplica_CorrigeComAVersaoEExclui()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.LoteLeite}/leite";

        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}/leite")).StatusCode);
        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal("12", tela.GetProperty("animais").GetString());

        var envio = Guid.NewGuid();
        var corpo = new { data = c.Hoje, litros = "100,5", animais = "12", envio };
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync(rota, corpo));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync(rota, corpo))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var outro = await CorpoAsync(await cliente.PostAsJsonAsync(rota, corpo with { envio = Guid.NewGuid() }));
        Assert.True(outro.GetProperty("campos").TryGetProperty("data", out _), outro.ToString());

        var id = c.Leite;
        var aberto = (await CorpoAsync(await cliente.GetAsync($"{rota}?lancamento={id}"))).GetProperty("data");
        Assert.Equal("96", aberto.GetProperty("litros").GetString());
        var versao = aberto.GetProperty("versao").GetString();
        var correcao = new { data = c.Hoje.AddDays(-2), litros = "98", animais = "12", versao };
        var corrigiu = await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/{id}", correcao));
        Assert.True(corrigiu.GetProperty("success").GetBoolean(), corrigiu.ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync($"{rota}/{id}", correcao with { litros = "99" })).StatusCode);
        var historico = (await CorpoAsync(await cliente.GetAsync($"{rota}?lancamento={id}"))).GetProperty("data").GetProperty("historico");
        Assert.Equal(1, historico.GetArrayLength());

        Assert.True((await CorpoAsync(await cliente.DeleteAsync($"{rota}/{id}"))).GetProperty("success").GetBoolean());
        var excluido = (await CorpoAsync(await cliente.GetAsync($"{rota}?lancamento={id}"))).GetProperty("data");
        Assert.True(excluido.GetProperty("soConsulta").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PutAsJsonAsync($"{rota}/{id}", correcao)).StatusCode);
    }

    [FatoComApi]
    public async Task VendasDoLeite_LancaCorrigeExcluiEMostraNaFazenda()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/leite";

        var nova = (await CorpoAsync(await cliente.GetAsync($"{rota}/vendas/nova"))).GetProperty("data");
        Assert.Equal("Laticínio da serra", nova.GetProperty("comprador").GetString());
        var vazia = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/vendas", new { data = c.Hoje }));
        Assert.True(vazia.GetProperty("campos").TryGetProperty("litros", out _), vazia.ToString());

        var envio = Guid.NewGuid();
        var venda = new { data = c.Hoje, litros = "500", valor = "1.250,00", comprador = "Queijeira", envio };
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/vendas", venda));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        Assert.Contains("R$ 2,50", gravou.GetProperty("data").GetProperty("detalhe").GetString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/vendas", venda))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var aberta = (await CorpoAsync(await cliente.GetAsync($"{rota}/vendas/{c.VendaLeite}"))).GetProperty("data");
        var correcao = new { data = c.Hoje.AddDays(-1), litros = "900", valor = "2300", comprador = "Laticínio da serra", versao = aberta.GetProperty("versao").GetString() };
        Assert.True((await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/vendas/{c.VendaLeite}", correcao))).GetProperty("success").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync($"{rota}/vendas/{c.VendaLeite}", correcao)).StatusCode);
        Assert.True((await CorpoAsync(await cliente.DeleteAsync($"{rota}/vendas/{c.VendaLeite}"))).GetProperty("success").GetBoolean());

        var fazenda = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(2, fazenda.GetProperty("vendas").GetArrayLength());
        Assert.Equal(1, fazenda.GetProperty("lotes").GetArrayLength());
        Assert.True(fazenda.GetProperty("alteracoes").GetArrayLength() >= 2);
        Assert.False(string.IsNullOrEmpty(fazenda.GetProperty("alteracoes")[0].GetProperty("titulo").GetString()));
    }
}
