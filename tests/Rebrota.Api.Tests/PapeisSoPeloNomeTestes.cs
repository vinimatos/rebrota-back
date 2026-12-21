using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Dapper;
using Npgsql;
using Rebrota.Api.Infrastructure.Http;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// Segurança dos papéis e perfis: só pelo nome, nunca pelo número; o 0 é "sem acesso"; o suporte ("super root") não
/// entra por nenhuma rota; o token de um perfil não abre a rota de outro.
/// </summary>
public sealed class PapeisSoPeloNomeTestes
{
    private static readonly JsonSerializerOptions Json = Opcoes();

    private static JsonSerializerOptions Opcoes()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new EnumSoPeloNome());
        return o;
    }

    private sealed record Pedido(Perfil? Perfil, PapelEquipe? Papel);

    [Fact]
    public void PapelNoSistema_ZeroESemAcesso_ENumerosFixos()
    {
        Assert.Equal(PapelNoSistema.Nenhum, default(PapelNoSistema));
        Assert.Equal([0, 1, 2, 3, 4, 5], Enum.GetValues<PapelNoSistema>().Select(p => (int)p));
        Assert.Equal(["Nenhum", "Produtor", "Admin", "Tecnico", "Credito", "Suporte"], Enum.GetNames<PapelNoSistema>());
    }

    [Fact]
    public void Token_NuncaLevaNenhum_EPerfilDesconhecidoNaoRecebePapel()
    {
        foreach (var perfil in Enum.GetValues<Perfil>())
            foreach (var suporte in new[] { false, true })
            {
                var papeis = ServicoTokens.Papeis(new Usuario { Perfil = perfil, Suporte = suporte });
                Assert.NotEmpty(papeis);
                Assert.DoesNotContain(nameof(PapelNoSistema.Nenhum), papeis);
                Assert.Equal(suporte, papeis.Contains(nameof(PapelNoSistema.Suporte)));
            }
        Assert.Empty(ServicoTokens.Papeis(new Usuario { Perfil = (Perfil)99 }));
        Assert.Empty(ServicoTokens.Papeis(new Usuario { Perfil = (Perfil)(-1) }));
    }

    [Theory]
    [InlineData("""{"perfil":"Admin"}""", Perfil.Admin)]
    [InlineData("""{"perfil":"tecnicocredito"}""", Perfil.TecnicoCredito)]
    [InlineData("""{"perfil":null}""", null)]
    [InlineData("""{}""", null)]
    public void Json_AceitaSoONome(string corpo, Perfil? esperado)
        => Assert.Equal(esperado, JsonSerializer.Deserialize<Pedido>(corpo, Json)!.Perfil);

    [Theory]
    [InlineData("""{"perfil":1}""")]
    [InlineData("""{"perfil":"1"}""")]
    [InlineData("""{"perfil":99}""")]
    [InlineData("""{"perfil":"-1"}""")]
    [InlineData("""{"perfil":"Produtor, Admin"}""")]
    [InlineData("""{"perfil":"Tecnico,Admin"}""")]
    [InlineData("""{"perfil":" Admin"}""")]
    [InlineData("""{"perfil":"Suporte"}""")]
    [InlineData("""{"perfil":"tecnico_credito"}""")]
    [InlineData("""{"perfil":true}""")]
    [InlineData("""{"papel":"Dono"}""")]
    [InlineData("""{"papel":0}""")]
    public void Json_RecusaNumeroVirgulaEOQueNaoExiste(string corpo) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Pedido>(corpo, Json));

    [Fact]
    public void Json_RespondeComONome_ENuncaComNumero()
    {
        Assert.Equal("""{"perfil":"TecnicoCredito","papel":"Vaqueiro"}""", JsonSerializer.Serialize(new Pedido(Perfil.TecnicoCredito, PapelEquipe.Vaqueiro), Json));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(new Pedido((Perfil)99, null), Json));
    }

    [Fact]
    public void NenhumPedido_TrazAMarcaDeSuporte_NemOPapelDoSistema()
    {
        var pedidos = typeof(ServicoTokens).Assembly.GetTypes()
            .Where(t => t.Namespace is { } n && (n.EndsWith(".Requests", StringComparison.Ordinal) || n.EndsWith(".Commands", StringComparison.Ordinal)));
        var proibidas = pedidos
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => (t, p)))
            .Where(x => x.p.Name.Equals("Suporte", StringComparison.OrdinalIgnoreCase)
                || (Nullable.GetUnderlyingType(x.p.PropertyType) ?? x.p.PropertyType) == typeof(PapelNoSistema))
            .Select(x => $"{x.t.Name}.{x.p.Name}");
        Assert.NotEmpty(pedidos);
        Assert.Empty(proibidas);
    }
}

