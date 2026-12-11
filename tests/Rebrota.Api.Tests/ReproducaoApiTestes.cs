using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>A reprodução: marcar a estação, lançar o exame (o reenvio não duplica), o vaqueiro sem dinheiro e anular.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class ReproducaoApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Estacao_Exame_Vaqueiro_Anular()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/gado/reproducao";

        var vazia = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(JsonValueKind.Null, vazia.GetProperty("estacao").ValueKind);
        var envio = Guid.NewGuid();
        var estacao = new { inicio = c.Hoje.AddDays(-45), fim = c.Hoje.AddDays(30), envio };
        var marcou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/estacoes", estacao));
        Assert.True(marcou.GetProperty("success").GetBoolean(), marcou.ToString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/estacoes", estacao))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var cruza = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/estacoes", new { inicio = c.Hoje, fim = c.Hoje.AddDays(10) }));
        Assert.False(cruza.GetProperty("success").GetBoolean());

        var diagnostico = (await CorpoAsync(await cliente.GetAsync($"{rota}/diagnostico"))).GetProperty("data");
        Assert.Equal(c.LoteLeite, diagnostico.GetProperty("lote").GetGuid());
        Assert.Equal("12", diagnostico.GetProperty("examinadas").GetString());
        var demais = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/exames", new { lote = c.LoteLeite, data = c.Hoje, examinadas = "12", prenhes = "20" }));
        Assert.False(demais.GetProperty("success").GetBoolean());
        var exame = new { lote = c.LoteLeite, data = c.Hoje, examinadas = "12", prenhes = "9", envio = Guid.NewGuid() };
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/exames", exame))).GetProperty("success").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/exames", exame))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.True(tela.GetProperty("podeExaminar").GetBoolean());
        Assert.True(tela.GetProperty("comDinheiro").GetBoolean());
        Assert.False(string.IsNullOrEmpty(tela.GetProperty("total").GetString()));
        var lote = tela.GetProperty("lotes").EnumerateArray().Single(l => l.GetProperty("loteId").GetGuid() == c.LoteLeite);
        Assert.Equal("Examinado", lote.GetProperty("situacao").GetString());

        // O exame lançado não deixa a estação começar depois dele
        var estacaoId = tela.GetProperty("estacao").GetProperty("id").GetInt64();
        var depois = await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/estacoes/{estacaoId}", new { inicio = c.Hoje.AddDays(1), fim = c.Hoje.AddDays(40) }));
        Assert.False(depois.GetProperty("success").GetBoolean());

        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        Assert.False((await CorpoAsync(await (await api.EntrarAsync(login)).GetAsync(rota))).GetProperty("data").GetProperty("comDinheiro").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/exames/{lote.GetProperty("exameId").GetInt64()}")).StatusCode);
        var semExame = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(JsonValueKind.Null,
            semExame.GetProperty("lotes").EnumerateArray().Single(l => l.GetProperty("loteId").GetGuid() == c.LoteLeite).GetProperty("exameId").ValueKind);
    }
}
