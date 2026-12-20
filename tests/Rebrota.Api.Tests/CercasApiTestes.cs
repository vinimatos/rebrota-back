using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;

namespace Rebrota.Api.Tests;

/// <summary>As cercas: separar um pasto em dois (prévia, gravação, desfazer), a cerca começada e tirar a cerca de novo.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class CercasApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    /// <summary>Uma linha de norte a sul no meio do pasto do cenário, passando um pouco das bordas.</summary>
    private async Task<string> LinhaNoMeioAsync(Cenario c)
    {
        await using var conexao = await api.Fabrica.AbrirAsync();
        var (xMin, xMax, yMin, yMax) = await conexao.QuerySingleAsync<(double, double, double, double)>(
            "SELECT ST_XMin(geom), ST_XMax(geom), ST_YMin(geom), ST_YMax(geom) FROM area WHERE id = @id", new { id = c.Pasto });
        var x = (xMin + xMax) / 2;
        return string.Create(CultureInfo.InvariantCulture, $"[[{x},{yMin - 0.001}],[{x},{yMax + 0.001}]]");
    }

    [FatoComApi]
    public async Task Separar_ConfereGravaEDesfaz()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}";

        var ruim = await cliente.PostAsJsonAsync($"{raiz}/dividir/{c.Pasto}/previa", new { linha = "[[0,0]]" });
        Assert.Equal(HttpStatusCode.BadRequest, ruim.StatusCode);
        Assert.True((await CorpoAsync(ruim)).GetProperty("campos").TryGetProperty("linha", out _));

        var linha = await LinhaNoMeioAsync(c);
        var previa = (await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/dividir/{c.Pasto}/previa", new { linha }))).GetProperty("data");
        Assert.Equal(2, previa.GetProperty("partes").GetArrayLength());
        // A categoria de cada lote vem junto (a conferência diz "Garrotes · 30 garrotes")
        Assert.Contains(previa.GetProperty("lotes").EnumerateArray(),
            l => l.GetProperty("id").GetGuid() == c.Lote && l.GetProperty("categoria").GetString() == "Garrote");
        var (nomeA, nomeB) = (previa.GetProperty("nomeA").GetString(), previa.GetProperty("nomeB").GetString());

        var semParte = await cliente.PostAsJsonAsync($"{raiz}/dividir/{c.Pasto}", new { linha, nomeA, nomeB });
        Assert.Equal(HttpStatusCode.BadRequest, semParte.StatusCode);
        Assert.True((await CorpoAsync(semParte)).GetProperty("campos").TryGetProperty($"parteDoLote.{c.Lote}", out _));

        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/dividir/{c.Pasto}",
            new { linha, nomeA, nomeB, parteDoLote = new Dictionary<Guid, int> { [c.Lote] = 2 } }));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        var divisao = gravou.GetProperty("data").GetProperty("id").GetString();

        var escolha = (await CorpoAsync(await cliente.GetAsync($"{raiz}/dividir"))).GetProperty("data");
        var feita = escolha.GetProperty("feitas").EnumerateArray().Single(f => f.GetProperty("id").GetString() == divisao);
        // O tamanho de cada parte vem escrito, e o "hoje" da fazenda para dizer "hoje"/"ontem" na data
        Assert.EndsWith("tarefas", feita.GetProperty("tamanhoA").GetString(), StringComparison.Ordinal);
        Assert.EndsWith("tarefas", feita.GetProperty("tamanhoB").GetString(), StringComparison.Ordinal);
        Assert.Equal(c.Hoje, escolha.GetProperty("hoje").Deserialize<DateOnly>());
        // O tipo de cada área (a caatinga tem outro ícone) e se é reserva legal
        var caatinga = escolha.GetProperty("divisiveis").EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == c.Caatinga);
        Assert.Equal("Caatinga", caatinga.GetProperty("tipo").GetString());
        Assert.False(caatinga.GetProperty("reservaLegal").GetBoolean());
        // A área separada não se separa de novo
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{raiz}/dividir/{c.Pasto}")).StatusCode);

        var desfeita = await CorpoAsync(await cliente.PostAsync($"{raiz}/divisoes/{divisao}/desfazer", null));
        Assert.True(desfeita.GetProperty("success").GetBoolean(), desfeita.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PostAsync($"{raiz}/divisoes/{divisao}/desfazer", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync($"{raiz}/dividir/{c.Pasto}")).StatusCode);
    }

    [FatoComApi]
    public async Task CercaComecada_VoltaNaMarcacao()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/dividir/{c.Pasto}";

        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/rascunho", new { linha = "[[-41.6,-12.5]]" })).StatusCode);
        var marcacao = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.StartsWith("Continuando a cerca começada", marcacao.GetProperty("retomada").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await cliente.PostAsJsonAsync($"{rota}/tentativa", new { motivo = "outro" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync($"{rota}/tentativa", new { motivo = "poucos" })).StatusCode);
    }

    [FatoComApi]
    public async Task TirarCerca_TiposDiferentesNao_PartesDaDivisaoVoltamAUmaSo()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}";

        // Pasto e caatinga não se juntam
        var diferentes = await cliente.PostAsJsonAsync($"{raiz}/juntar/previa", new { cerca = $"{c.Pasto},{c.Caatinga}" });
        Assert.Equal(HttpStatusCode.BadRequest, diferentes.StatusCode);
        Assert.True((await CorpoAsync(diferentes)).GetProperty("campos").TryGetProperty("cerca", out _));

        var linha = await LinhaNoMeioAsync(c);
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/dividir/{c.Pasto}",
            new { linha, nomeA = "Manga norte", nomeB = "Manga sul", parteDoLote = new Dictionary<Guid, int> { [c.Lote] = 1 } }));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        var feita = (await CorpoAsync(await cliente.GetAsync($"{raiz}/dividir"))).GetProperty("data").GetProperty("feitas")[0];
        var areas = new[] { feita.GetProperty("areaAId").GetGuid(), feita.GetProperty("areaBId").GetGuid() };

        var escolha = (await CorpoAsync(await cliente.GetAsync($"{raiz}/juntar"))).GetProperty("data");
        Assert.Contains(escolha.GetProperty("cercas").EnumerateArray(), x =>
            areas.Contains(x.GetProperty("areaA").GetGuid()) && areas.Contains(x.GetProperty("areaB").GetGuid()));

        var previa = (await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/juntar/previa", new { areas }))).GetProperty("data");
        Assert.True(previa.GetProperty("desfazDivisao").GetBoolean());
        Assert.Equal("Manga de baixo", previa.GetProperty("nome").GetString());

        var junto = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/juntar", new { areas, nome = "Manga de baixo" }));
        Assert.True(junto.GetProperty("success").GetBoolean(), junto.ToString());
        Assert.StartsWith("Cerca tirada", junto.GetProperty("data").GetProperty("titulo").GetString());
    }
}
