using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>A terra dos pastos e o exame de solo pela API: responder, corrigir, o reenvio sem sinal, o laudo e quem abre.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class SoloApiTestes(ApiDeTeste api)
{
    private static readonly byte[] Pdf = [.. "%PDF-1.4 laudo"u8];

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static async Task<JsonElement> DadosAsync(HttpClient cliente, string rota)
    {
        var resposta = await cliente.GetAsync(rota);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await CorpoAsync(resposta)).GetProperty("data");
    }

    private static MultipartFormDataContent Exame(byte[]? arquivo, string tipo, params (string Campo, string Valor)[] campos)
    {
        var formulario = new MultipartFormDataContent();
        foreach (var (campo, valor) in campos) formulario.Add(new StringContent(valor), campo);
        if (arquivo is not null)
        {
            var conteudo = new ByteArrayContent(arquivo);
            conteudo.Headers.ContentType = new MediaTypeHeaderValue(tipo);
            formulario.Add(conteudo, "arquivo", "laudo");
        }
        return formulario;
    }

    [FatoComApi]
    public async Task Terra_RespondeCorrige_ENaoDuplicaNoReenvio()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var fazenda = $"/api/v1/fazendas/{c.Fazenda}";
        var pasto = $"{fazenda}/areas/{c.Pasto}";

        Assert.Equal(JsonValueKind.Null, (await DadosAsync(cliente, pasto)).GetProperty("solo").GetProperty("respostas").ValueKind);
        var vazia = await cliente.PutAsJsonAsync($"{pasto}/solo", new { });
        Assert.Equal(HttpStatusCode.BadRequest, vazia.StatusCode);
        Assert.True((await CorpoAsync(vazia)).GetProperty("campos").TryGetProperty("terra", out _));

        var envio = Guid.NewGuid();
        var resposta = new { terra = "barro", pedra = "muita", rasa = "nao_sei", capim = "buffel", envio };
        Assert.False((await CorpoAsync(await cliente.PutAsJsonAsync($"{pasto}/solo", resposta))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PutAsJsonAsync($"{pasto}/solo", resposta))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var solo = (await DadosAsync(cliente, pasto)).GetProperty("solo");
        Assert.Equal("Barro, com muita pedra", solo.GetProperty("resumo").GetString());
        Assert.Equal("barro", solo.GetProperty("respostas").GetProperty("terra").GetString());
        Assert.Equal("nao_sei", solo.GetProperty("respostas").GetProperty("empoca").GetString());

        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{pasto}/solo", new { terra = "areia" })).StatusCode);
        var tela = await DadosAsync(cliente, $"{fazenda}/solo");
        var linha = tela.GetProperty("pastos").EnumerateArray().Single(p => p.GetProperty("areaId").GetGuid() == c.Pasto);
        Assert.Equal((true, "Areia"), (linha.GetProperty("respondido").GetBoolean(), linha.GetProperty("resumo").GetString()));
        Assert.DoesNotContain(tela.GetProperty("pastos").EnumerateArray(), p => p.GetProperty("areaId").GetGuid() == c.Represa);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PutAsJsonAsync($"{fazenda}/areas/{c.Represa}/solo", new { terra = "areia" })).StatusCode);
    }

    [FatoComApi]
    public async Task Exame_GuardaOLaudo_MostraNosPastosMarcados_EExclui()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/solo/exames";
        var dia = c.Hoje.AddDays(-30).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var antes = (await DadosAsync(cliente, $"/api/v1/fazendas/{c.Fazenda}/solo")).GetProperty("exames").GetArrayLength();
        var envio = Guid.NewGuid().ToString();

        MultipartFormDataContent Certo() => Exame(Pdf, "application/pdf", ("data", dia), ("pastos", $"{c.Pasto},{c.Caatinga}"), ("ph", "5,4"), ("phMedidoEm", "agua"), ("envio", envio));
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync(rota, Certo())).StatusCode);
        Assert.True((await CorpoAsync(await cliente.PostAsync(rota, Certo()))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var exames = (await DadosAsync(cliente, $"/api/v1/fazendas/{c.Fazenda}/solo")).GetProperty("exames");
        Assert.Equal(antes + 1, exames.GetArrayLength());
        var naCaatinga = (await DadosAsync(cliente, $"/api/v1/fazendas/{c.Fazenda}/areas/{c.Caatinga}")).GetProperty("solo").GetProperty("exames")[0];
        Assert.Equal("5,4 (em água)", naCaatinga.GetProperty("numeros")[0].GetProperty("valor").GetString());
        Assert.True(naCaatinga.GetProperty("pdf").GetBoolean());
        var laudo = naCaatinga.GetProperty("arquivo").GetString()!;
        var arquivo = await cliente.GetAsync(laudo);
        Assert.Equal("application/pdf", arquivo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Pdf, await arquivo.Content.ReadAsByteArrayAsync());

        // Quem é de outra fazenda não chega ao laudo, nem pela fazenda dele
        var outro = await Cenario.MontarAsync(api);
        var estranho = await api.EntrarAsync(outro.LoginDono);
        Assert.Equal(HttpStatusCode.NotFound, (await estranho.GetAsync(laudo)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await estranho.GetAsync(laudo.Replace(c.Fazenda.ToString(), outro.Fazenda.ToString(), StringComparison.Ordinal))).StatusCode);

        var id = naCaatinga.GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync(laudo)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/{id}")).StatusCode);
    }

    [FatoComApi]
    public async Task Exame_ErroVaiNoCampo_ENadaFicaGravado()
    {
        var c = await Cenario.MontarAsync(api);
        var outro = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/solo/exames";
        var dia = c.Hoje.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        (string, string) data = ("data", dia), pasto = ("pastos", c.Pasto.ToString());

        async Task ErroEm(string campo, MultipartFormDataContent formulario)
        {
            var resposta = await cliente.PostAsync(rota, formulario);
            Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
            Assert.Equal(campo, Assert.Single((await CorpoAsync(resposta)).GetProperty("campos").EnumerateObject()).Name);
        }
        await ErroEm("data", Exame(Pdf, "application/pdf", pasto));
        await ErroEm("pastos", Exame(Pdf, "application/pdf", data));
        await ErroEm("pastos", Exame(Pdf, "application/pdf", data, ("pastos", $"{c.Pasto},{outro.Pasto}")));
        await ErroEm("pastos", Exame(Pdf, "application/pdf", data, ("pastos", c.Represa.ToString())));
        await ErroEm("arquivo", Exame(null, "", data, pasto));
        await ErroEm("arquivo", Exame([.. "<html>"u8], "text/html", data, pasto));
        // Diz que é PDF, mas não é
        await ErroEm("arquivo", Exame([.. "<html>"u8], "application/pdf", data, pasto));
        await ErroEm("texturaUnidade", Exame(null, "", data, pasto, ("areia", "700")));

        await using var conexao = await api.Fabrica.AbrirAsync();
        Assert.Equal(1, await conexao.ExecuteScalarAsync<int>("SELECT count(*)::int FROM exame_solo WHERE fazenda_id = @Fazenda", new { c.Fazenda }));
    }

    [FatoComApi]
    public async Task SoQuemEDaFazenda_OVaqueiroTambemConta_AdministradorESuporteNao()
    {
        var c = await Cenario.MontarAsync(api);
        var (vaqueiro, loginVaqueiro) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var (_, admin) = await api.PessoaAsync(Perfil.Admin);
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var tela = $"/api/v1/fazendas/{c.Fazenda}/solo";
        var resposta = $"/api/v1/fazendas/{c.Fazenda}/areas/{c.Pasto}/solo";

        var doVaqueiro = await api.EntrarAsync(loginVaqueiro);
        Assert.Equal(HttpStatusCode.OK, (await doVaqueiro.GetAsync(tela)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doVaqueiro.PutAsJsonAsync(resposta, new { terra = "areia" })).StatusCode);
        foreach (var login in new[] { admin, suporte })
        {
            var cliente = await api.EntrarAsync(login);
            Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync(tela)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await cliente.PutAsJsonAsync(resposta, new { terra = "areia" })).StatusCode);
        }
    }
}
