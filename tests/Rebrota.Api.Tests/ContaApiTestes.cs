using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Rebrota.Api.Tests;

/// <summary>Entrar, renovar com rotação, sair, senha temporária e a mesma resposta para quem não sabe a senha.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class ContaApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Entrar_Renovar_Reusar_Sair()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = api.CreateClient();

        var entrada = await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha }));
        var renovacao = entrada.GetProperty("data").GetProperty("tokenRenovacao").GetString();
        Assert.Equal(["Produtor"], entrada.GetProperty("data").GetProperty("usuario").GetProperty("papeis").EnumerateArray().Select(p => p.GetString()));

        var renovada = await cliente.PostAsJsonAsync("/api/v1/auth/renovar", new { tokenRenovacao = renovacao });
        Assert.Equal(HttpStatusCode.OK, renovada.StatusCode);
        var nova = (await CorpoAsync(renovada)).GetProperty("data").GetProperty("tokenRenovacao").GetString();
        Assert.NotEqual(renovacao, nova);

        // O token usado voltou: a entrada inteira termina, até o novo
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.PostAsJsonAsync("/api/v1/auth/renovar", new { tokenRenovacao = renovacao })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.PostAsJsonAsync("/api/v1/auth/renovar", new { tokenRenovacao = nova })).StatusCode);
    }

    [FatoComApi]
    public async Task Sair_ARenovacaoParaDeValer()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = api.CreateClient();
        var entrada = await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha }));
        var renovacao = entrada.GetProperty("data").GetProperty("tokenRenovacao").GetString();

        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync("/api/v1/auth/sair", new { tokenRenovacao = renovacao })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.PostAsJsonAsync("/api/v1/auth/renovar", new { tokenRenovacao = renovacao })).StatusCode);
    }

    [FatoComApi]
    public async Task SenhaErrada_ELoginQueNaoExiste_MesmaResposta()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = api.CreateClient();
        var errada = await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = "nao-e-essa" });
        var ninguem = await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login = "71900000000", senha = "nao-e-essa" });

        Assert.Equal(HttpStatusCode.Unauthorized, errada.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, ninguem.StatusCode);
        Assert.Equal((await CorpoAsync(errada)).GetProperty("message").GetString(), (await CorpoAsync(ninguem)).GetProperty("message").GetString());
    }

    [FatoComApi]
    public async Task SenhaTemporaria_SoAContaResponde_AteTrocar()
    {
        var (_, login) = await api.PessoaAsync(trocarSenha: true);
        var cliente = await api.EntrarAsync(login);

        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync("/api/v1/fazendas")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/v1/auth/eu")).StatusCode);

        var trocada = await cliente.PutAsJsonAsync("/api/v1/auth/senha", new { atual = ApiDeTeste.Senha, nova = "Senha-nova-2", confirmacao = "Senha-nova-2" });
        Assert.Equal(HttpStatusCode.OK, trocada.StatusCode);
        // O token de antes caiu (carimbo trocado); o novo abre tudo
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/v1/auth/eu")).StatusCode);
        var token = (await CorpoAsync(trocada)).GetProperty("data").GetProperty("tokenAcesso").GetString();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/v1/fazendas")).StatusCode);
    }

    [FatoComApi]
    public async Task SemToken_401_NoEnvelope()
    {
        var resposta = await api.CreateClient().GetAsync("/api/v1/fazendas");
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
        Assert.False((await CorpoAsync(resposta)).GetProperty("success").GetBoolean());
    }

    [FatoComApi]
    public async Task CamposVazios_ErroPorCampo()
    {
        var corpo = await CorpoAsync(await api.CreateClient().PostAsJsonAsync("/api/v1/auth/entrar", new { }));
        var campos = corpo.GetProperty("campos");
        Assert.True(campos.TryGetProperty("login", out _));
        Assert.True(campos.TryGetProperty("senha", out _));
    }
}
