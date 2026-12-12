using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;

namespace Rebrota.Api.Tests;

/// <summary>
/// Entrar, renovar com rotação, sair, senha temporária e a mesma resposta para quem não sabe a senha; as preferências e o
/// termo de uso, que, configurado, trava as outras rotas até o aceite da versão em vigor.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ContaApiTestes(ApiDeTeste api)
{
    private static readonly string[] CriaRepetida = ["corte", "corte", "nada"];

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

    [FatoComApi]
    public async Task Preferencias_SalvarTemaAvisosECriacoes_ESemTermoConfigurado404()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = await api.EntrarAsync(login);
        var antes = (await CorpoAsync(await cliente.GetAsync("/api/v1/conta"))).GetProperty("data");
        Assert.False(antes.GetProperty("temaEscuro").GetBoolean());
        Assert.Contains(antes.GetProperty("criacoes").EnumerateArray(), c => c.GetProperty("codigo").GetString() == "corte");

        var salvo = await cliente.PutAsJsonAsync("/api/v1/conta/preferencias", new { temaEscuro = true, notificacoes = true, cria = CriaRepetida });
        Assert.Equal("Preferências salvas.", (await CorpoAsync(salvo)).GetProperty("data").GetProperty("titulo").GetString());
        var depois = (await CorpoAsync(await cliente.GetAsync("/api/v1/conta"))).GetProperty("data");
        Assert.True(depois.GetProperty("temaEscuro").GetBoolean());
        Assert.Equal("corte", Assert.Single(depois.GetProperty("cria").EnumerateArray()).GetString());
        Assert.True((await CorpoAsync(await cliente.GetAsync("/api/v1/auth/eu"))).GetProperty("data").GetProperty("temaEscuro").GetBoolean());

        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync("/api/v1/conta/termo")).StatusCode);
    }

    [FatoComApi]
    public async Task Termo_TravaAteAceitarAVersaoEmVigor()
    {
        var (_, login) = await api.PessoaAsync();
        await using var comTermo = api.WithWebHostBuilder(b => b.UseSetting("Sistema:Termo:Versao", "2026-12").UseSetting("Sistema:Termo:Url", "https://exemplo.org/termo"));
        var cliente = comTermo.CreateClient();
        var entrar = await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha }));
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", entrar.GetProperty("data").GetProperty("tokenAcesso").GetString());

        var travado = await cliente.GetAsync("/api/v1/conta");
        Assert.Equal(HttpStatusCode.Forbidden, travado.StatusCode);
        Assert.Equal("Aceite o termo de uso para continuar.", (await CorpoAsync(travado)).GetProperty("message").GetString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/v1/auth/eu")).StatusCode);

        var termo = (await CorpoAsync(await cliente.GetAsync("/api/v1/conta/termo"))).GetProperty("data");
        Assert.Equal("2026-12", termo.GetProperty("versao").GetString());
        Assert.Equal("https://exemplo.org/termo", termo.GetProperty("link").GetString());
        Assert.False(termo.GetProperty("aceito").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PostAsJsonAsync("/api/v1/conta/termo", new { versao = "2025-01" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync("/api/v1/conta/termo", new { versao = "2026-12" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/v1/conta")).StatusCode);
        Assert.True((await CorpoAsync(await cliente.GetAsync("/api/v1/conta/termo"))).GetProperty("data").GetProperty("aceito").GetBoolean());
    }

    [FatoComApi]
    public async Task PerguntaCria_ProdutorSemRespostaEhPerguntadoUmaVez()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = api.CreateClient();
        var entrar = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha }))).GetProperty("data");
        Assert.True(entrar.GetProperty("usuario").GetProperty("perguntarCria").GetBoolean());
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", entrar.GetProperty("tokenAcesso").GetString());

        var pergunta = (await CorpoAsync(await cliente.GetAsync("/api/v1/conta/criacao"))).GetProperty("data");
        Assert.False(string.IsNullOrWhiteSpace(pergunta.GetProperty("titulo").GetString()));
        Assert.Contains(pergunta.GetProperty("criacoes").EnumerateArray(), c => c.GetProperty("codigo").GetString() == "corte");
        Assert.Empty(pergunta.GetProperty("cria").EnumerateArray());

        var vazia = await cliente.PostAsJsonAsync("/api/v1/conta/criacao", new { cria = Array.Empty<string>() });
        Assert.Equal(HttpStatusCode.BadRequest, vazia.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace((await CorpoAsync(vazia)).GetProperty("campos").GetProperty("cria").GetString()));

        var salvo = await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/conta/criacao", new { cria = CriaRepetida }));
        Assert.True(salvo.GetProperty("success").GetBoolean(), salvo.ToString());
        Assert.False((await CorpoAsync(await cliente.GetAsync("/api/v1/auth/eu"))).GetProperty("data").GetProperty("perguntarCria").GetBoolean());
        Assert.Equal("corte", Assert.Single((await CorpoAsync(await cliente.GetAsync("/api/v1/conta/criacao"))).GetProperty("data").GetProperty("cria").EnumerateArray()).GetString());

        // Quem não é produtor não é perguntado
        var (_, admin) = await api.PessoaAsync(Rebrota.Core.Dominio.Perfil.Admin);
        var doAdmin = (await CorpoAsync(await api.CreateClient().PostAsJsonAsync("/api/v1/auth/entrar", new { login = admin, senha = ApiDeTeste.Senha }))).GetProperty("data");
        Assert.False(doAdmin.GetProperty("usuario").GetProperty("perguntarCria").GetBoolean());
    }
}
