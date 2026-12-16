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

    [FatoComApi]
    public async Task FichaESal_AvisosEFaixaNaQualidade_ReenvioNaoDuplica_ErroPorPergunta()
    {
        var c = await Cenario.MontarAsync(api);
        await using (var conexao = await api.Fabrica.AbrirAsync())
            await conexao.ExecuteAsync("UPDATE lote SET represa_id = @represa, categoria = 'vaca' WHERE id = @lote", new { represa = c.Represa, lote = c.Lote });
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/agua/qualidade";
        var fonte = $"r:{c.Represa}";

        var ficha = await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/ficha",
            new { fonte, respostas = new Dictionary<string, string> { ["gadoEntra"] = "sim", ["cor"] = "verde", ["sombra"] = "sim" } }));
        Assert.True(ficha.GetProperty("success").GetBoolean(), ficha.ToString());
        Assert.Contains("2 coisas", ficha.GetProperty("data").GetProperty("titulo").GetString(), StringComparison.Ordinal);
        var errada = await cliente.PutAsJsonAsync($"{rota}/ficha", new { fonte, respostas = new Dictionary<string, string> { ["cor"] = "azul" } });
        Assert.Equal(HttpStatusCode.BadRequest, errada.StatusCode);
        Assert.True((await CorpoAsync(errada)).GetProperty("campos").TryGetProperty("respostas.cor", out _));

        var envio = Guid.NewGuid();
        var medida = new { fonte, data = c.Hoje, valor = "9.000", unidade = "us_cm", envio };
        var sal = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/sal", medida));
        Assert.Equal("Uso limitado", sal.GetProperty("data").GetProperty("destaque").GetString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/sal", medida))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var semUnidade = await cliente.PostAsJsonAsync($"{rota}/sal", new { fonte, data = c.Hoje, valor = "abc" });
        var campos = (await CorpoAsync(semUnidade)).GetProperty("campos");
        Assert.True(campos.TryGetProperty("unidade", out _) && campos.TryGetProperty("valor", out _), campos.ToString());

        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        var represa = tela.GetProperty("fichas").EnumerateArray().Single(f => f.GetProperty("valor").GetString() == fonte);
        Assert.Equal(["gado_entra", "cor_verde"], represa.GetProperty("ficha").GetProperty("avisos").EnumerateArray()
            .Select(a => a.GetProperty("codigo").GetString()));
        Assert.Equal("sim", represa.GetProperty("ficha").GetProperty("respostas").GetProperty("gadoEntra").GetString());
        Assert.Equal(("cuidar", "2 coisas para cuidar"), (represa.GetProperty("situacao").GetProperty("codigo").GetString(),
            represa.GetProperty("situacao").GetProperty("texto").GetString()));
        var ultima = Assert.Single(represa.GetProperty("medidas").EnumerateArray());
        Assert.Equal("9.000 µS/cm", ultima.GetProperty("leitura").GetString());
        Assert.Equal("limitada", ultima.GetProperty("faixa").GetProperty("codigo").GetString());
        Assert.Contains("vaca", ultima.GetProperty("cuidado").GetString(), StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(represa.GetProperty("bebemAqui").GetString()));
        Assert.Equal(6, tela.GetProperty("perguntas").GetArrayLength());
        Assert.Equal(2, tela.GetProperty("referencias").GetArrayLength());
        Assert.False(string.IsNullOrEmpty(tela.GetProperty("longe").GetProperty("titulo").GetString()));

        var id = ultima.GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/sal/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/sal/{id}")).StatusCode);
    }

    [FatoComApi]
    public async Task FichaESal_FonteDeOutraFazenda400_FazendaDeOutro404_SuporteNaTrilha()
    {
        var c = await Cenario.MontarAsync(api);
        var outro = await Cenario.MontarAsync(api);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/agua/qualidade";
        var dono = await api.EntrarAsync(c.LoginDono);
        var deOutra = await dono.PutAsJsonAsync($"{rota}/ficha", new { fonte = $"r:{outro.Represa}", respostas = new Dictionary<string, string> { ["cor"] = "limpa" } });
        Assert.Equal(HttpStatusCode.BadRequest, deOutra.StatusCode);
        Assert.True((await CorpoAsync(deOutra)).GetProperty("campos").TryGetProperty("fonte", out _));
        var deOutro = await api.EntrarAsync(outro.LoginDono);
        Assert.Equal(HttpStatusCode.NotFound, (await deOutro.GetAsync(rota)).StatusCode);

        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var cliente = await api.EntrarAsync(suporte);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/ficha",
            new { fonte = $"r:{c.Represa}", respostas = new Dictionary<string, string> { ["cor"] = "limpa" } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync($"{rota}/sal",
            new { fonte = $"r:{c.Represa}", data = c.Hoje, valor = "2,5", unidade = "ms_cm" })).StatusCode);
        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono })).ToList();
        Assert.Contains(trilha, t => t.Contains("respondeu a ficha de uma fonte de água", StringComparison.Ordinal));
        Assert.Contains(trilha, t => t.Contains("mediu o sal da água", StringComparison.Ordinal));
    }
}
