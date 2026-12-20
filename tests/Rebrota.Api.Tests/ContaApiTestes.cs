using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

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
        var renovacao = entrada.GetProperty("data").GetProperty("sessao").GetProperty("tokenRenovacao").GetString();
        Assert.Equal(["Produtor"], entrada.GetProperty("data").GetProperty("sessao").GetProperty("usuario").GetProperty("papeis").EnumerateArray().Select(p => p.GetString()));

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
        var renovacao = entrada.GetProperty("data").GetProperty("sessao").GetProperty("tokenRenovacao").GetString();

        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync("/api/v1/auth/sair", new { tokenRenovacao = renovacao })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.PostAsJsonAsync("/api/v1/auth/renovar", new { tokenRenovacao = renovacao })).StatusCode);
    }

    /// <summary>O Set-Cookie de um nome (o cookie de teste não vai sozinho: é Secure e o servidor de teste é http).</summary>
    private static string? SetCookie(HttpResponseMessage resposta, string nome) =>
        resposta.Headers.TryGetValues("Set-Cookie", out var valores) ? valores.FirstOrDefault(v => v.StartsWith(nome + "=", StringComparison.Ordinal)) : null;

    private static string ValorDoCookie(string setCookie) => setCookie[(setCookie.IndexOf('=', StringComparison.Ordinal) + 1)..setCookie.IndexOf(';', StringComparison.Ordinal)];

    private static HttpRequestMessage PedidoComCookie(string caminho, string nome, string valor) =>
        new(HttpMethod.Post, caminho) { Content = JsonContent.Create(new { }), Headers = { { "Cookie", $"{nome}={valor}" } } };

    [FatoComApi]
    public async Task CookieDeRenovacao_EntrarRenovarESair_SemOTokenNoCorpo()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var entrada = await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha });
        var cookie = SetCookie(entrada, "rebrota_renovacao");
        Assert.NotNull(cookie);
        foreach (var parte in new[] { "httponly", "secure", "samesite=none", "path=/api/v1/auth", "expires=", "partitioned" })
            Assert.Contains(parte, cookie, StringComparison.OrdinalIgnoreCase);
        var token = ValorDoCookie(cookie);
        Assert.Equal((await CorpoAsync(entrada)).GetProperty("data").GetProperty("sessao").GetProperty("tokenRenovacao").GetString(), Uri.UnescapeDataString(token));

        // Renovar só com o cookie: sessão nova e cookie trocado
        var renovada = await cliente.SendAsync(PedidoComCookie("/api/v1/auth/renovar", "rebrota_renovacao", token));
        Assert.Equal(HttpStatusCode.OK, renovada.StatusCode);
        var novo = SetCookie(renovada, "rebrota_renovacao");
        Assert.NotNull(novo);
        Assert.NotEqual(token, ValorDoCookie(novo));

        // O cookie antigo de novo: recusa, e o cookie sai
        var reusada = await cliente.SendAsync(PedidoComCookie("/api/v1/auth/renovar", "rebrota_renovacao", token));
        Assert.Equal(HttpStatusCode.Unauthorized, reusada.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", SetCookie(reusada, "rebrota_renovacao"), StringComparison.OrdinalIgnoreCase);
    }

    [FatoComApi]
    public async Task CookieDeRenovacao_SemLembrar_CookieDeSessao_ESairEncerra()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var entrada = await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha, lembrar = false });
        var cookie = SetCookie(entrada, "rebrota_renovacao_sessao");
        Assert.NotNull(cookie);
        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase);

        // A renovação segue sem "lembrar"
        var renovada = await cliente.SendAsync(PedidoComCookie("/api/v1/auth/renovar", "rebrota_renovacao_sessao", ValorDoCookie(cookie)));
        Assert.Equal(HttpStatusCode.OK, renovada.StatusCode);
        var novo = SetCookie(renovada, "rebrota_renovacao_sessao");
        Assert.NotNull(novo);
        Assert.DoesNotContain("expires=", novo, StringComparison.OrdinalIgnoreCase);

        var saida = await cliente.SendAsync(PedidoComCookie("/api/v1/auth/sair", "rebrota_renovacao_sessao", ValorDoCookie(novo)));
        Assert.Equal(HttpStatusCode.OK, saida.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", SetCookie(saida, "rebrota_renovacao_sessao"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await cliente.SendAsync(PedidoComCookie("/api/v1/auth/renovar", "rebrota_renovacao_sessao", ValorDoCookie(novo)))).StatusCode);
    }

    [FatoComApi]
    public async Task Cors_ComCredenciais_SoParaAsOrigensDoFront()
    {
        await using var comOrigem = api.WithWebHostBuilder(b => b.UseSetting("Cors:Origens", "https://front.exemplo.org"));
        var cliente = comOrigem.CreateClient();
        HttpRequestMessage Licenca(string origem) => new(HttpMethod.Options, "/api/v1/auth/renovar")
        {
            Headers = { { "Origin", origem }, { "Access-Control-Request-Method", "POST" }, { "Access-Control-Request-Headers", "content-type" } },
        };

        var doFront = await cliente.SendAsync(Licenca("https://front.exemplo.org"));
        Assert.Equal("https://front.exemplo.org", Assert.Single(doFront.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("true", Assert.Single(doFront.Headers.GetValues("Access-Control-Allow-Credentials")));
        Assert.False((await cliente.SendAsync(Licenca("https://outro.exemplo.org"))).Headers.Contains("Access-Control-Allow-Origin"));

        // O nome do arquivo baixado fica visível para o front em outra origem
        var resposta = await cliente.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/saude") { Headers = { { "Origin", "https://front.exemplo.org" } } });
        Assert.Contains("Content-Disposition", Assert.Single(resposta.Headers.GetValues("Access-Control-Expose-Headers")));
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
        // A sessão nova também vai para o cookie do front web
        Assert.NotNull(SetCookie(trocada, "rebrota_renovacao"));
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
    public async Task Preferencias_SalvarAvisosECriacoes_ESemTermoConfigurado404()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = await api.EntrarAsync(login);
        var antes = (await CorpoAsync(await cliente.GetAsync("/api/v1/conta"))).GetProperty("data");
        Assert.False(antes.GetProperty("notificacoes").GetBoolean());
        Assert.False(antes.TryGetProperty("temaEscuro", out _));
        Assert.Contains(antes.GetProperty("criacoes").EnumerateArray(), c => c.GetProperty("codigo").GetString() == "corte");

        var salvo = await cliente.PutAsJsonAsync("/api/v1/conta/preferencias", new { notificacoes = true, cria = CriaRepetida });
        Assert.Equal("Preferências salvas.", (await CorpoAsync(salvo)).GetProperty("data").GetProperty("titulo").GetString());
        var depois = (await CorpoAsync(await cliente.GetAsync("/api/v1/conta"))).GetProperty("data");
        Assert.True(depois.GetProperty("notificacoes").GetBoolean());
        Assert.Equal("corte", Assert.Single(depois.GetProperty("cria").EnumerateArray()).GetString());
        Assert.True((await CorpoAsync(await cliente.GetAsync("/api/v1/auth/eu"))).GetProperty("data").GetProperty("notificacoes").GetBoolean());

        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync("/api/v1/conta/termo")).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await CorpoAsync(await cliente.GetAsync("/api/v1/auth/eu"))).GetProperty("data").GetProperty("termoPendente").ValueKind);
    }

    [FatoComApi]
    public async Task Termo_TravaAteAceitarAVersaoEmVigor()
    {
        var (_, login) = await api.PessoaAsync();
        await using var comTermo = api.WithWebHostBuilder(b => b.UseSetting("Sistema:Termo:Versao", "2026-12").UseSetting("Sistema:Termo:Url", "https://exemplo.org/termo"));
        var cliente = comTermo.CreateClient();
        var entrar = await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha }));
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", entrar.GetProperty("data").GetProperty("sessao").GetProperty("tokenAcesso").GetString());
        // O login já diz a versão que falta aceitar (o front não pergunta à parte)
        Assert.Equal("2026-12", entrar.GetProperty("data").GetProperty("sessao").GetProperty("usuario").GetProperty("termoPendente").GetString());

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
        Assert.Equal(JsonValueKind.Null, (await CorpoAsync(await cliente.GetAsync("/api/v1/auth/eu"))).GetProperty("data").GetProperty("termoPendente").ValueKind);
    }

    [FatoComApi]
    public async Task PerguntaCria_ProdutorSemRespostaEhPerguntadoUmaVez()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = api.CreateClient();
        var entrar = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha }))).GetProperty("data").GetProperty("sessao");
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
        var doAdmin = (await CorpoAsync(await api.CreateClient().PostAsJsonAsync("/api/v1/auth/entrar", new { login = admin, senha = ApiDeTeste.Senha }))).GetProperty("data").GetProperty("sessao");
        Assert.False(doAdmin.GetProperty("usuario").GetProperty("perguntarCria").GetBoolean());
    }
}
