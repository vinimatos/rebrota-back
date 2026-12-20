using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// Confinamento: o curral (cadastrar, corrigir com a versão, excluir), os números da fazenda, os alimentos com os preços,
/// a dieta e a engorda (planejar, corrigir, comparar, começar, a entrada do lote e o trato do dia).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ConfinamentoApiTestes(ApiDeTeste api)
{
    private static readonly string[] SoRecepcao = ["Recepcao"];
    private static readonly string[] RecepcaoEPesagem = ["Recepcao", "Pesagem"];

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Curral_CadastrarCorrigirComAVersaoEExcluir()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/confinamento";

        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Contains(tela.GetProperty("currais").EnumerateArray(), x => x.GetProperty("curral").GetProperty("nome").GetString() == "Curral da sede");
        Assert.True(tela.GetProperty("mostraNumeros").GetBoolean());

        var novo = (await CorpoAsync(await cliente.GetAsync($"{rota}/currais/novo"))).GetProperty("data");
        Assert.Contains(novo.GetProperty("fontes").EnumerateArray(), f => f.GetProperty("valor").GetString() == $"r:{c.Represa}");
        var errado = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/currais", new { nome = "Curral da sede" }));
        Assert.True(errado.GetProperty("campos").TryGetProperty("nome", out _), errado.ToString());

        var criou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/currais",
            new { nome = "Curral novo", comprimento = "30", largura = "12,5", cocho = "20", agua = $"r:{c.Represa}", envio = Guid.NewGuid() }));
        Assert.True(criou.GetProperty("success").GetBoolean(), criou.ToString());
        var id = criou.GetProperty("data").GetProperty("id").GetString();
        var ficha = (await CorpoAsync(await cliente.GetAsync($"{rota}/currais/{id}"))).GetProperty("data");
        Assert.Equal("12,5", ficha.GetProperty("largura").GetString());
        var versao = ficha.GetProperty("versao").GetDateTimeOffset();

        var corrigido = new { nome = "Curral novo", comprimento = "30", largura = "15", cocho = "20", agua = $"r:{c.Represa}", versao };
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/currais/{id}", corrigido)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync($"{rota}/currais/{id}", corrigido)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/currais/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{rota}/currais/{id}")).StatusCode);
    }

    [FatoComApi]
    public async Task Numeros_MudarNaFazendaEVoltarAoDoSistema_VaqueiroNaoAbre()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/confinamento/numeros";
        var parametro = CatalogoParametros.Todos[0];

        var aberto = (await CorpoAsync(await cliente.GetAsync($"{rota}?editar={parametro.Chave}"))).GetProperty("data").GetProperty("editando");
        Assert.Equal(parametro.Chave, aberto.GetProperty("numero").GetProperty("parametro").GetProperty("chave").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{rota}?editar=nao_existe")).StatusCode);

        var semMotivo = await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/{parametro.Chave}", new { valor = CatalogoParametros.Formatar(parametro.Minimo) }));
        Assert.True(semMotivo.GetProperty("campos").TryGetProperty("motivo", out _), semMotivo.ToString());
        var mudou = await cliente.PutAsJsonAsync($"{rota}/{parametro.Chave}", new { valor = CatalogoParametros.Formatar(parametro.Minimo), motivo = "Medido na fazenda" });
        Assert.Equal(HttpStatusCode.OK, mudou.StatusCode);
        var numero = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("grupos").EnumerateArray()
            .SelectMany(g => g.GetProperty("numeros").EnumerateArray()).Single(n => n.GetProperty("parametro").GetProperty("chave").GetString() == parametro.Chave);
        Assert.True(numero.GetProperty("daFazenda").GetBoolean());
        Assert.Equal(parametro.Minimo, numero.GetProperty("valor").GetDecimal());

        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/{parametro.Chave}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.DeleteAsync($"{rota}/{parametro.Chave}")).StatusCode);

        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var doVaqueiro = await api.EntrarAsync(login);
        Assert.Equal(HttpStatusCode.NotFound, (await doVaqueiro.GetAsync(rota)).StatusCode);
        Assert.False((await CorpoAsync(await doVaqueiro.GetAsync($"/api/v1/fazendas/{c.Fazenda}/confinamento"))).GetProperty("data")
            .GetProperty("mostraNumeros").GetBoolean());
    }

    [FatoComApi]
    public async Task Alimentos_CatalogoCadastroPrecoEDieta()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/confinamento";

        var lista = (await CorpoAsync(await cliente.GetAsync($"{rota}/alimentos"))).GetProperty("data");
        var milho = lista.GetProperty("alimentos").EnumerateArray().Single(a => a.GetProperty("alimento").GetProperty("ingrediente").GetProperty("id").GetInt64() == c.Alimento);
        Assert.Contains("R$ 1,20", milho.GetProperty("preco").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain(lista.GetProperty("paraAdicionar").EnumerateArray(), x => x.GetProperty("codigo").GetString() == "milho_moido");
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/alimentos/catalogo", new { codigo = "milho_moido" })))
            .GetProperty("campos").TryGetProperty("codigo", out _));
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/alimentos/catalogo", new { codigo = "palma", envio = Guid.NewGuid() })))
            .GetProperty("success").GetBoolean());

        var errado = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/alimentos", new { nome = "Farelo" }));
        Assert.True(errado.GetProperty("campos").TryGetProperty("classe", out _), errado.ToString());
        var farelo = new { nome = "Farelo de soja", classe = "Concentrado", ms = "88", pb = "45", ndt = "80", fdn = "15", ee = "2", envio = Guid.NewGuid() };
        var criou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/alimentos", farelo));
        Assert.True(criou.GetProperty("success").GetBoolean(), criou.ToString());
        var id = criou.GetProperty("data").GetProperty("id").GetString();
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/alimentos", farelo))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var ficha = (await CorpoAsync(await cliente.GetAsync($"{rota}/alimentos/{id}"))).GetProperty("data");
        Assert.Equal("88", ficha.GetProperty("ms").GetString());
        var versao = ficha.GetProperty("versao").GetDateTimeOffset();
        var corrigido = new { nome = "Farelo de soja", classe = "Concentrado", ms = "89", pb = "46", ndt = "80", fdn = "15", ee = "2", versao };
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/alimentos/{id}", corrigido)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync($"{rota}/alimentos/{id}", corrigido)).StatusCode);

        var precoErrado = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/alimentos/{id}/precos", new { precoKg = "0" }));
        Assert.True(precoErrado.GetProperty("campos").TryGetProperty("precoKg", out _), precoErrado.ToString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync($"{rota}/alimentos/{id}/precos", new { precoKg = "2,10", data = c.Hoje, envio = Guid.NewGuid() })).StatusCode);
        var preco = Assert.Single((await CorpoAsync(await cliente.GetAsync($"{rota}/alimentos/{id}"))).GetProperty("data").GetProperty("precos").EnumerateArray());
        Assert.Equal("R$ 2,10", preco.GetProperty("precoTexto").GetString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/alimentos/{id}/precos/{preco.GetProperty("preco").GetProperty("id").GetInt64()}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/alimentos/{id}")).StatusCode);
        Assert.True((await CorpoAsync(await cliente.GetAsync($"{rota}/alimentos/{id}"))).GetProperty("data").GetProperty("soConsulta").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync($"{rota}/alimentos/{id}", corrigido)).StatusCode);

        var semConta = (await CorpoAsync(await cliente.GetAsync($"{rota}/dieta"))).GetProperty("data");
        Assert.Equal(JsonValueKind.Null, semConta.GetProperty("resultado").ValueKind);
        var dieta = (await CorpoAsync(await cliente.GetAsync($"{rota}/dieta?peso=380&cabecas=10&p{c.Alimento}=100"))).GetProperty("data");
        Assert.Equal(100, dieta.GetProperty("resultado").GetProperty("somaPct").GetDecimal());
        Assert.False(string.IsNullOrEmpty(dieta.GetProperty("noCocho").GetProperty("porCabeca").GetString()));
        var dietaErrada = await CorpoAsync(await cliente.GetAsync($"{rota}/dieta?peso=x&cabecas=10&p{c.Alimento}=muito"));
        Assert.True(dietaErrada.GetProperty("campos").TryGetProperty($"p{c.Alimento}", out _), dietaErrada.ToString());
    }

    [FatoComApi]
    public async Task Engorda_PlanejarCorrigirComAVersaoCompararEExcluir()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/confinamento";
        // A dieta-exemplo do documento: palma, silagem, milho, caroço, ureia e mineral
        var exemplo = new Dictionary<string, string>
            { ["palma"] = "30", ["silagem_sorgo"] = "25", ["milho_moido"] = "30", ["caroco_algodao"] = "12", ["ureia"] = "1", ["mineral"] = "2" };
        foreach (var codigo in exemplo.Keys.Where(k => k != "milho_moido"))
            Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync($"{rota}/alimentos/catalogo", new { codigo, envio = Guid.NewGuid() })).StatusCode);

        var nova = (await CorpoAsync(await cliente.GetAsync($"{rota}/engordas/nova"))).GetProperty("data");
        Assert.Equal("peso", nova.GetProperty("objetivo").GetString());
        Assert.Contains(nova.GetProperty("lotes").EnumerateArray(), l => l.GetProperty("id").GetGuid() == c.Lote);
        var partes = nova.GetProperty("alimentos").EnumerateArray().ToDictionary(
            a => a.GetProperty("alimento").GetProperty("ingrediente").GetProperty("id").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture),
            a => exemplo.GetValueOrDefault(a.GetProperty("alimento").GetProperty("ingrediente").GetProperty("codigo").GetString() ?? ""));

        var semSoma = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/engordas", new { nome = "Seca", partes = new Dictionary<string, string> { [c.Alimento.ToString(System.Globalization.CultureInfo.InvariantCulture)] = "50" } }));
        Assert.False(semSoma.GetProperty("success").GetBoolean(), semSoma.ToString());
        Assert.True(semSoma.GetProperty("campos").TryGetProperty("pesoEntrada", out _), semSoma.ToString());

        var engorda = new
        {
            nome = "Bois da seca", modalidade = "Terminacao", categoria = "BoiGordo", lote = c.Lote, curral = c.Curral, dataEntrada = c.Hoje,
            gmd = "1,3", objetivo = "peso", pesoAlvo = "450", partes, envio = Guid.NewGuid(),
        };
        var criou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/engordas", engorda));
        Assert.True(criou.GetProperty("success").GetBoolean(), criou.ToString());
        var id = criou.GetProperty("data").GetProperty("id").GetString();
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/engordas", engorda))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var form = (await CorpoAsync(await cliente.GetAsync($"{rota}/engordas/{id}/editar"))).GetProperty("data");
        Assert.Equal("30", form.GetProperty("cabecas").GetString());
        Assert.Equal("305", form.GetProperty("pesoEntrada").GetString());
        var corrigida = engorda with { nome = "Bois da seca 2" };
        var comVersao = new
        {
            corrigida.nome, corrigida.modalidade, corrigida.categoria, corrigida.lote, corrigida.curral, corrigida.dataEntrada, corrigida.gmd,
            corrigida.objetivo, corrigida.pesoAlvo, corrigida.partes, versao = form.GetProperty("versao").GetDateTimeOffset(),
        };
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/engordas/{id}", comVersao)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync($"{rota}/engordas/{id}", comVersao)).StatusCode);

        var plano = (await CorpoAsync(await cliente.GetAsync($"{rota}/engordas/{id}"))).GetProperty("data");
        Assert.Equal("Bois da seca 2", plano.GetProperty("ciclo").GetProperty("dados").GetProperty("nome").GetString());
        Assert.NotEmpty(plano.GetProperty("resumo").EnumerateArray());
        Assert.True(plano.GetProperty("fases").GetArrayLength() > 1);
        Assert.Equal($"/fazenda/{c.Fazenda}/confinamento/comecar/{id}", plano.GetProperty("links").GetProperty("comecar").GetString());
        var oferta = new { precoArroba = "310", data = c.Hoje, envio = Guid.NewGuid() };
        var preco = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/engordas/{id}/preco", oferta));
        Assert.False(preco.GetProperty("data").GetProperty("jaRegistrado").GetBoolean(), preco.ToString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/engordas/{id}/preco", oferta))).GetProperty("data").GetProperty("jaRegistrado")
            .GetBoolean());

        var comparar = (await CorpoAsync(await cliente.GetAsync($"{rota}/engordas/{id}/comparar?lote="))).GetProperty("data");
        Assert.Equal(JsonValueKind.Null, comparar.GetProperty("escolhido").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/engordas/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{rota}/engordas/{id}")).StatusCode);
    }

    [FatoComApi]
    public async Task Engorda_ComecarEOTratoDoDia_OVaqueiroLancaMasNaoVeOPlano()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/confinamento/engordas/{c.Engorda}";
        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var doVaqueiro = await api.EntrarAsync(login);

        var antes = (await CorpoAsync(await cliente.GetAsync($"{rota}/hoje"))).GetProperty("data");
        Assert.NotNull(antes.GetProperty("semTrato").GetString());
        Assert.Equal(JsonValueKind.Null, antes.GetProperty("trato").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync($"{rota}/entrada", new { feito = SoRecepcao })).StatusCode);

        var comecar = (await CorpoAsync(await cliente.GetAsync($"{rota}/comecar"))).GetProperty("data");
        Assert.Equal(c.Lote, comecar.GetProperty("lote").GetGuid());
        var depois = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/comecar", new { lote = c.Lote, curral = c.Curral, data = c.Hoje.AddDays(1), pesoEntrada = "280" }));
        Assert.True(depois.GetProperty("campos").TryGetProperty("data", out _), depois.ToString());
        var comecou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/comecar",
            new { lote = c.Lote, curral = c.Curral, data = c.Hoje, pesoEntrada = "280", entrada = SoRecepcao }));
        Assert.True(comecou.GetProperty("success").GetBoolean(), comecou.ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.GetAsync($"{rota}/comecar")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.GetAsync($"{rota}/editar")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/entrada", new { feito = RecepcaoEPesagem })).StatusCode);

        var hoje = (await CorpoAsync(await doVaqueiro.GetAsync($"{rota}/hoje"))).GetProperty("data").GetProperty("trato");
        Assert.Equal(10, hoje.GetProperty("sugestoes").EnumerateObject().Count());
        Assert.NotEmpty(hoje.GetProperty("frasesBase").EnumerateArray());
        // "Dia 1 da engorda, etapa ...": entrou hoje, na primeira etapa da dieta
        Assert.Equal(1, hoje.GetProperty("diaDoCiclo").GetInt32());
        Assert.False(string.IsNullOrEmpty(hoje.GetProperty("etapa").GetString()));
        var envio = hoje.GetProperty("envio").GetGuid();
        var semLeitura = await CorpoAsync(await doVaqueiro.PostAsJsonAsync($"{rota}/tratos", new { data = c.Hoje }));
        Assert.True(semLeitura.GetProperty("campos").TryGetProperty("cocho", out _), semLeitura.ToString());
        var trato = new { data = c.Hoje, cocho = 1, fezes = 3, doentes = "0", bebedouro = true, envio };
        Assert.Equal(HttpStatusCode.OK, (await doVaqueiro.PostAsJsonAsync($"{rota}/tratos", trato)).StatusCode);
        Assert.True((await CorpoAsync(await doVaqueiro.PostAsJsonAsync($"{rota}/tratos", trato))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var lancado = (await CorpoAsync(await cliente.GetAsync($"{rota}/hoje"))).GetProperty("data").GetProperty("trato");
        Assert.Equal(1, lancado.GetProperty("cocho").GetInt32());
        Assert.Single(lancado.GetProperty("tratos").EnumerateArray());
        var correcao = new { data = c.Hoje, cocho = 2, fezes = 3, doentes = "0", bebedouro = true, versao = lancado.GetProperty("versao").GetDateTimeOffset() };
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync($"{rota}/tratos", correcao)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PostAsJsonAsync($"{rota}/tratos", correcao)).StatusCode);
        // Outro lançamento novo no mesmo dia (o que estava guardado no celular): recusa do campo "data", não 409
        var outroNoDia = await cliente.PostAsJsonAsync($"{rota}/tratos", trato with { envio = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, outroNoDia.StatusCode);
        Assert.True((await CorpoAsync(outroNoDia)).GetProperty("campos").TryGetProperty("data", out _));

        Assert.Equal(HttpStatusCode.NotFound, (await doVaqueiro.GetAsync(rota)).StatusCode);
        var plano = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal($"/fazenda/{c.Fazenda}/confinamento/hoje/{c.Engorda}", plano.GetProperty("links").GetProperty("trato").GetString());
        Assert.NotNull(plano.GetProperty("entradaFalta").GetString());
        // Entrou hoje: ainda não é hora de pesar (e a frase do peso diz quando)
        Assert.False(plano.GetProperty("horaDePesar").GetBoolean());
    }
}
