using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// Painel de suporte: só o suporte; o panorama e os acessos, criar acesso com senha temporária, as ações de socorro (as
/// próprias, só desbloquear), a equipe pelo acesso, a trilha com cada ação e os primeiros passos das fazendas.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class SuporteApiTestes(ApiDeTeste api)
{
    private static readonly string[] Caprinos = ["caprinos"];

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private async Task<(Guid Id, HttpClient Cliente)> SuporteAsync()
    {
        var (id, login) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        return (id, await api.EntrarAsync(login));
    }

    [FatoComApi]
    public async Task Painel_SoSuporte_CriarAcessoComSenhaTemporaria_ETrilha()
    {
        var (_, loginAdmin) = await api.PessoaAsync(Perfil.Admin);
        var admin = await api.EntrarAsync(loginAdmin);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1/suporte")).StatusCode);

        var (eu, suporte) = await SuporteAsync();
        var painel = (await CorpoAsync(await suporte.GetAsync("/api/v1/suporte"))).GetProperty("data");
        Assert.True(painel.GetProperty("panorama").GetProperty("usuarios").GetInt32() > 0);
        Assert.Contains(painel.GetProperty("acessos").EnumerateArray(), a => a.GetProperty("id").GetGuid() == eu);

        var vazio = await CorpoAsync(await suporte.PostAsJsonAsync("/api/v1/suporte/usuarios", new { }));
        Assert.True(vazio.GetProperty("campos").TryGetProperty("login", out _));
        // Sem perfil é erro: nunca vira administrador por falta de escolha
        Assert.True(vazio.GetProperty("campos").TryGetProperty("perfil", out _));
        var login = $"71{Random.Shared.Next(100_000_000, 999_999_999)}";
        var criado = (await CorpoAsync(await suporte.PostAsJsonAsync("/api/v1/suporte/usuarios", new { nome = "Admin Novo", login, perfil = "Admin" })))
            .GetProperty("data");
        var senha = criado.GetProperty("senha").GetString()!;
        var novoId = Guid.Parse(criado.GetProperty("aviso").GetProperty("id").GetString()!);
        Assert.Equal($"/suporte/usuarios/{novoId}", criado.GetProperty("aviso").GetProperty("link").GetProperty("endereco").GetString());
        var entrar = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha });
        Assert.Equal(HttpStatusCode.OK, entrar.StatusCode);
        var repetido = await CorpoAsync(await suporte.PostAsJsonAsync("/api/v1/suporte/usuarios", new { nome = "Outro", login, perfil = "Produtor" }));
        Assert.True(repetido.GetProperty("campos").TryGetProperty("login", out _));

        var trilha = (await CorpoAsync(await suporte.GetAsync("/api/v1/suporte/historico"))).GetProperty("data");
        Assert.Contains(trilha.GetProperty("eventos").EnumerateArray(), e => e.GetProperty("descricao").GetString() == "Criou o acesso (Administrador) de Admin Novo."
            || (e.GetProperty("usuarioId").ValueKind == JsonValueKind.String && e.GetProperty("usuarioId").GetGuid() == novoId));

        var passos = (await CorpoAsync(await suporte.GetAsync("/api/v1/suporte/primeiros-passos"))).GetProperty("data").GetProperty("fazendas");
        Assert.Equal(JsonValueKind.Array, passos.ValueKind);
    }

    [FatoComApi]
    public async Task Convites_SoSuporteGera_OCodigoServeNoCadastro_ERevogarTrava()
    {
        var (_, loginAdmin) = await api.PessoaAsync(Perfil.Admin);
        var admin = await api.EntrarAsync(loginAdmin);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1/suporte/convites")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync("/api/v1/suporte/convites", new { })).StatusCode);
        var (_, loginProdutor) = await api.PessoaAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await (await api.EntrarAsync(loginProdutor)).PostAsJsonAsync("/api/v1/suporte/convites", new { })).StatusCode);

        var (_, suporte) = await SuporteAsync();
        var invalido = await CorpoAsync(await suporte.PostAsJsonAsync("/api/v1/suporte/convites",
            new { para = "x", email = "nao-e-email", dias = "0", usos = "abc" }));
        foreach (var campo in new[] { "para", "email", "dias", "usos" })
            Assert.True(invalido.GetProperty("campos").TryGetProperty(campo, out _), campo);
        var jaTem = $"ja-{Guid.NewGuid():N}@teste.com";
        await new Rebrota.Core.Dados.RepositorioUsuarios(api.Fabrica).CriarPedidoAsync("Já Tem", jaTem, null, "x", [Criacao.Corte]);
        var emUso = await CorpoAsync(await suporte.PostAsJsonAsync("/api/v1/suporte/convites", new { email = jaTem }));
        Assert.True(emUso.GetProperty("campos").TryGetProperty("email", out _));

        // Gerar com o padrão (1 conta, 30 dias): o código só aparece agora
        var gerado = (await CorpoAsync(await suporte.PostAsJsonAsync("/api/v1/suporte/convites", new { para = "Seu Zé da Lagoa" }))).GetProperty("data");
        var codigo = gerado.GetProperty("codigo").GetString()!;
        Assert.Matches("^[2-9A-HJ-NP-Z]{4}-[2-9A-HJ-NP-Z]{4}-[2-9A-HJ-NP-Z]{4}$", codigo);
        Assert.Equal($"/cadastro?convite={codigo}", gerado.GetProperty("endereco").GetString());
        var convite = gerado.GetProperty("convite");
        Assert.Equal(codigo[^4..], convite.GetProperty("final").GetString());
        Assert.Equal("Valendo", convite.GetProperty("situacao").GetString());
        Assert.Equal(1, convite.GetProperty("usosMaximos").GetInt32());
        Assert.True(convite.GetProperty("podeRevogar").GetBoolean());
        var id = convite.GetProperty("id").GetInt64();
        await using (var conexao = await api.Fabrica.AbrirAsync())
        {
            // No banco, só o hash
            Assert.Equal(0, await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM convite WHERE codigo_hash LIKE '%' || @parte || '%'",
                new { parte = codigo[..4] }));
        }

        var email = $"convidada-{Guid.NewGuid():N}@teste.com";
        var cadastro = await api.ClienteDeFora().PostAsJsonAsync("/api/v1/cadastro",
            new { nome = "Ana Convidada", login = email, senha = ApiDeTeste.Senha, confirmar = ApiDeTeste.Senha, cria = Caprinos, convite = codigo });
        Assert.Equal(HttpStatusCode.OK, cadastro.StatusCode);

        var lista = (await CorpoAsync(await suporte.GetAsync("/api/v1/suporte/convites"))).GetProperty("data");
        var usado = lista.GetProperty("convites").EnumerateArray().Single(c => c.GetProperty("id").GetInt64() == id);
        Assert.Equal("Usado", usado.GetProperty("situacao").GetString());
        Assert.Equal("Ana Convidada", usado.GetProperty("usadoPor")[0].GetString());
        Assert.False(usado.GetProperty("podeRevogar").GetBoolean());
        Assert.Equal(30, lista.GetProperty("diasPadrao").GetInt32());

        // Revogar: o código para de servir, a trilha registra, revogar de novo não muda nada
        var outro = (await CorpoAsync(await suporte.PostAsJsonAsync("/api/v1/suporte/convites",
            new { email = $"zeca-{Guid.NewGuid():N}@teste.com", dias = "7" }))).GetProperty("data");
        var outroId = outro.GetProperty("convite").GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.NotFound, (await suporte.PostAsync("/api/v1/suporte/convites/999999999/revogar", null)).StatusCode);
        Assert.Equal("Convite revogado.", (await CorpoAsync(await suporte.PostAsync($"/api/v1/suporte/convites/{outroId}/revogar", null)))
            .GetProperty("data").GetProperty("titulo").GetString());
        Assert.True((await CorpoAsync(await suporte.PostAsync($"/api/v1/suporte/convites/{outroId}/revogar", null)))
            .GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var conferir = await api.ClienteDeFora().PostAsJsonAsync("/api/v1/cadastro/convite", new { codigo = outro.GetProperty("codigo").GetString() });
        Assert.Equal(HttpStatusCode.BadRequest, conferir.StatusCode);

        var trilha = (await CorpoAsync(await suporte.GetAsync("/api/v1/suporte/historico"))).GetProperty("data").GetProperty("eventos");
        Assert.Contains(trilha.EnumerateArray(), e => e.GetProperty("descricao").GetString()!.StartsWith($"Gerou um convite (final {codigo[^4..]}) para Seu Zé da Lagoa", StringComparison.Ordinal));
        Assert.Contains(trilha.EnumerateArray(), e => e.GetProperty("descricao").GetString()!.StartsWith("Revogou o convite", StringComparison.Ordinal));
    }

    [FatoComApi]
    public async Task Socorro_SenhaSessoesPerfilEquipe_OProprioSoDesbloqueia()
    {
        var (eu, suporte) = await SuporteAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await suporte.PostAsync($"/api/v1/suporte/usuarios/{eu}/senha", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await suporte.PostAsync($"/api/v1/suporte/usuarios/{eu}/desbloquear", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await suporte.PostAsync($"/api/v1/suporte/usuarios/{Guid.NewGuid()}/desbloquear", null)).StatusCode);

        var (produtor, loginProdutor) = await api.PessoaAsync();
        var cliente = await api.EntrarAsync(loginProdutor);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/v1/auth/eu")).StatusCode);
        Assert.Equal("Sessões encerradas em todos os aparelhos.",
            (await CorpoAsync(await suporte.PostAsync($"/api/v1/suporte/usuarios/{produtor}/encerrar-sessoes", null))).GetProperty("data").GetProperty("titulo").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/v1/auth/eu")).StatusCode);

        var senha = (await CorpoAsync(await suporte.PostAsync($"/api/v1/suporte/usuarios/{produtor}/senha", null))).GetProperty("data").GetProperty("senha").GetString();
        Assert.Equal(HttpStatusCode.OK, (await api.CreateClient().PostAsJsonAsync("/api/v1/auth/entrar", new { login = loginProdutor, senha })).StatusCode);
        Assert.True((await CorpoAsync(await suporte.PutAsJsonAsync($"/api/v1/suporte/usuarios/{produtor}/perfil", new { perfil = "Produtor" })))
            .GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var (dono, _) = await api.PessoaAsync();
        var (fazenda, _, _) = await api.FazendaAsync(dono);
        var tela = (await CorpoAsync(await suporte.GetAsync($"/api/v1/suporte/usuarios/{produtor}"))).GetProperty("data");
        Assert.True(tela.GetProperty("podeEntrarEmEquipe").GetBoolean());
        Assert.Contains(tela.GetProperty("paraEntrar").EnumerateArray(), f => f.GetProperty("id").GetGuid() == fazenda);
        var semPapel = await CorpoAsync(await suporte.PostAsJsonAsync($"/api/v1/suporte/usuarios/{produtor}/equipe", new { fazendaId = fazenda }));
        Assert.True(semPapel.GetProperty("campos").TryGetProperty("papel", out _));
        var entrou = (await CorpoAsync(await suporte.PostAsJsonAsync($"/api/v1/suporte/usuarios/{produtor}/equipe", new { fazendaId = fazenda, papel = "Vaqueiro" })))
            .GetProperty("data");
        Assert.EndsWith("como vaqueiro.", entrou.GetProperty("titulo").GetString(), StringComparison.Ordinal);
        Assert.True((await CorpoAsync(await suporte.PostAsJsonAsync($"/api/v1/suporte/usuarios/{produtor}/equipe", new { fazendaId = fazenda, papel = "Gerente" })))
            .GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        tela = (await CorpoAsync(await suporte.GetAsync($"/api/v1/suporte/usuarios/{produtor}"))).GetProperty("data");
        var vinculo = tela.GetProperty("fazendas").EnumerateArray().Single(f => f.GetProperty("fazendaId").GetGuid() == fazenda).GetProperty("acessoId").GetInt64();
        var gerente = (await CorpoAsync(await suporte.PutAsJsonAsync($"/api/v1/suporte/usuarios/{produtor}/equipe/{vinculo}", new { papel = "Gerente" })))
            .GetProperty("data");
        Assert.Equal("Vê e lança tudo, como o dono, menos a equipe.", gerente.GetProperty("detalhe").GetString());
        // Mudar o papel fecha o vínculo e abre outro: o antigo já não vale
        Assert.Equal(HttpStatusCode.NotFound, (await suporte.DeleteAsync($"/api/v1/suporte/usuarios/{produtor}/equipe/{vinculo}")).StatusCode);
        tela = (await CorpoAsync(await suporte.GetAsync($"/api/v1/suporte/usuarios/{produtor}"))).GetProperty("data");
        vinculo = tela.GetProperty("fazendas").EnumerateArray().Single(f => f.GetProperty("fazendaId").GetGuid() == fazenda).GetProperty("acessoId").GetInt64();
        // O vínculo é de outro acesso: 404
        Assert.Equal(HttpStatusCode.NotFound, (await suporte.DeleteAsync($"/api/v1/suporte/usuarios/{dono}/equipe/{vinculo}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await suporte.DeleteAsync($"/api/v1/suporte/usuarios/{produtor}/equipe/{vinculo}")).StatusCode);

        var (_, loginAdmin) = await api.PessoaAsync(Perfil.Admin);
        var adminId = (await CorpoAsync(await suporte.GetAsync("/api/v1/suporte"))).GetProperty("data").GetProperty("acessos").EnumerateArray()
            .First(a => a.GetProperty("login").GetString() == RegrasUsuario.FormatarLogin(loginAdmin)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await suporte.PostAsJsonAsync($"/api/v1/suporte/usuarios/{adminId}/equipe", new { fazendaId = fazenda, papel = "Gerente" })).StatusCode);

        Assert.Equal("Acesso desativado.",
            (await CorpoAsync(await suporte.PutAsJsonAsync($"/api/v1/suporte/usuarios/{produtor}/ativo", new { ativo = false }))).GetProperty("data").GetProperty("titulo").GetString());
        var trilha = (await CorpoAsync(await suporte.GetAsync("/api/v1/suporte/historico"))).GetProperty("data").GetProperty("eventos");
        Assert.Contains(trilha.EnumerateArray(), e => e.GetProperty("descricao").GetString()!.StartsWith("Desativou o acesso de", StringComparison.Ordinal));
    }
}
