using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Rebrota.Api.Tests;

/// <summary>Meus pastos: comentário com foto no retorno, os nomes (erro por área) e o mapa.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class PastosApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Retorno_ComComentarioEFoto_SoFotoDeVerdade()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var retorno = (await CorpoAsync(await cliente.PutAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/pastos/{c.Pasto}/retorno",
            new { resposta = "nao_bate" }))).GetProperty("data").GetProperty("id").GetInt64();
        var rota = $"/api/v1/fazendas/{c.Fazenda}/pastos/{c.Pasto}/retorno/{retorno}/comentario";

        var texto = new ByteArrayContent("não é foto"u8.ToArray());
        texto.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        var errada = await cliente.PostAsync(rota, new MultipartFormDataContent { { texto, "foto", "nota.txt" } });
        Assert.Equal(HttpStatusCode.BadRequest, errada.StatusCode);
        Assert.True((await CorpoAsync(errada)).GetProperty("campos").TryGetProperty("foto", out _));

        var jpeg = new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]);
        jpeg.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        var certa = await cliente.PostAsync(rota, new MultipartFormDataContent
        {
            { new StringContent("O capim está mais verde do que diz."), "comentario" },
            { jpeg, "foto", "pasto.jpg" },
        });
        Assert.Equal(HttpStatusCode.OK, certa.StatusCode);
    }

    [FatoComApi]
    public async Task Nomes_TrocaEErroPorArea()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/pastos/nomes";

        var repetido = await cliente.PutAsJsonAsync(rota, new { nomes = new Dictionary<Guid, string> { [c.Pasto] = "Caatinga" } });
        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);
        Assert.True((await CorpoAsync(repetido)).GetProperty("campos").TryGetProperty($"nomes.{c.Pasto}", out _));

        var ok = await CorpoAsync(await cliente.PutAsJsonAsync(rota, new { nomes = new Dictionary<Guid, string> { [c.Pasto] = "Manga do açude" } }));
        Assert.Equal("Nome salvo.", ok.GetProperty("data").GetProperty("titulo").GetString());
        var nomes = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("areas").EnumerateArray()
            .Select(a => a.GetProperty("nome").GetString()).ToList();
        Assert.Contains("Manga do açude", nomes);
    }

    [FatoComApi]
    public async Task Mapa_TemAsAreasEALegenda()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var mapa = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/pastos/mapa"))).GetProperty("data");
        Assert.True(mapa.GetProperty("areas").GetArrayLength() >= 2);
        Assert.All(mapa.GetProperty("areas").EnumerateArray(), a => Assert.Equal("MultiPolygon", a.GetProperty("geometria").GetProperty("type").GetString()));
        Assert.NotEmpty(mapa.GetProperty("legenda").EnumerateArray());
    }

    [FatoComApi]
    public async Task Rotulos_TrazemOTextoDosCodigos()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rotulos = (await CorpoAsync(await cliente.GetAsync("/api/v1/textos/rotulos"))).GetProperty("data");
        Assert.Equal("▼▼", rotulos.GetProperty("Mudanca").GetProperty("BemMaisSeco").GetProperty("seta").GetString());
        Assert.False(string.IsNullOrEmpty(rotulos.GetProperty("Selo").GetProperty("Critico").GetProperty("nome").GetString()));
        var textos = await cliente.GetAsync("/api/v1/textos");
        Assert.Equal(HttpStatusCode.OK, textos.StatusCode);
        Assert.Equal(JsonValueKind.Object, (await CorpoAsync(textos)).ValueKind);
    }
}
