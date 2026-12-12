using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Tests;

/// <summary>
/// Cadastro: criar o acesso sem login (a conta nasce em análise e não entra) e o produtor cadastrar a fazenda pelo CAR,
/// pelo número ou pelo GPS, com o SICAR dos testes (<see cref="SicarDeTeste"/>).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class CadastroApiTestes(ApiDeTeste api)
{
    private static int _imoveis;

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private FrasesCadastro Textos => api.Services.GetRequiredService<Frases>().Cadastro;

    /// <summary>Um imóvel novo no SICAR dos testes, num quadrado de 1 km longe das fazendas do <see cref="ApiDeTeste"/>.</summary>
    private (string Codigo, double Lon, double Lat) Imovel(string status = "AT")
    {
        var n = Interlocked.Increment(ref _imoveis);
        var codigo = "BA-2917706-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        double x = -41.5 + n * 0.05, y = -13.5;
        var geo = string.Create(CultureInfo.InvariantCulture,
            $$"""{"type":"Polygon","coordinates":[[[{{x}},{{y}}],[{{x + 0.01}},{{y}}],[{{x + 0.01}},{{y + 0.01}}],[{{x}},{{y + 0.01}}],[{{x}},{{y}}]]]}""");
        api.Sicar.Guardar(new ImovelSicar(codigo, status, null, 100, "Jacobina", 2917706, 1.5m, "IRU", null, null, geo, "{}"));
        return (codigo, x + 0.005, y + 0.005);
    }

    [FatoComApi]
    public async Task PedirAcesso_SemLogin_NasceEmAnalise_ELoginRepetidoNaoCria()
    {
        var anonimo = api.CreateClient();
        var vazio = await CorpoAsync(await anonimo.PostAsJsonAsync("/api/v1/cadastro", new { }));
        Assert.True(vazio.GetProperty("campos").TryGetProperty("cria", out _), vazio.ToString());
        Assert.True(vazio.GetProperty("campos").TryGetProperty("login", out _), vazio.ToString());

        var login = $"pedido-{Guid.NewGuid():N}@teste.com";
        var pedido = new { nome = "Maria do Sítio", login, senha = ApiDeTeste.Senha, confirmar = ApiDeTeste.Senha, cria = new[] { "corte", "leite", "nada" } };
        var resposta = await anonimo.PostAsJsonAsync("/api/v1/cadastro", pedido);
        var corpo = await CorpoAsync(resposta);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(Textos.EmAnaliseTitulo, corpo.GetProperty("data").GetProperty("titulo").GetString());
        Assert.Contains(login, corpo.GetProperty("data").GetProperty("detalhe").GetString(), StringComparison.Ordinal);

        // Em análise: a senha confere, mas não entra
        var entrar = await anonimo.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha });
        Assert.Equal(HttpStatusCode.Forbidden, entrar.StatusCode);

        var repetido = await CorpoAsync(await anonimo.PostAsJsonAsync("/api/v1/cadastro", pedido));
        Assert.Equal(Textos.LoginEmUso, repetido.GetProperty("campos").GetProperty("login").GetString());
    }

    [FatoComApi]
    public async Task FazendaPeloNumero_BuscaPrevia_Cadastra_EOMesmoCarNaoEntraDeNovo()
    {
        var (_, loginTecnico) = await api.PessoaAsync(Perfil.Tecnico);
        var tecnico = await api.EntrarAsync(loginTecnico);
        Assert.Equal(HttpStatusCode.NotFound, (await tecnico.GetAsync("/api/v1/cadastro/fazenda")).StatusCode);

        var (_, login) = await api.PessoaAsync();
        var cliente = await api.EntrarAsync(login);
        var tela = (await CorpoAsync(await cliente.GetAsync("/api/v1/cadastro/fazenda"))).GetProperty("data");
        Assert.Equal(0, tela.GetProperty("aConferir").GetInt32());
        Assert.False(tela.GetProperty("noLimite").GetBoolean());
        Assert.False(tela.GetProperty("temFazenda").GetBoolean());

        var invalido = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca", new { numero = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
        Assert.True((await CorpoAsync(invalido)).GetProperty("campos").TryGetProperty("numero", out _));

        var naoExiste = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca",
            new { numero = "BA-2917706-" + Guid.NewGuid().ToString("N") }))).GetProperty("data");
        Assert.Equal(Textos.NaoAchou, naoExiste.GetProperty("recusa").GetString());
        Assert.False(naoExiste.GetProperty("guardar").GetBoolean());

        var semResposta = "BA-2917706-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        api.Sicar.ForaDoAr(semResposta);
        var foraDoAr = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca", new { numero = semResposta }))).GetProperty("data");
        Assert.True(foraDoAr.GetProperty("guardar").GetBoolean());

        var (codigo, _, _) = Imovel();
        var busca = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca", new { numero = codigo.ToLowerInvariant() })))
            .GetProperty("data");
        Assert.Equal(codigo, busca.GetProperty("numero").GetString());
        Assert.Equal(JsonValueKind.Null, busca.GetProperty("recusa").ValueKind);
        Assert.Equal("Jacobina", busca.GetProperty("previa").GetProperty("municipio").GetString());
        Assert.Equal("Polygon", busca.GetProperty("mapa").GetProperty("imovel").GetProperty("type").GetString());

        var semNome = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda", new { numero = codigo, nome = "" });
        Assert.True((await CorpoAsync(semNome)).GetProperty("campos").TryGetProperty("nome", out _));

        var cadastro = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda", new { numero = codigo, nome = "Fazenda Pelo CAR" });
        var aviso = (await CorpoAsync(cadastro)).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, cadastro.StatusCode);
        Assert.Equal(Textos.Criada, aviso.GetProperty("titulo").GetString());
        Assert.Equal($"/fazenda/{aviso.GetProperty("id").GetString()}", aviso.GetProperty("link").GetProperty("endereco").GetString());

        tela = (await CorpoAsync(await cliente.GetAsync("/api/v1/cadastro/fazenda"))).GetProperty("data");
        Assert.Equal(1, tela.GetProperty("aConferir").GetInt32());
        Assert.True(tela.GetProperty("temFazenda").GetBoolean());

        var deNovo = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca", new { numero = codigo }))).GetProperty("data");
        Assert.Equal(Textos.JaCadastrado, deNovo.GetProperty("recusa").GetString());
        var outraVez = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda", new { numero = codigo, nome = "De novo" });
        Assert.Equal(HttpStatusCode.Conflict, outraVez.StatusCode);
    }

    [FatoComApi]
    public async Task FazendaPeloGps_DentroDeUmSoCarVaiParaAPrevia_ECanceladoNaoEntra()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = await api.EntrarAsync(login);

        var semPonto = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/gps", new { });
        Assert.Equal(HttpStatusCode.BadRequest, semPonto.StatusCode);
        Assert.True((await CorpoAsync(semPonto)).GetProperty("campos").TryGetProperty("gps", out _));

        var (codigo, lon, lat) = Imovel();
        var gps = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/gps", new
        {
            lat = lat.ToString(CultureInfo.InvariantCulture), lon = lon.ToString(CultureInfo.InvariantCulture), precisao = "20",
        });
        var achado = (await CorpoAsync(gps)).GetProperty("data");
        Assert.Equal(codigo, achado.GetProperty("numero").GetString());
        Assert.Equal("local", achado.GetProperty("mapa").GetProperty("pontos")[0].GetProperty("tipo").GetString());

        var (cancelado, _, _) = Imovel(status: "CA");
        var busca = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca", new { numero = cancelado }))).GetProperty("data");
        Assert.Equal(Textos.Cancelado, busca.GetProperty("recusa").GetString());
        var cadastro = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda", new { numero = cancelado, nome = "Cancelada" });
        Assert.Equal(HttpStatusCode.Conflict, cadastro.StatusCode);
    }
}
