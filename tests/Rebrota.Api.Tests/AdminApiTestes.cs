using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Core.Dados;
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

    private static readonly string[] CamposDaFazenda = ["nome", "municipio", "uf", "donoId"];
    private static readonly string[] CamposDaNota = ["texto", "fonte", "inicio", "fenomeno", "ufs"];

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

        // Um pedido de acesso em análise (como o "Criar meu acesso" nascia antes do convite): aprovado, entra
        var email = $"pedido-{Guid.NewGuid():N}@teste.com";
        await new RepositorioUsuarios(api.Fabrica).CriarPedidoAsync("Produtor Pedindo", email, null, Senhas.GerarHash(ApiDeTeste.Senha), [Criacao.Corte]);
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

    [FatoComApi]
    public async Task Fazenda_TelaDadosAreaEquipeEKmlDoScript()
    {
        var (dono, _) = await api.PessoaAsync();
        var (outro, _) = await api.PessoaAsync();
        var (fazenda, pasto, _) = await api.FazendaAsync(dono);
        var (_, admin) = await AdminAsync();
        var url = $"/api/v1/admin/fazendas/{fazenda}";
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/admin/fazendas/{Guid.NewGuid()}")).StatusCode);

        var tela = (await CorpoAsync(await admin.GetAsync(url))).GetProperty("data");
        Assert.Equal(2, tela.GetProperty("areas").GetArrayLength());
        Assert.Equal(2, tela.GetProperty("mapa").GetProperty("areas").GetArrayLength());
        Assert.Contains(tela.GetProperty("donos").EnumerateArray(), d => d.GetProperty("id").GetGuid() == dono);
        Assert.Contains(tela.GetProperty("paraEquipe").EnumerateArray(), d => d.GetProperty("id").GetGuid() == outro);
        Assert.DoesNotContain(tela.GetProperty("paraEquipe").EnumerateArray(), d => d.GetProperty("id").GetGuid() == dono);
        Assert.Equal($"{url}/zonas.kml", tela.GetProperty("zonas").GetProperty("kml").GetString());

        var vazia = await CorpoAsync(await admin.PutAsJsonAsync(url, new { }));
        foreach (var campo in CamposDaFazenda)
            Assert.True(vazia.GetProperty("campos").TryGetProperty(campo, out _), campo);
        var salva = await admin.PutAsJsonAsync(url, new { nome = "Fazenda Renomeada", municipio = "Jacobina", uf = "BA", donoId = dono, tarefas = "" });
        Assert.Equal("Dados da fazenda salvos.", (await CorpoAsync(salva)).GetProperty("data").GetProperty("titulo").GetString());
        Assert.Equal("Fazenda Renomeada", (await CorpoAsync(await admin.GetAsync(url))).GetProperty("data").GetProperty("nome").GetString());

        var repetida = await CorpoAsync(await admin.PutAsJsonAsync($"{url}/areas/{pasto}", new { nome = "Caatinga", tipo = "Pasto", ativa = true }));
        Assert.True(repetida.GetProperty("campos").TryGetProperty("nome", out _));
        var area = (await CorpoAsync(await admin.PutAsJsonAsync($"{url}/areas/{pasto}",
            new { nome = "Manga do rio", tipo = "Pasto", ativa = false, reservaLegal = false, tarefas = "40" }))).GetProperty("data");
        Assert.Equal("Área \"Manga do rio\" salva.", area.GetProperty("titulo").GetString());
        Assert.StartsWith("Desativada", area.GetProperty("detalhe").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"{url}/areas/{Guid.NewGuid()}", new { nome = "X y", tipo = "Pasto" })).StatusCode);

        var membro = new { usuarioId = outro, papel = "Gerente" };
        var entrou = (await CorpoAsync(await admin.PostAsJsonAsync($"{url}/equipe", membro))).GetProperty("data");
        Assert.EndsWith("está na equipe como gerente.", entrou.GetProperty("titulo").GetString(), StringComparison.Ordinal);
        Assert.True((await CorpoAsync(await admin.PostAsJsonAsync($"{url}/equipe", membro))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var semDono = await CorpoAsync(await admin.PostAsJsonAsync($"{url}/equipe", new { usuarioId = dono, papel = "Vaqueiro" }));
        Assert.True(semDono.GetProperty("campos").TryGetProperty("usuarioId", out _));
        tela = (await CorpoAsync(await admin.GetAsync(url))).GetProperty("data");
        var id = tela.GetProperty("membros").EnumerateArray().Single(m => m.GetProperty("usuarioId").GetGuid() == outro).GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"{url}/equipe/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"{url}/equipe/{id}")).StatusCode);

        // Cadastrada pela área técnica: não há o que conferir
        Assert.True((await CorpoAsync(await admin.PostAsync($"{url}/conferir", null))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"{url}/divisoes/{Guid.NewGuid()}/aprovar", null)).StatusCode);

        var kml = await admin.GetAsync($"{url}/zonas.kml");
        Assert.Equal(HttpStatusCode.OK, kml.StatusCode);
        Assert.Equal("application/vnd.google-earth.kml+xml", kml.Content.Headers.ContentType?.MediaType);
        // O KML do script não volta como desenho da fazenda
        var deVolta = await CorpoAsync(await EnviarKmlAsync(admin, url, await kml.Content.ReadAsByteArrayAsync()));
        Assert.StartsWith("Este é o KML das áreas para o script", deVolta.GetProperty("campos").GetProperty("arquivo").GetString(), StringComparison.Ordinal);
    }

    [FatoComApi]
    public async Task Kml_SemArquivoInvalidoEImportado()
    {
        var (dono, _) = await api.PessoaAsync();
        var (_, admin) = await AdminAsync();
        var nova = (await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/fazendas",
            new { nome = "Sítio do KML", municipio = "Jacobina", uf = "BA", donoId = dono }))).GetProperty("data");
        var url = $"/api/v1/admin/fazendas/{nova.GetProperty("id").GetString()}";

        using (var semArquivo = new MultipartFormDataContent { { new StringContent("x"), "outro" } })
        {
            var corpo = await CorpoAsync(await admin.PostAsync($"{url}/kml", semArquivo));
            Assert.Equal("Escolha o arquivo KML.", corpo.GetProperty("campos").GetProperty("arquivo").GetString());
        }
        var invalido = await CorpoAsync(await EnviarKmlAsync(admin, url, "isto não é xml"u8.ToArray()));
        Assert.Equal("O arquivo não é um KML válido.", invalido.GetProperty("campos").GetProperty("arquivo").GetString());

        // Um canto só desta execução, longe das fazendas dos outros testes
        var x = -44.0 - Random.Shared.Next(0, 5000) * 0.002;
        string Anel(double x1, double x2) => FormattableString.Invariant($"{x1},-10.01 {x2},-10.01 {x2},-10 {x1},-10 {x1},-10.01");
        var desenho = $"""
            <kml xmlns="http://www.opengis.net/kml/2.2"><Document>
              <Placemark><name>Contorno</name><Polygon><outerBoundaryIs><LinearRing><coordinates>{Anel(x, x + 0.01)}</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>
              <Placemark><name>Pasto da frente</name><Polygon><outerBoundaryIs><LinearRing><coordinates>{Anel(x, x + 0.005)}</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>
            </Document></kml>
            """;
        var importado = await EnviarKmlAsync(admin, url, System.Text.Encoding.UTF8.GetBytes(desenho));
        Assert.Equal(HttpStatusCode.OK, importado.StatusCode);
        var aviso = (await CorpoAsync(importado)).GetProperty("data");
        Assert.StartsWith("KML importado: fazenda com ", aviso.GetProperty("titulo").GetString(), StringComparison.Ordinal);
        Assert.Contains("Pasto da frente", aviso.GetProperty("detalhe").GetString(), StringComparison.Ordinal);
        var tela = (await CorpoAsync(await admin.GetAsync(url))).GetProperty("data");
        Assert.True(tela.GetProperty("temDesenho").GetBoolean());
        Assert.Contains(tela.GetProperty("areas").EnumerateArray(), a => a.GetProperty("nome").GetString() == "Pasto da frente");
    }

    [FatoComApi]
    public async Task Resultado_ArquivoEstranhoSoChuvaECenasDaArea()
    {
        var (dono, _) = await api.PessoaAsync();
        var (fazenda, _, _) = await api.FazendaAsync(dono);
        var (_, admin) = await AdminAsync();
        var url = $"/api/v1/admin/fazendas/{fazenda}/resultado";

        var estranho = await CorpoAsync(await EnviarAsync(admin, url, ("notas.csv", "a,b\n1,2\n")));
        Assert.StartsWith("\"notas.csv\" não é um arquivo do script", estranho.GetProperty("campos").GetProperty("arquivos").GetString(), StringComparison.Ordinal);
        var vazio = await CorpoAsync(await EnviarAsync(admin, url));
        Assert.Equal("Escolha o arquivo serie_cenas.csv da pasta resultado/.", vazio.GetProperty("campos").GetProperty("arquivos").GetString());

        var chuva = await CorpoAsync(await EnviarAsync(admin, url, ("serie_chuva.csv", "data,mm,fonte\n2026-11-01,12.5,chirps_v3_sat\n2026-11-02,0,chirps_v3_sat\n")));
        Assert.Equal("Arquivos importados.", chuva.GetProperty("data").GetProperty("titulo").GetString());
        Assert.StartsWith("Chuva: 2 dias de chuva", chuva.GetProperty("data").GetProperty("detalhe").GetString(), StringComparison.Ordinal);

        const string Cabecalho = "data,item,nuvem_cena_pct,zona,pixels_zona,pixels_validos_pct,ndvi,ndti,ndvi_p25,ndvi_p75\n";
        var outraZona = await CorpoAsync(await EnviarAsync(admin, url, ("serie_cenas.csv", Cabecalho + "2026-11-03,S2A_X_20261103_0_L2A,5,curral,100,95,0.5,0.1,0.4,0.6\n")));
        Assert.StartsWith("Nenhuma linha do arquivo corresponde", outraZona.GetProperty("campos").GetProperty("arquivos").GetString(), StringComparison.Ordinal);
        var cenas = Cabecalho + "2026-11-03,S2A_X_20261103_0_L2A,5,manga_de_baixo,100,95,0.5,0.1,0.4,0.6\n";
        var importado = await EnviarAsync(admin, url, ("serie_cenas.csv", cenas));
        Assert.Equal(HttpStatusCode.OK, importado.StatusCode);
        Assert.Equal("Resultado do script importado.", (await CorpoAsync(importado)).GetProperty("data").GetProperty("titulo").GetString());
        // O mesmo arquivo de novo não duplica nada
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(admin, url, ("serie_cenas.csv", cenas))).StatusCode);

        var tela = (await CorpoAsync(await admin.GetAsync($"/api/v1/admin/fazendas/{fazenda}"))).GetProperty("data");
        Assert.Equal(2, tela.GetProperty("chuva").GetProperty("dias").GetInt32());
    }

    [FatoComApi]
    public async Task Gado_SoSuporte_TabelaECsv()
    {
        var (_, admin) = await AdminAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1/admin/gado")).StatusCode);
        var (_, login) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var suporte = await api.EntrarAsync(login);

        var tela = (await CorpoAsync(await suporte.GetAsync("/api/v1/admin/gado?tabela=pesagens"))).GetProperty("data");
        Assert.Equal("pesagens", tela.GetProperty("tabela").GetString());
        Assert.Contains("peso_medio_kg", tela.GetProperty("colunas").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal(4, tela.GetProperty("abas").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await suporte.GetAsync("/api/v1/admin/gado?tabela=senhas")).StatusCode);

        var csv = await suporte.GetAsync("/api/v1/admin/gado/csv?tabela=lotes");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        var bytes = await csv.Content.ReadAsByteArrayAsync();
        Assert.Equal(0xEF, bytes[0]);
        Assert.StartsWith("fazenda;lote;", System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), StringComparison.Ordinal);
    }

    [FatoComApi]
    public async Task Alimentos_CatalogoECorrecao_EAreaComOsNumeros()
    {
        var (_, admin) = await AdminAsync();
        var catalogo = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/alimentos"))).GetProperty("data").GetProperty("catalogo");
        var item = catalogo.EnumerateArray().First();
        var codigo = item.GetProperty("codigo").GetString();

        var vazio = await CorpoAsync(await admin.PutAsJsonAsync($"/api/v1/admin/alimentos/{codigo}", new { fonte = "x" }));
        Assert.True(vazio.GetProperty("campos").TryGetProperty("fonte", out _));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync("/api/v1/admin/alimentos/nao-existe", new { })).StatusCode);
        // Corrigido com os mesmos números: o catálogo dos outros testes não muda
        string? T(string campo) => item.GetProperty(campo).GetString();
        var corrigido = await admin.PutAsJsonAsync($"/api/v1/admin/alimentos/{codigo}", new
        {
            nome = T("nome"), classe = T("classe"), naoUsual = item.GetProperty("naoUsual").GetBoolean(), ms = T("ms"), pb = T("pb"), ndt = T("ndt"),
            fdn = T("fdn"), ee = T("ee"), fonte = T("fonte"), aValidar = item.GetProperty("aValidar").GetBoolean(),
        });
        Assert.Equal(HttpStatusCode.OK, corrigido.StatusCode);
        Assert.Equal($"{T("nome")} corrigido no catálogo.", (await CorpoAsync(corrigido)).GetProperty("data").GetProperty("titulo").GetString());

        var (dono, _) = await api.PessoaAsync();
        var (fazenda, pasto, _) = await api.FazendaAsync(dono);
        var area = (await CorpoAsync(await admin.GetAsync($"/api/v1/admin/areas/{pasto}"))).GetProperty("data");
        Assert.Equal("Manga de baixo", area.GetProperty("nome").GetString());
        Assert.Equal($"/admin/fazendas/{fazenda}", area.GetProperty("linkFazenda").GetString());
        Assert.Equal(0, area.GetProperty("total").GetInt32());
        Assert.StartsWith("Verdejou = o NDVI subiu 0.05", area.GetProperty("regraDaChuva").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/admin/areas/{Guid.NewGuid()}")).StatusCode);
    }

    [FatoComApi]
    public async Task Parametros_ConfinamentoEPasto_MudarComMotivoFicaNoHistorico()
    {
        var (_, admin) = await AdminAsync();
        var confinamento = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/confinamento"))).GetProperty("data").GetProperty("parametros");
        var p = confinamento.EnumerateArray().First();
        var chave = p.GetProperty("chave").GetString();
        var semMotivo = await CorpoAsync(await admin.PutAsJsonAsync($"/api/v1/admin/confinamento/{chave}", new { valor = "abc" }));
        Assert.True(semMotivo.GetProperty("campos").TryGetProperty("valor", out _));
        Assert.True(semMotivo.GetProperty("campos").TryGetProperty("motivo", out _));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync("/api/v1/admin/confinamento/nao_existe", new { })).StatusCode);
        // O mesmo valor que já vale: as contas dos outros testes não mudam
        var valor = p.GetProperty("valor").GetString();
        var mudou = (await CorpoAsync(await admin.PutAsJsonAsync($"/api/v1/admin/confinamento/{chave}", new { valor, motivo = "Conferido no teste" })))
            .GetProperty("data");
        Assert.StartsWith($"{p.GetProperty("nome").GetString()}: agora {valor}", mudou.GetProperty("titulo").GetString(), StringComparison.Ordinal);
        confinamento = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/confinamento"))).GetProperty("data").GetProperty("parametros");
        Assert.Contains(confinamento.EnumerateArray().Single(x => x.GetProperty("chave").GetString() == chave).GetProperty("historico").EnumerateArray(),
            h => h.GetProperty("motivo").GetString() == "Conferido no teste");

        var pasto = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/pasto"))).GetProperty("data");
        Assert.NotEmpty(pasto.GetProperty("kgPorUa").GetString()!);
        var q = pasto.GetProperty("parametros").EnumerateArray().First();
        var chavePasto = q.GetProperty("chave").GetString();
        var fonteCurta = await CorpoAsync(await admin.PutAsJsonAsync($"/api/v1/admin/pasto/{chavePasto}", new { valor = q.GetProperty("valor").GetString(), motivo = "Teste", fonte = "x" }));
        Assert.True(fonteCurta.GetProperty("campos").TryGetProperty("fonte", out _));
        var fonte = q.GetProperty("fonte").GetString() is { } f && f != "Fonte a preencher" ? f : null;
        var pastoMudou = await admin.PutAsJsonAsync($"/api/v1/admin/pasto/{chavePasto}",
            new { valor = q.GetProperty("valor").GetString(), motivo = "Conferido no teste", fonte, provisorio = q.GetProperty("aConferir").GetBoolean() });
        Assert.Equal(HttpStatusCode.OK, pastoMudou.StatusCode);
    }

    [FatoComApi]
    public async Task Protocolos_CadastrarCorrigirNomeRepetido_EClimaCriarEncerrarApagar()
    {
        var (_, admin) = await AdminAsync();
        var nome = $"Modelo de teste {Guid.NewGuid():N}"[..30];
        var semNada = await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/protocolos", new { nome }));
        Assert.True(semNada.GetProperty("campos").TryGetProperty("fase", out _));
        Assert.True(semNada.GetProperty("campos").TryGetProperty("comoDar", out _));
        var modelo = new
        {
            nome, fase = "outra", para = new[] { "corte" }, comoDar = "À vontade no cocho, no pasto.", fonte = "Embrapa Semiárido, 2020",
            aValidar = true, publicado = false, ordem = "100", semanas = new[] { new { min = "0,5", max = (string?)"1" }, new { min = "1", max = (string?)null } },
        };
        var criado = (await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/protocolos", modelo))).GetProperty("data");
        Assert.Equal($"Modelo cadastrado: {nome}.", criado.GetProperty("titulo").GetString());
        Assert.Equal("Não publicado: o produtor ainda não vê.", criado.GetProperty("detalhe").GetString());
        var repetido = await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/protocolos", modelo));
        Assert.True(repetido.GetProperty("campos").TryGetProperty("nome", out _));

        var catalogo = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/protocolos"))).GetProperty("data").GetProperty("catalogo");
        var meu = catalogo.EnumerateArray().Single(m => m.GetProperty("nome").GetString() == nome);
        Assert.Equal(2, meu.GetProperty("semanas").GetArrayLength());
        var id = meu.GetProperty("id").GetInt64();
        var orientacao = (await CorpoAsync(await admin.PutAsJsonAsync($"/api/v1/admin/protocolos/{id}", modelo with { semanas = [] }))).GetProperty("data");
        Assert.Equal($"Orientação corrigido: {nome}.", orientacao.GetProperty("titulo").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync("/api/v1/admin/protocolos/999999999", modelo)).StatusCode);

        var clima = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/clima"))).GetProperty("data");
        Assert.Contains(clima.GetProperty("fenomenos").EnumerateArray(), f => f.GetProperty("codigo").GetString() == "ElNino");
        var invalida = await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/clima", new { texto = "curta", ufs = "Bahia" }));
        foreach (var campo in CamposDaNota)
            Assert.True(invalida.GetProperty("campos").TryGetProperty(campo, out _), campo);
        // Num ano que já passou, para não aparecer no painel dos outros testes
        var nota = new { fenomeno = "LaNina", texto = "La Niña fraca até o fim do verão.", fonte = "NOAA, boletim de teste", inicio = "2001-01-01", fim = "2001-03-31", ufs = "ba, pe" };
        Assert.Equal("Nota do clima criada.", (await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/clima", nota))).GetProperty("data").GetProperty("titulo").GetString());
        var notas = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/clima"))).GetProperty("data").GetProperty("notas");
        var criada = notas.EnumerateArray().Last(n => n.GetProperty("fonte").GetString() == "NOAA, boletim de teste");
        Assert.Equal("BA,PE", string.Join(",", criada.GetProperty("ufs").EnumerateArray().Select(u => u.GetString())));
        Assert.False(criada.GetProperty("valeHoje").GetBoolean());
        var notaId = criada.GetProperty("id").GetInt64();
        Assert.Equal("Nota do clima atualizada.",
            (await CorpoAsync(await admin.PutAsJsonAsync($"/api/v1/admin/clima/{notaId}", nota with { ufs = "" }))).GetProperty("data").GetProperty("titulo").GetString());
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/admin/clima/{notaId}/encerrar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/v1/admin/clima/{notaId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/v1/admin/clima/{notaId}")).StatusCode);
    }

    [FatoComApi]
    public async Task Cotacoes_LancarPontoExcluir_BuscaDesconhecida_ELancarODia()
    {
        var (_, admin) = await AdminAsync();
        // Uma praça só deste teste, em Roraima e há um ano: fora das contas das fazendas dos outros testes
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var praca = $"Praça Teste {sufixo}";
        var data = DateTime.Today.AddYears(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var tela = (await CorpoAsync(await admin.GetAsync($"/api/v1/admin/cotacoes?praca={Uri.EscapeDataString(praca)}&uf=rr"))).GetProperty("data");
        var sugestao = tela.GetProperty("sugestao");
        Assert.True(sugestao.GetProperty("pracaPedida").GetBoolean());
        Assert.Equal("RR", sugestao.GetProperty("uf").GetString());
        Assert.Equal("Agrolink", sugestao.GetProperty("fonte").GetString());
        Assert.Equal(3, tela.GetProperty("fontes").GetArrayLength());

        var invalida = await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/cotacoes", new { categoria = "BoiGordo", unidade = "Arroba", preco = "muito" }));
        Assert.True(invalida.GetProperty("campos").TryGetProperty("preco", out _));
        Assert.True(invalida.GetProperty("campos").TryGetProperty("praca", out _));
        var cotacao = new { categoria = "BoiGordo", unidade = "Arroba", praca, uf = "RR", data, preco = "410", fonte = "Agrolink", envio = Guid.NewGuid() };
        Assert.Equal("Cotação lançada.", (await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/cotacoes", cotacao))).GetProperty("data").GetProperty("titulo").GetString());
        Assert.True((await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/cotacoes", cotacao))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        tela = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/cotacoes"))).GetProperty("data");
        var chave = tela.GetProperty("pracas").EnumerateArray().Single(p => p.GetProperty("praca").GetString() == praca).GetProperty("chave").GetString();
        var semPraca = await CorpoAsync(await admin.PutAsJsonAsync("/api/v1/admin/cotacoes/pracas/ponto", new { praca = "XX|nada", ponto = "-2.8, -60.7" }));
        Assert.True(semPraca.GetProperty("campos").TryGetProperty("praca", out _));
        var ponto = await admin.PutAsJsonAsync("/api/v1/admin/cotacoes/pracas/ponto", new { praca = chave, ponto = "-2.8, -60.7" });
        Assert.Equal($"Ponto de {praca} gravado.", (await CorpoAsync(ponto)).GetProperty("data").GetProperty("titulo").GetString());

        var lancada = tela.GetProperty("historico").EnumerateArray().First(c => c.GetProperty("praca").GetString() == praca);
        Assert.True(lancada.GetProperty("podeExcluir").GetBoolean());
        Assert.Equal("R$ 410,00", lancada.GetProperty("preco").GetString());
        var id = lancada.GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/v1/admin/cotacoes/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/v1/admin/cotacoes/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/v1/admin/cotacoes/buscas/outra", null)).StatusCode);

        var dia = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/cotacoes/dia"))).GetProperty("data");
        Assert.Equal("BoiGordo", dia.GetProperty("categoria").GetString());
        var outra = dia.GetProperty("linhas").EnumerateArray().Last();
        Assert.Equal(JsonValueKind.Null, outra.GetProperty("praca").ValueKind);
        var doDia = $"Praça Dia {sufixo}";
        var semEnvio = await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/cotacoes/dia", new { data, fonte = "Agrolink" }));
        Assert.True(semEnvio.GetProperty("campos").TryGetProperty("envio", out _));
        var pedido = new { categoria = "BoiGordo", data, fonte = "Agrolink", envio = Guid.NewGuid(), linhas = new[] { new { praca = doDia, uf = "RR", preco = "300", lancar = true } } };
        var gravado = (await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/cotacoes/dia", pedido))).GetProperty("data");
        Assert.Equal("1 cotação lançada.", gravado.GetProperty("titulo").GetString());
        Assert.True((await CorpoAsync(await admin.PostAsJsonAsync("/api/v1/admin/cotacoes/dia", pedido))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        tela = (await CorpoAsync(await admin.GetAsync("/api/v1/admin/cotacoes"))).GetProperty("data");
        var doDiaId = tela.GetProperty("historico").EnumerateArray().First(c => c.GetProperty("praca").GetString() == doDia).GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/v1/admin/cotacoes/{doDiaId}")).StatusCode);
    }

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient cliente, string url, params (string Nome, string Conteudo)[] arquivos)
    {
        using var formulario = new MultipartFormDataContent { { new StringContent("1"), "marcador" } };
        foreach (var (nome, conteudo) in arquivos)
            formulario.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(conteudo)), "arquivos", nome);
        return await cliente.PostAsync(url, formulario);
    }

    private static async Task<HttpResponseMessage> EnviarKmlAsync(HttpClient cliente, string url, byte[] conteudo)
    {
        using var formulario = new MultipartFormDataContent { { new ByteArrayContent(conteudo), "arquivo", "fazenda.kml" } };
        return await cliente.PostAsync($"{url}/kml", formulario);
    }
}