/// <summary>Os mesmos ataques pela API inteira: 400 (não 500), nada gravado, e a rota de outro perfil fechada.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class PapeisSoPeloNomeApiTestes(ApiDeTeste api)
{
    private static readonly string[] Forjados = ["99", "1", "\"1\"", "\"Gerente, Vaqueiro\"", "\"Dono\"", "\"Suporte\"", "true"];

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static StringContent Corpo(string json) => new(json, System.Text.Encoding.UTF8, "application/json");

    [FatoComApi]
    public async Task Equipe_PapelForjado_400ENinguemCriado()
    {
        var (dono, loginDono) = await api.PessoaAsync();
        var (fazenda, _, _) = await api.FazendaAsync(dono);
        var cliente = await api.EntrarAsync(loginDono);

        foreach (var papel in Forjados)
        {
            var login = $"71{Random.Shared.Next(100_000_000, 999_999_999)}";
            var resposta = await cliente.PostAsync($"/api/v1/fazendas/{fazenda}/equipe", Corpo($$"""{"nome":"Zé","login":"{{login}}","papel":{{papel}}}"""));
            Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
            Assert.True((await CorpoAsync(resposta)).GetProperty("campos").TryGetProperty("papel", out _), papel);
            Assert.Null(await new Core.Dados.RepositorioUsuarios(api.Fabrica).ObterPorLoginAsync(login));
        }
        var semPapel = await CorpoAsync(await cliente.PostAsync($"/api/v1/fazendas/{fazenda}/equipe", Corpo("""{"nome":"Zé","login":"71988887777"}""")));
        Assert.Equal("Escolha o papel.", semPapel.GetProperty("campos").GetProperty("papel").GetString());
    }

    [FatoComApi]
    public async Task Suporte_CriarSemPerfilOuComNumero_NuncaViraAdministrador()
    {
        var (_, loginSuporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var suporte = await api.EntrarAsync(loginSuporte);
        var login = $"71{Random.Shared.Next(100_000_000, 999_999_999)}";

        foreach (var perfil in Forjados.Append("\"tecnico_credito\""))
        {
            var resposta = await suporte.PostAsync("/api/v1/suporte/usuarios", Corpo($$"""{"nome":"Zé","login":"{{login}}","perfil":{{perfil}}}"""));
            Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        }
        var semPerfil = await CorpoAsync(await suporte.PostAsync("/api/v1/suporte/usuarios", Corpo($$"""{"nome":"Zé","login":"{{login}}"}""")));
        Assert.Equal("Escolha o perfil.", semPerfil.GetProperty("campos").GetProperty("perfil").GetString());
        Assert.Null(await new Core.Dados.RepositorioUsuarios(api.Fabrica).ObterPorLoginAsync(login));
    }

    [FatoComApi]
    public async Task Admin_TrocarPerfilPeloNumero_400_EQueryPeloNumero_400()
    {
        var (_, loginAdmin) = await api.PessoaAsync(Perfil.Admin);
        var admin = await api.EntrarAsync(loginAdmin);
        var (alvo, _) = await api.PessoaAsync();

        foreach (var perfil in Forjados)
            Assert.Equal(HttpStatusCode.BadRequest,
                (await admin.PutAsync($"/api/v1/admin/usuarios/{alvo}/perfil", Corpo($$"""{"perfil":{{perfil}}}"""))).StatusCode);
        Assert.Equal(Perfil.Produtor, (await new Core.Dados.RepositorioUsuarios(api.Fabrica).ObterAsync(alvo))!.Perfil);

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/admin/cotacoes/dia?categoria=BoiGordo")).StatusCode);
        foreach (var categoria in new[] { "0", "1", "99", "BoiGordo,VacaGorda", "Nada" })
        {
            var resposta = await admin.GetAsync($"/api/v1/admin/cotacoes/dia?categoria={Uri.EscapeDataString(categoria)}");
            Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
            Assert.True((await CorpoAsync(resposta)).GetProperty("campos").TryGetProperty("categoria", out _), categoria);
        }
    }

    [FatoComApi]
    public async Task TokenDeUmPerfil_NaoAbreARotaDeOutro()
    {
        async Task<HttpClient> Entrar(Perfil perfil, bool suporte = false) => await api.EntrarAsync((await api.PessoaAsync(perfil, suporte)).Login);
        var produtor = await Entrar(Perfil.Produtor);
        var tecnico = await Entrar(Perfil.TecnicoCredito);
        var admin = await Entrar(Perfil.Admin);
        var suporte = await Entrar(Perfil.Produtor, suporte: true);

        foreach (var cliente in new[] { produtor, tecnico })
            Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync("/api/v1/admin/usuarios")).StatusCode);
        foreach (var cliente in new[] { produtor, tecnico, admin })
            Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync("/api/v1/suporte")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/admin/usuarios")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await suporte.GetAsync("/api/v1/suporte")).StatusCode);

        // Token com a assinatura trocada (papel forjado no meio): cai
        var token = admin.DefaultRequestHeaders.Authorization!.Parameter!;
        var forjado = api.CreateClient();
        forjado.DefaultRequestHeaders.Authorization = new("Bearer", token[..token.LastIndexOf('.')] + ".AAAA");
        Assert.Equal(HttpStatusCode.Unauthorized, (await forjado.GetAsync("/api/v1/admin/usuarios")).StatusCode);
    }

    [FatoComApi]
    public async Task Banco_SoLigaASuporteComALiberacaoDoConsole()
    {
        var (id, _) = await api.PessoaAsync();
        await using var conexao = await api.Fabrica.AbrirAsync();

        var direto = await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync("UPDATE usuario SET suporte = true WHERE id = @id", new { id }));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, direto.SqlState);
        var criado = await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO usuario (nome, login, senha_hash, perfil, suporte) VALUES ('Zé', @login, 'x', 'produtor', true)", new { login = Guid.NewGuid().ToString("N") }));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, criado.SqlState);
        Assert.False(await conexao.ExecuteScalarAsync<bool>("SELECT suporte FROM usuario WHERE id = @id", new { id }));

        // A liberação vale só dentro da transação
        await using (var t = await conexao.BeginTransactionAsync())
        {
            await conexao.ExecuteAsync("SET LOCAL rebrota.mudar_suporte = 'sim'", transaction: t);
            await conexao.ExecuteAsync("UPDATE usuario SET suporte = true WHERE id = @id", new { id }, t);
            await t.CommitAsync();
        }
        Assert.True(await conexao.ExecuteScalarAsync<bool>("SELECT suporte FROM usuario WHERE id = @id", new { id }));
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync("UPDATE usuario SET suporte = false WHERE id = @id", new { id }));
    }
}
