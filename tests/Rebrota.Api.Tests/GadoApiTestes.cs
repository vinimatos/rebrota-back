using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>O gado: cadastrar o lote pergunta por pergunta, a ficha (o vaqueiro sem dinheiro), mudar e pesar. Lote não se apaga (nem pelo suporte): a rota "apagar de vez" saiu.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class GadoApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task CadastrarLote_UmaPerguntaPorVez()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}";

        var semNome = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado/novo?nome="))).GetProperty("data");
        Assert.Equal(1, semNome.GetProperty("passo").GetInt32());
        Assert.True(semNome.GetProperty("campos").TryGetProperty("nome", out _));
        var repetido = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado/novo?nome=Garrotes"))).GetProperty("data");
        Assert.Equal(1, repetido.GetProperty("passo").GetInt32());

        var ultimo = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado/novo?nome=Paridas&categoria=vaca&quantidade=18"))).GetProperty("data");
        Assert.Equal(4, ultimo.GetProperty("passo").GetInt32());
        Assert.True(ultimo.GetProperty("perguntaLeite").GetBoolean());
        Assert.Contains(ultimo.GetProperty("areas").EnumerateArray(), a => a.GetProperty("id").GetGuid() == c.Pasto);

        var pesoRuim = await cliente.PostAsJsonAsync($"{raiz}/lotes",
            new { nome = "Paridas", categoria = "vaca", quantidade = "18", local = c.Pasto.ToString(), peso = "9000" });
        Assert.True((await CorpoAsync(pesoRuim)).GetProperty("campos").TryGetProperty("peso", out _));
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/lotes",
            new { nome = "Paridas", categoria = "vaca", quantidade = "18", local = c.Pasto.ToString(), peso = "410,5", finalidade = "leite" }));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        var lote = gravou.GetProperty("data").GetProperty("id").GetString();

        var ficha = (await CorpoAsync(await cliente.GetAsync($"{raiz}/lotes/{lote}"))).GetProperty("data");
        Assert.Equal("Paridas", ficha.GetProperty("lote").GetProperty("nome").GetString());
        Assert.Equal("Leite", ficha.GetProperty("lote").GetProperty("finalidade").GetString());
        var rebanho = (await CorpoAsync(await cliente.GetAsync($"{raiz}/gado"))).GetProperty("data");
        Assert.Contains(rebanho.GetProperty("lotes").EnumerateArray(), l => l.GetProperty("lote").GetProperty("nome").GetString() == "Paridas");
    }

    [FatoComApi]
    public async Task EditarLote_QuantidadeQueMudaPedeOMotivo_CorrecaoFicaMarcada()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";
        object Edicao(string quantidade, string? motivo = null, DateOnly? quando = null, string nome = "Garrotes") =>
            new { nome, categoria = "garrote", quantidade, motivoQuantidade = motivo, quantidadeMudouEm = quando };
        async Task<JsonElement> Gravar(object corpo) => await CorpoAsync(await cliente.PutAsJsonAsync(rota, corpo));
        DateOnly? Limite(JsonElement tela) => tela.GetProperty("quantidadeMudaDesde").GetString() is { } d ? DateOnly.Parse(d, System.Globalization.CultureInfo.InvariantCulture) : null;

        // O primeiro dia aceito é a chegada do lote
        Assert.Equal(c.Hoje.AddDays(-60), Limite((await CorpoAsync(await cliente.GetAsync($"{rota}/editar"))).GetProperty("data")));
        Assert.True((await Gravar(Edicao("32"))).GetProperty("campos").TryGetProperty("motivoQuantidade", out _));
        Assert.Contains("chegou na fazenda",
            (await Gravar(Edicao("32", "mudou", c.Hoje.AddDays(-61)))).GetProperty("campos").GetProperty("quantidadeMudouEm").GetString());
        Assert.Contains("depois de hoje", (await Gravar(Edicao("32", "mudou", c.Hoje.AddDays(1)))).GetProperty("campos").GetProperty("quantidadeMudouEm").GetString());

        // O número estava errado: vai para o histórico como correção, no dia de hoje
        var corrigiu = await Gravar(Edicao("32", "corrigiu"));
        Assert.True(corrigiu.GetProperty("success").GetBoolean(), corrigiu.ToString());
        // Entrou gado há 5 dias: a mudança vai no dia em que aconteceu, mesmo antes da correção de hoje
        Assert.True((await Gravar(Edicao("35", "mudou", c.Hoje.AddDays(-5)))).GetProperty("success").GetBoolean());
        // Sem mexer no número, o motivo não é pedido
        Assert.True((await Gravar(Edicao("35", nome: "Garrotes do alto"))).GetProperty("success").GetBoolean());

        var historico = (await new RepositorioGado(api.Fabrica).AlteracoesAsync(c.Lote)).Where(a => a.Campo == "quantidade");
        Assert.Equal([(false, c.Hoje.AddDays(-5), "32", "35"), (true, c.Hoje, "30", "32")], historico.Select(a => (a.Correcao, a.Data, a.Antes, a.Depois)));
    }

    [FatoComApi]
    public async Task Ficha_DonoVeAConta_VaqueiroNao()
    {
        var c = await Cenario.MontarAsync(api);
        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";

        var doDono = (await CorpoAsync(await (await api.EntrarAsync(c.LoginDono)).GetAsync(rota))).GetProperty("data");
        Assert.True(doDono.GetProperty("veDinheiro").GetBoolean());
        Assert.True(doDono.GetProperty("conta").GetProperty("faltaCompra").GetBoolean());
        Assert.Equal(2, doDono.GetProperty("pesagens").GetArrayLength());
        Assert.Equal(JsonValueKind.Object, doDono.GetProperty("grafico").ValueKind);

        var doVaqueiro = (await CorpoAsync(await (await api.EntrarAsync(login)).GetAsync(rota))).GetProperty("data");
        Assert.False(doVaqueiro.GetProperty("veDinheiro").GetBoolean());
        Assert.Equal(JsonValueKind.Null, doVaqueiro.GetProperty("conta").ValueKind);
        Assert.Null(doVaqueiro.GetProperty("fraseCusto").GetString());
    }

    [FatoComApi]
    public async Task MudarEPesar_ReenvioNaoDuplica_ApagarPesagem()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";

        var lugarRuim = await cliente.PostAsJsonAsync($"{rota}/mudar", new { local = Guid.NewGuid().ToString(), data = c.Hoje });
        Assert.True((await CorpoAsync(lugarRuim)).GetProperty("campos").TryGetProperty("local", out _));
        var envio = Guid.NewGuid();
        var mudou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/mudar", new { local = c.Caatinga.ToString(), data = c.Hoje, envio }));
        Assert.True(mudou.GetProperty("success").GetBoolean(), mudou.ToString());
        Assert.Contains("Caatinga", mudou.GetProperty("data").GetProperty("titulo").GetString());
        var deNovo = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/mudar", new { local = c.Caatinga.ToString(), data = c.Hoje, envio }));
        Assert.True(deNovo.GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var demais = await cliente.PostAsJsonAsync($"{rota}/pesagens", new { data = c.Hoje, peso = "310", animais = "31" });
        Assert.True((await CorpoAsync(demais)).GetProperty("campos").TryGetProperty("animais", out _));
        var envioPeso = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync($"{rota}/pesagens",
            new { data = c.Hoje, peso = "310,5", animais = "30", envio = envioPeso })).StatusCode);
        var reenvio = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/pesagens", new { data = c.Hoje, peso = "310,5", animais = "30", envio = envioPeso }));
        Assert.True(reenvio.GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var pesagem = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("pesagens")[0].GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/pesagens/{pesagem}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/pesagens/{pesagem}")).StatusCode);
    }
}
