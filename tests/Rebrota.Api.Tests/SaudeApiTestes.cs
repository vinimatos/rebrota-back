using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>A saúde: doses, remédios e registros; lançar (reenvio, morte baixa o lote), excluir (a morte não), remédio e a trilha.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class SaudeApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Tela_DosesRemediosERegistros_VaqueiroNaoVeOCusto()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/saude";
        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        var dose = tela.GetProperty("doses")[0];
        Assert.Equal("Vacina: Aftosa", dose.GetProperty("nome").GetString());
        Assert.Equal("agendada", dose.GetProperty("selo").GetProperty("codigo").GetString());
        Assert.Equal("vencendo", tela.GetProperty("remedios")[0].GetProperty("selo").GetProperty("codigo").GetString());
        var registro = tela.GetProperty("registros")[0];
        Assert.Equal(150m, registro.GetProperty("custo").GetDecimal());
        Assert.False(string.IsNullOrEmpty(registro.GetProperty("carencia").GetString()));

        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var doVaqueiro = (await CorpoAsync(await (await api.EntrarAsync(login)).GetAsync(rota))).GetProperty("data");
        Assert.Equal(JsonValueKind.Null, doVaqueiro.GetProperty("registros")[0].GetProperty("custo").ValueKind);

        var form = (await CorpoAsync(await cliente.GetAsync($"{rota}/registro?lote={c.Lote}&tipo=Vacina&produto=Aftosa"))).GetProperty("data");
        Assert.Equal(c.Lote.ToString(), form.GetProperty("lote").GetString());
        Assert.Equal($"/lote/{c.Lote}#saude", form.GetProperty("voltar").GetString());
        Assert.Equal(6, form.GetProperty("tipos").GetArrayLength());
    }

    [FatoComApi]
    public async Task Registrar_Reenvio_MorteBaixaOLote_ExcluirNaoApagaAMorte()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/saude/registros";

        var vazio = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { }));
        Assert.True(vazio.GetProperty("campos").TryGetProperty("lote", out _), vazio.ToString());
        var envio = Guid.NewGuid();
        var vermifugo = new { lote = c.Lote, tipo = "Vermifugo", produto = "Ivermectina", animais = "30", data = c.Hoje, carencia = "35", envio };
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync(rota, vermifugo));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync(rota, vermifugo))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var carencia = await CorpoAsync(await cliente.PostAsJsonAsync(rota, vermifugo with { carencia = "trinta", envio = Guid.NewGuid() }));
        Assert.True(carencia.GetProperty("campos").TryGetProperty("carencia", out _), carencia.ToString());

        var morte = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { lote = c.Lote, tipo = "Morte", animais = "2", data = c.Hoje }));
        Assert.Contains("28 animais", morte.GetProperty("data").GetProperty("detalhe").GetString());
        Assert.Equal(28, (await new RepositorioGado(api.Fabrica).ObterAsync(c.Lote))!.Quantidade);

        var registros = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/saude"))).GetProperty("data").GetProperty("registros");
        var idMorte = registros.EnumerateArray().First(r => r.GetProperty("tipo").GetString() == "Morte");
        Assert.False(idMorte.GetProperty("podeExcluir").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/{idMorte.GetProperty("id").GetInt64()}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/{c.Saude}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/{c.Saude}")).StatusCode);
    }

    [FatoComApi]
    public async Task Remedio_GuardaUmaVez_Acabou_SuporteNaTrilha()
    {
        var c = await Cenario.MontarAsync(api);
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var cliente = await api.EntrarAsync(suporte);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/saude/remedios";
        var semNome = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { quantidade = "1" }));
        Assert.True(semNome.GetProperty("campos").TryGetProperty("nome", out _), semNome.ToString());
        var remedio = new { nome = "Vacina da raiva", validade = c.Hoje.AddDays(90), envio = Guid.NewGuid() };
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync(rota, remedio))).GetProperty("success").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync(rota, remedio))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"{rota}/{c.Remedio}/acabou", null)).StatusCode);
        var tela = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/saude"))).GetProperty("data");
        Assert.Single(tela.GetProperty("remedios").EnumerateArray());

        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono })).ToList();
        Assert.Contains(trilha, t => t.Contains("guardou um remédio na lista", StringComparison.Ordinal));
        Assert.Contains(trilha, t => t.Contains("tirou um remédio da lista", StringComparison.Ordinal));
    }
}
