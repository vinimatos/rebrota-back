using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>A chuva: a tela com o que choveu, lançar e apagar o pluviômetro, o relatório de seca (dinheiro) e a trilha do suporte.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class ChuvaApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Pluviometro_LancaCorrigeOMesmoDiaEApaga()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/chuva";

        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(1, tela.GetProperty("lancamentos").GetArrayLength());
        Assert.Equal(3, tela.GetProperty("acumulados").GetArrayLength());
        Assert.False(tela.GetProperty("soLeitura").GetBoolean());
        Assert.Equal($"/fazenda/{c.Fazenda}/chuva/relatorio-seca", tela.GetProperty("linkRelatorio").GetString());

        var errado = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/pluviometro", new { mm = "abc", data = c.Hoje.AddDays(1) }));
        Assert.True(errado.GetProperty("campos").TryGetProperty("mm", out _), errado.ToString());
        Assert.True(errado.GetProperty("campos").TryGetProperty("data", out _), errado.ToString());

        var lancou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/pluviometro", new { mm = "12,5", data = c.Hoje }));
        Assert.True(lancou.GetProperty("success").GetBoolean(), lancou.ToString());
        Assert.StartsWith("12,5 mm", lancou.GetProperty("data").GetProperty("detalhe").GetString());
        // O mesmo dia de novo corrige: não vira dois lançamentos
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/pluviometro", new { mm = "14", data = c.Hoje }))).GetProperty("success").GetBoolean());
        var depois = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("lancamentos");
        Assert.Equal(2, depois.GetArrayLength());
        Assert.Contains(depois.EnumerateArray(), l => l.GetProperty("mm").GetDouble() == 14);

        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/pluviometro/{c.Hoje:yyyy-MM-dd}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/pluviometro/{c.Hoje:yyyy-MM-dd}")).StatusCode);
    }

    [FatoComApi]
    public async Task RelatorioSeca_DozeMeses_VaqueiroNaoVe()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var relatorio = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/chuva/relatorio-seca"))).GetProperty("data");
        Assert.Equal(12, relatorio.GetProperty("meses").GetArrayLength());
        Assert.False(string.IsNullOrEmpty(relatorio.GetProperty("meses")[0].GetProperty("chuvaNome").GetString()));

        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var doVaqueiro = await api.EntrarAsync(login);
        Assert.Equal(HttpStatusCode.NotFound, (await doVaqueiro.GetAsync($"/api/v1/fazendas/{c.Fazenda}/chuva/relatorio-seca")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doVaqueiro.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/chuva/pluviometro",
            new { mm = "3", data = c.Hoje })).StatusCode);
    }

    [FatoComApi]
    public async Task Suporte_LancaEApaga_VaiParaATrilha()
    {
        var c = await Cenario.MontarAsync(api);
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var cliente = await api.EntrarAsync(suporte);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/chuva/pluviometro";
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync(rota, new { mm = "8", data = c.Hoje })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/{c.Hoje:yyyy-MM-dd}")).StatusCode);
        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono })).ToList();
        Assert.Contains(trilha, t => t.Contains("lançou uma chuva", StringComparison.Ordinal));
        Assert.Contains(trilha, t => t.Contains("apagou uma chuva", StringComparison.Ordinal));
    }
}
