using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>A água: cadastrar a represa que o satélite não vê (sem sinal não duplica), o que se informa nela e a trilha do suporte.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class AguaApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task CadastrarRepresa_ReenvioNaoDuplica_EApareceNaAgua()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var envio = Guid.NewGuid();
        var corpo = new { nome = "Aguada nova", pasto = c.Pasto, tamanho = "0,5", profundidade = "1,5", nivel = 50, envio, semPonto = true };

        var primeiro = await CorpoAsync(await cliente.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/agua/represas", corpo));
        Assert.True(primeiro.GetProperty("success").GetBoolean(), primeiro.ToString());
        Assert.Equal(envio.ToString(), primeiro.GetProperty("data").GetProperty("id").GetString());
        var segundo = await CorpoAsync(await cliente.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/agua/represas", corpo));
        Assert.True(segundo.GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var agua = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/agua"))).GetProperty("data");
        var nomes = agua.GetProperty("represas").EnumerateArray().Select(r => r.GetProperty("represa").GetProperty("nome").GetString()).ToList();
        Assert.Single(nomes, n => n == "Aguada nova");
        Assert.All(agua.GetProperty("represas").EnumerateArray(), r => Assert.False(string.IsNullOrEmpty(r.GetProperty("selo").GetString())));
    }

    [FatoComApi]
    public async Task CadastrarRepresa_SemPontoNemNome_ErrosPorCampo()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var resposta = await cliente.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/agua/represas", new { pasto = c.Pasto });
        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        var campos = (await CorpoAsync(resposta)).GetProperty("campos");
        Assert.True(campos.TryGetProperty("nome", out _), campos.ToString());
        Assert.True(campos.TryGetProperty("ponto", out _), campos.ToString());
    }

    [FatoComApi]
    public async Task Profundidade_ForaDaFaixa400_RepresaDeOutraFazenda404()
    {
        var c = await Cenario.MontarAsync(api);
        var outro = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/agua/represas/{c.Represa}/profundidade";

        var errada = await cliente.PutAsJsonAsync(rota, new { profundidade = "45" });
        Assert.Equal(HttpStatusCode.BadRequest, errada.StatusCode);
        Assert.True((await CorpoAsync(errada)).GetProperty("campos").TryGetProperty("profundidade", out _));
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync(rota, new { profundidade = "3,5" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PutAsJsonAsync(
            $"/api/v1/fazendas/{c.Fazenda}/agua/represas/{outro.Represa}/profundidade", new { profundidade = "2" })).StatusCode);
    }

    [FatoComApi]
    public async Task Suporte_TiraEVolta_VaiParaATrilha()
    {
        var c = await Cenario.MontarAsync(api);
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var cliente = await api.EntrarAsync(suporte);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"/api/v1/fazendas/{c.Fazenda}/agua/represas/{c.Represa}/tirar", null)).StatusCode);
        var agua = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/agua"))).GetProperty("data");
        Assert.Single(agua.GetProperty("tiradas").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"/api/v1/fazendas/{c.Fazenda}/agua/represas/{c.Represa}/voltar", null)).StatusCode);

        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono })).ToList();
        Assert.Contains(trilha, t => t.Contains("tirou uma represa da lista", StringComparison.Ordinal));
        Assert.Contains(trilha, t => t.Contains("voltou uma represa para a lista", StringComparison.Ordinal));
    }
}
