using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>O gado: cadastrar o lote pergunta por pergunta, a ficha (o vaqueiro sem dinheiro), mudar, pesar e o apagar de vez do suporte.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class GadoApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task CadastrarLote_UmaPerguntaPorVez()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}";

        var semNome = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado/novo?nome="))).GetProperty("data");
        Assert.Equal(1, semNome.GetProperty("passo").GetInt32());
        Assert.True(semNome.GetProperty("campos").TryGetProperty("nome", out _));
        var repetido = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado/novo?nome=Garrotes"))).GetProperty("data");
        Assert.Equal(1, repetido.GetProperty("passo").GetInt32());

        var ultimo = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado/novo?nome=Paridas&categoria=vaca&quantidade=18"))).GetProperty("data");
        Assert.Equal(4, ultimo.GetProperty("passo").GetInt32());
        Assert.True(ultimo.GetProperty("perguntaLeite").GetBoolean());
        Assert.Contains(ultimo.GetProperty("areas").EnumerateArray(), a => a.GetProperty("id").GetGuid() == c.Pasto);

        var pesoRuim = await cliente.PostAsJsonAsync($"{raiz}/lotes",
            new { nome = "Paridas", categoria = "vaca", quantidade = "18", local = c.Pasto.ToString(), peso = "9000" });
        Assert.True((await CorpoAsync(pesoRuim)).GetProperty("campos").TryGetProperty("peso", out _));
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/lotes",
            new { nome = "Paridas", categoria = "vaca", quantidade = "18", local = c.Pasto.ToString(), peso = "410,5", finalidade = "leite" }));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        var lote = gravou.GetProperty("data").GetProperty("id").GetString();

        var ficha = (await CorpoAsync(await cliente.GetAsync($"{raiz}/lotes/{lote}"))).GetProperty("data");
        Assert.Equal("Paridas", ficha.GetProperty("lote").GetProperty("nome").GetString());
        Assert.Equal("Leite", ficha.GetProperty("lote").GetProperty("finalidade").GetString());
        var rebanho = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado"))).GetProperty("data");
        Assert.Contains(rebanho.GetProperty("lotes").EnumerateArray(), l => l.GetProperty("lote").GetProperty("nome").GetString() == "Paridas");
    }

    [FatoComApi]
    public async Task Ficha_DonoVeAConta_VaqueiroNao()
    {
        var c = await Cenario.MontarAsync(api);
        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";

        var doDono = (await CorpoAsync(await (await api.EntrarAsync(c.LoginDono)).GetAsync(rota))).GetProperty("data");
        Assert.True(doDono.GetProperty("veDinheiro").GetBoolean());
        Assert.True(doDono.GetProperty("conta").GetProperty("faltaCompra").GetBoolean());
        Assert.Equal(2, doDono.GetProperty("pesagens").GetArrayLength());
        Assert.Equal(JsonValueKind.Object, doDono.GetProperty("grafico").ValueKind);

        var doVaqueiro = (await CorpoAsync(await (await api.EntrarAsync(login)).GetAsync(rota))).GetProperty("data");
        Assert.False(doVaqueiro.GetProperty("veDinheiro").GetBoolean());
        Assert.Equal(JsonValueKind.Null, doVaqueiro.GetProperty("conta").ValueKind);
        Assert.Null(doVaqueiro.GetProperty("fraseCusto").GetString());
    }

    [FatoComApi]
    public async Task MudarEPesar_ReenvioNaoDuplica_ApagarPesagem()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";

        var lugarRuim = await cliente.PostAsJsonAsync($"{rota}/mudar", new { local = Guid.NewGuid().ToString(), data = c.Hoje });
        Assert.True((await CorpoAsync(lugarRuim)).GetProperty("campos").TryGetProperty("local", out _));
        var envio = Guid.NewGuid();
        var mudou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/mudar", new { local = c.Caatinga.ToString(), data = c.Hoje, envio }));
        Assert.True(mudou.GetProperty("success").GetBoolean(), mudou.ToString());
        Assert.Contains("Caatinga", mudou.GetProperty("data").GetProperty("titulo").GetString());
        var deNovo = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/mudar", new { local = c.Caatinga.ToString(), data = c.Hoje, envio }));
        Assert.True(deNovo.GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var demais = await cliente.PostAsJsonAsync($"{rota}/pesagens", new { data = c.Hoje, peso = "310", animais = "31" });
        Assert.True((await CorpoAsync(demais)).GetProperty("campos").TryGetProperty("animais", out _));
        var envioPeso = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync($"{rota}/pesagens",
            new { data = c.Hoje, peso = "310,5", animais = "30", envio = envioPeso })).StatusCode);
        var reenvio = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/pesagens", new { data = c.Hoje, peso = "310,5", animais = "30", envio = envioPeso }));
        Assert.True(reenvio.GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var pesagem = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("pesagens")[0].GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/pesagens/{pesagem}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/pesagens/{pesagem}")).StatusCode);
    }

    [FatoComApi]
    public async Task ApagarDeVez_NinguemApaga_NemOSuporte()
    {
        var c = await Cenario.MontarAsync(api);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var cliente = await api.EntrarAsync(suporte);

        var resposta = await cliente.PostAsJsonAsync($"{rota}/apagar-de-vez", new { confirmacao = "Garrotes" });
        Assert.Contains(resposta.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });

        var lote = await cliente.GetAsync(rota);
        Assert.Equal(HttpStatusCode.OK, lote.StatusCode);
        Assert.False((await CorpoAsync(lote)).GetProperty("data").TryGetProperty("podeApagarDeVez", out _));
    }
}
