using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// Área técnica: só o administrador; as fazendas (nova pelo formulário e pelo CAR), os acessos (criar, senha, perfil,
/// aprovar o pedido, desativar; o próprio não muda) e o job do satélite.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class AdminApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static readonly string[] SoCorte = ["corte"];
    private static readonly string[] CamposDaFazenda = ["nome", "municipio", "uf", "donoId"];

    private async Task<(Guid Id, HttpClient Cliente)> AdminAsync()
    {
        var (id, login) = await api.PessoaAsync(Perfil.Admin);
        return (id, await api.EntrarAsync(login));
    }

    [FatoComApi]
    public async Task Fazendas_SoAdministrador_NovaPeloFormularioEPeloCar()
    {
        var (dono, loginDono) = await api.PessoaAsync();
        var (fazenda, _, _) = await api.FazendaAsync(dono);
        var produtor = await api.EntrarAsync(loginDono);
        Assert.Equal(HttpStatusCode.Forbidden, (await produtor.GetAsync("/api/v1/admin/fazendas")).StatusCode);

        var (_, admin) = await AdminAsync();
        var tela = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/fazendas"))).GetProperty("data");
        var existente = tela.GetProperty("fazendas").EnumerateArray().Single(f => f.GetProperty("id").GetGuid() == fazenda);
        Assert.True(existente.GetProperty("temDesenho").GetBoolean());
        Assert.Contains(tela.GetProperty("donos").EnumerateArray(), d => d.GetProperty("id").GetGuid() == dono);

        var vazia = await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/fazendas", new { }));
        foreach (var campo in CamposDaFazenda)
            Assert.True(vazia.GetProperty("campos").TryGetProperty(campo, out _), campo);

        var nova = (await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/fazendas",
            new { nome = "Sítio Novo", municipio = "Jacobina", uf = "ba", donoId = dono, tarefas = "120,5" }))).GetProperty("data");
        var novaId = nova.GetProperty("id").GetString();
        Assert.Equal($"/admin/fazendas/{novaId}", nova.GetProperty("link").GetProperty("endereco").GetString());
        tela = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/fazendas"))).GetProperty("data");
        var semDesenho = tela.GetProperty("fazendas").EnumerateArray().Single(f => f.GetProperty("id").GetString() == novaId);
        Assert.False(semDesenho.GetProperty("temDesenho").GetBoolean());

        var codigo = "BA-2917706-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        api.Sicar.Guardar(new ImovelSicar(codigo, "AT", null, 80, "Jacobina", 2917706, 1.2m, "IRU", null, null,
            """{"type":"Polygon","coordinates":[[[-42.9,-14.9],[-42.89,-14.9],[-42.89,-14.89],[-42.9,-14.89],[-42.9,-14.9]]]}""", "{}"));
        var pedido = new { numero = codigo, nome = "Fazenda do CAR", donoId = dono };
        var peloCar = await admin.PostAsJsonAsync("/api/v1/admin/fazendas/pelo-car", pedido);
        Assert.Equal(HttpStatusCode.OK, peloCar.StatusCode);
        Assert.Equal("Fazenda criada pelo CAR.", (await CorpoAsync(peloCar)).GetProperty("data").GetProperty("titulo").GetString());
        var deNovo = await admin.PostAsJsonAsync("/api/v1/admin/fazendas/pelo-car", pedido);
        Assert.Equal(HttpStatusCode.Conflict, deNovo.StatusCode);
        Assert.StartsWith("Este CAR já está na fazenda Fazenda do CAR", (await CorpoAsync(deNovo)).GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [FatoComApi]
    public async Task Acessos_CriarSenhaPerfilAprovarEDesativar_OProprioNaoMuda()
    {
        var (eu, admin) = await AdminAsync();
        var login = $"71{Random.Shared.Next(100_000_000, 999_999_999)}";
        var criado = await admin.PostAsJsonAsync("/api/v1/admin/usuarios", new { nome = "Técnico Novo", login, perfil = "Tecnico", senha = ApiDeTeste.Senha });
        Assert.Equal(HttpStatusCode.OK, criado.StatusCode);
        var repetido = await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/usuarios", new { nome = "Outro", login, senha = ApiDeTeste.Senha }));
        Assert.True(repetido.GetProperty("campos").TryGetProperty("login", out _));

        var tela = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/usuarios"))).GetProperty("data");
        var novo = tela.GetProperty("acessos").EnumerateArray().Single(a => a.GetProperty("nome").GetString() == "Técnico Novo");
        var novoId = novo.GetProperty("id").GetGuid();
        Assert.True(novo.GetProperty("trocarSenha").GetBoolean());
        Assert.True(tela.GetProperty("acessos").EnumerateArray().Single(a => a.GetProperty("id").GetGuid() == eu).GetProperty("eu").GetBoolean());

        var curta = await CorpoAsync(await admin.PutAsJsonAsync($"/api/v1/admin/usuarios/{novoId}/senha", new { senha = "123" }));
        Assert.True(curta.GetProperty("campos").TryGetProperty("senha", out _));
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/v1/admin/usuarios/{novoId}/senha", new { senha = ApiDeTeste.Senha })).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/v1/admin/usuarios/{eu}/perfil", new { perfil = "Produtor" })).StatusCode);
        var mesmo = (await CorpoAsync(await admin.PutAsJsonAsync($"/api/v1/admin/usuarios/{novoId}/perfil", new { perfil = "Tecnico" }))).GetProperty("data");
        Assert.True(mesmo.GetProperty("jaRegistrado").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/v1/admin/usuarios/{novoId}/perfil", new { perfil = "Credito" })).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/v1/admin/usuarios/{eu}/ativo", new { ativo = false })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/v1/admin/usuarios/{novoId}/ativo", new { ativo = false })).StatusCode);
        var entrar = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha });
        Assert.Equal(HttpStatusCode.Unauthorized, entrar.StatusCode);

        // O pedido do "Criar meu acesso": aprovado, entra
        var email = $"pedido-{Guid.NewGuid():N}@teste.com";
        await api.CreateClient().PostAsJsonAsync("/api/v1/cadastro",
            new { nome = "Produtor Pedindo", login = email, senha = ApiDeTeste.Senha, confirmar = ApiDeTeste.Senha, cria = SoCorte });
        var pedidos = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/usuarios"))).GetProperty("data").GetProperty("pedidos");
        var pedido = pedidos.EnumerateArray().Single(p => p.GetProperty("login").GetString() == email);
        Assert.Equal("EmAnalise", pedido.GetProperty("acesso").GetString());
        var pedidoId = pedido.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{pedidoId}/decisao", new { aprovar = true })).StatusCode);
        var jaDecidido = (await CorpoAsync(await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{pedidoId}/decisao", new { aprovar = false })))
            .GetProperty("data");
        Assert.True(jaDecidido.GetProperty("jaRegistrado").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await api.CreateClient().PostAsJsonAsync("/api/v1/auth/entrar", new { login = email, senha = ApiDeTeste.Senha })).StatusCode);
    }

    [FatoComApi]
    public async Task Processamentos_ListaEProcessarAgoraSoComOJobNoServidor()
    {
        var (_, admin) = await AdminAsync();
        var lista = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/processamentos?pagina=1"))).GetProperty("data");
        Assert.False(lista.GetProperty("jobLeFila").GetBoolean());
        Assert.Equal(1, lista.GetProperty("pagina").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync("/api/v1/admin/processamentos", null)).StatusCode);
    }
}
