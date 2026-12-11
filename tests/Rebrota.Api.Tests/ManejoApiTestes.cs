using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>Os protocolos: cadastrar (reenvio, nome repetido), corrigir com a versão, excluir, usar um modelo e a trilha.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class ManejoApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static readonly string[] Meio = ["0,5"];
    private static readonly string[] DuasSemanas = ["0,2", "0,4"];
    private static readonly string[] TresSemanas = ["0,3", "0,8", "1"];

    [FatoComApi]
    public async Task Protocolo_CadastraCorrigeExclui()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/protocolos";

        var lista = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        var meu = lista.GetProperty("protocolos")[0];
        Assert.Equal("0,3% a 0,5%", meu.GetProperty("semanas")[0].GetProperty("faixa").GetString());
        Assert.Equal($"/fazenda/{c.Fazenda}/protocolos/{c.Protocolo}", meu.GetProperty("link").GetString());

        var repetido = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { nome = "ração da engorda", minimo = Meio }));
        Assert.True(repetido.GetProperty("campos").TryGetProperty("nome", out _), repetido.ToString());
        var envio = Guid.NewGuid();
        var novo = new { nome = "Recria das novilhas", fase = "Recria", minimo = DuasSemanas, maximo = new string?[] { "0,3", null }, envio };
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync(rota, novo));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync(rota, novo))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var aberto = (await CorpoAsync(await cliente.GetAsync($"{rota}/{c.Protocolo}"))).GetProperty("data");
        Assert.Equal("0,5", aberto.GetProperty("maximo")[0].GetString());
        Assert.Equal(JsonValueKind.Null, aberto.GetProperty("maximo")[1].ValueKind);
        var correcao = new { nome = "Ração da engorda", fase = "Engorda", minimo = TresSemanas, versao = aberto.GetProperty("versao").GetString() };
        Assert.True((await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/{c.Protocolo}", correcao))).GetProperty("success").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync($"{rota}/{c.Protocolo}", correcao)).StatusCode);
        Assert.Equal(1, (await CorpoAsync(await cliente.GetAsync($"{rota}/{c.Protocolo}"))).GetProperty("data").GetProperty("historico").GetArrayLength());

        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/{c.Protocolo}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{rota}/{c.Protocolo}")).StatusCode);
    }

    [FatoComApi]
    public async Task Modelo_UsaUmaVez_SuporteNaTrilha()
    {
        var c = await Cenario.MontarAsync(api);
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var cliente = await api.EntrarAsync(suporte);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/protocolos";
        var modelos = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("modelos");
        Assert.NotEqual(0, modelos.GetArrayLength());
        var modelo = modelos[0].GetProperty("id").GetInt64();
        Assert.False((await CorpoAsync(await cliente.PostAsync($"{rota}/modelos/{modelo}", null))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsync($"{rota}/modelos/{modelo}", null))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        Assert.Equal(2, (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("protocolos").GetArrayLength());

        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono })).ToList();
        Assert.Contains(trilha, t => t.Contains("cadastrou um protocolo a partir de um modelo", StringComparison.Ordinal));
    }
}
