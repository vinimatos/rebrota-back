using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>Melhorias e obras: planejar (a limpeza com a represa), a ficha, o orçamento (o vaqueiro não vê), a situação, levar para a manutenção, arquivar e as fotos.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class MelhoriasApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Planejar_ALimpezaLevaONomeDaRepresa()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/melhorias";

        var nova = (await CorpoAsync(await cliente.GetAsync($"{rota}/nova?represa={c.Represa}"))).GetProperty("data");
        Assert.Equal("LimpezaRepresa", nova.GetProperty("tipo").GetString());
        Assert.Equal(c.Represa, nova.GetProperty("represa").GetGuid());

        var errado = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { nome = "x" }));
        Assert.True(errado.GetProperty("campos").TryGetProperty("tipo", out _), errado.ToString());
        Assert.True(errado.GetProperty("campos").TryGetProperty("nome", out _), errado.ToString());

        var criou = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { tipo = "LimpezaRepresa", represa = c.Represa, envio = Guid.NewGuid() }));
        Assert.EndsWith("#mapa", criou.GetProperty("data").GetProperty("link").GetProperty("endereco").GetString());
        var lista = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("ativas");
        Assert.Contains(lista.EnumerateArray(), m => m.GetProperty("nome").GetString()!.Contains("Represa do meio", StringComparison.Ordinal));
        Assert.Contains(lista.EnumerateArray(), m => m.GetProperty("nome").GetString() == "Balança nova");
    }

    [FatoComApi]
    public async Task Ficha_OrcamentoSituacaoLevarEArquivar_VaqueiroSemValores()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/melhorias/{c.Melhoria}";

        var ficha = (await CorpoAsync(await cliente.GetAsync($"{rota}?material=Mourão&quantidade=12&unidade=un"))).GetProperty("data");
        Assert.True(ficha.GetProperty("edita").GetBoolean());
        Assert.Equal("Mourão", ficha.GetProperty("itemParaOrcamento").GetProperty("descricao").GetString());
        Assert.Equal("balanca", ficha.GetProperty("mapa").GetProperty("principal").GetString());

        var item = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/itens",
            new { item = "Plataforma", quantidade = "1", unidade = "un", valorUnitario = "8.000", envio = Guid.NewGuid() }));
        Assert.True(item.GetProperty("success").GetBoolean(), item.ToString());
        Assert.Equal(8000, (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("obra").GetProperty("orcado").GetDecimal());

        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var doVaqueiro = await api.EntrarAsync(login);
        var fichaDoVaqueiro = (await CorpoAsync(await doVaqueiro.GetAsync(rota))).GetProperty("data");
        Assert.Equal(JsonValueKind.Null, fichaDoVaqueiro.GetProperty("obra").GetProperty("orcado").ValueKind);
        Assert.Equal(0, fichaDoVaqueiro.GetProperty("itens").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await doVaqueiro.PostAsJsonAsync($"{rota}/itens", new { item = "Cocho", valorUnitario = "10" })).StatusCode);

        var previsaoErrada = await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/situacao", new { nome = "Balança nova", situacao = "EmObra", previsao = "março" }));
        Assert.True(previsaoErrada.GetProperty("campos").TryGetProperty("previsao", out _), previsaoErrada.ToString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/situacao", new { nome = "Balança nova", situacao = "Pronto" })).StatusCode);
        var levou = await CorpoAsync(await cliente.PostAsync($"{rota}/manutencao", null));
        Assert.True(levou.GetProperty("success").GetBoolean(), levou.ToString());
        Assert.Equal(HttpStatusCode.OK,
            (await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/manutencao/{levou.GetProperty("data").GetProperty("id").GetString()}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/arquivo", new { arquivar = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync($"{rota}/situacao", new { nome = "Balança nova", situacao = "Pronto" })).StatusCode);
        Assert.False((await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("edita").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/arquivo", new { arquivar = false })).StatusCode);
    }

    [FatoComApi]
    public async Task DesenhoEFotos()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/melhorias/{c.Melhoria}";

        var desenho = await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/desenho", new { desenho = new { type = "nada" }, versao = DateTimeOffset.UtcNow }));
        Assert.True(desenho.GetProperty("campos").TryGetProperty("desenho", out _), desenho.ToString());

        var ficha = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        var foto = await cliente.GetAsync(ficha.GetProperty("fotos")[0].GetProperty("link").GetString());
        Assert.Equal("image/jpeg", foto.Content.Headers.ContentType?.MediaType);
        var semFoto = await CorpoAsync(await cliente.PostAsync($"{rota}/fotos", new MultipartFormDataContent { { new StringContent("Lugar"), "legenda" } }));
        Assert.True(semFoto.GetProperty("campos").TryGetProperty("foto", out _), semFoto.ToString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/fotos/{c.FotoDaObra}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/fotos/{c.FotoDaObra}")).StatusCode);
    }
}
