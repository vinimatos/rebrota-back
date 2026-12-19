using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>Meus pastos: comentário com foto no retorno, os nomes (erro por área), o mapa e o aviso das passagens com nuvem.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class PastosApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task PassagensComNuvem_DepoisDaFoto_SoDestaFazenda()
    {
        var (dono, login) = await api.PessoaAsync();
        var (fazenda, pasto, _) = await api.FazendaAsync(dono);
        var (outro, _) = await api.PessoaAsync();
        var (fazendaDoOutro, _, _) = await api.FazendaAsync(outro);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Bahia")).DateTime);
        var foto = hoje.AddDays(-8);
        await using (var c = await api.Fabrica.AbrirAsync())
        {
            var imagem = await c.ExecuteScalarAsync<long>(
                "INSERT INTO imagem (data, satelite, cena_id) VALUES (@foto, 'sentinel-2c', @cena) RETURNING id", new { foto, cena = Guid.NewGuid().ToString() });
            await c.ExecuteAsync("INSERT INTO leitura (area_id, imagem_id, ndvi, ndti, pct_limpa, valida) VALUES (@pasto, @imagem, 0.4, 0.1, 100, true)",
                new { pasto, imagem });
            // A passagem da foto, duas com nuvem depois dela (dois tiles no mesmo dia contam um) e uma de outra fazenda
            foreach (var (f, dia) in new[] { (fazenda, foto), (fazenda, hoje.AddDays(-6)), (fazenda, hoje.AddDays(-3)), (fazenda, hoje.AddDays(-3)),
                         (fazendaDoOutro, hoje.AddDays(-1)) })
                await c.ExecuteAsync("INSERT INTO passagem_satelite (fazenda_id, cena_id, data, satelite, nuvem_cena) VALUES (@f, @cena, @dia, 'sentinel-2b', 45)",
                    new { f, cena = Guid.NewGuid().ToString(), dia });
        }

        var resumo = (await CorpoAsync(await (await api.EntrarAsync(login)).GetAsync($"/api/v1/fazendas/{fazenda}/pastos")))
            .GetProperty("data").GetProperty("resumo");

        Assert.Equal(foto, DateOnly.Parse(resumo.GetProperty("ultimaFoto").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
        DateOnly[] nubladas = [hoje.AddDays(-6), hoje.AddDays(-3)];
        Assert.Equal($"Nublado em {Datas.ListaDeDias(nubladas, hoje, curta: true)}", resumo.GetProperty("nuvensCurta").GetString());
        // O 2B da foto (8 dias atrás) volta daqui a 2 dias: a primeira das voltas (as outras, em 4 e 7 dias)
        var proxima = hoje.AddDays(2);
        Assert.Equal(proxima, DateOnly.Parse(resumo.GetProperty("proximaPassagem").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal($"Próxima passagem: {Datas.Curta(proxima, hoje)}", resumo.GetProperty("proximaPassagemCurta").GetString());
        Assert.Equal($"O satélite passou em {Datas.ListaDeDias(nubladas, hoje)}, mas as nuvens cobriram a fazenda. Vale a última foto boa. "
            + $"Ele volta em {Datas.PorExtenso(proxima, hoje)}.", resumo.GetProperty("fraseNuvens").GetString());
    }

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
        Assert.Equal("sucesso", ok.GetProperty("data").GetProperty("tipo").GetString());
        // Nada mudou: amarelo, como no monólito
        var igual = await CorpoAsync(await cliente.PutAsJsonAsync(rota, new { nomes = new Dictionary<Guid, string> { [c.Pasto] = "Manga do açude" } }));
        Assert.Equal("aviso", igual.GetProperty("data").GetProperty("tipo").GetString());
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
