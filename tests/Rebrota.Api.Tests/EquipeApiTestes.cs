using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>A equipe: o acesso novo sai com senha temporária uma vez, quem já vê a fazenda não entra, e o vaqueiro grava o pasto.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class EquipeApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Dono_PoeVaqueiroNovo_QueEntraComASenhaTemporaria()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var login = $"71{Random.Shared.Next(100_000_000, 999_999_999)}";
        var novo = await CorpoAsync(await cliente.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/equipe",
            new { nome = "Zé do curral", login, papel = "Vaqueiro" }));
        Assert.True(novo.GetProperty("success").GetBoolean(), novo.ToString());
        var senha = novo.GetProperty("data").GetProperty("senhaTemporaria").GetString()!;

        var vaqueiro = api.CreateClient();
        var entrada = await CorpoAsync(await vaqueiro.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha }));
        Assert.True(entrada.GetProperty("data").GetProperty("sessao").GetProperty("usuario").GetProperty("trocarSenha").GetBoolean(), entrada.ToString());

        var membros = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/equipe"))).GetProperty("data").GetProperty("membros");
        Assert.Equal("Vaqueiro", membros.EnumerateArray().Single().GetProperty("papel").GetString());
    }

    [FatoComApi]
    public async Task Administrador_NaoEntraNaEquipe()
    {
        var c = await Cenario.MontarAsync(api);
        var (_, admin) = await api.PessoaAsync(Perfil.Admin);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var resposta = await cliente.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/equipe", new { login = admin, papel = "Gerente" });
        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.True((await CorpoAsync(resposta)).GetProperty("campos").TryGetProperty("login", out _));
    }
}
