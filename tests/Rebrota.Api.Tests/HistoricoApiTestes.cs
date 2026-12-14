using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>O calendário da seca, o histórico (clima e atividades) e o sino das notificações.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class HistoricoApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Calendario_EtapasComALinkDaTela()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var tela = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/calendario"))).GetProperty("data");
        var etapas = tela.GetProperty("etapas").EnumerateArray().ToList();
        Assert.NotEmpty(etapas);
        Assert.All(etapas, e => Assert.StartsWith($"/fazenda/{c.Fazenda}/", e.GetProperty("link").GetString()));
        Assert.Contains(etapas, e => e.GetProperty("etapa").GetString() == "Vacinas" && e.GetProperty("link").GetString()!.EndsWith("/saude", StringComparison.Ordinal));
    }

    [FatoComApi]
    public async Task Historico_ClimaDoAnoEAtividadesComFiltro()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/historico";

        var clima = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(c.Hoje.Year, clima.GetProperty("ano").GetInt32());
        var grafico = clima.GetProperty("grafico");
        Assert.Equal(12, grafico.GetProperty("meses").GetArrayLength());
        Assert.Equal(12, grafico.GetProperty("links").GetArrayLength());
        // Mês que ainda não chegou: o ano inteiro
        var futuro = c.Hoje.Month == 12 ? 13 : c.Hoje.Month + 1;
        Assert.Equal(JsonValueKind.Null, (await CorpoAsync(await cliente.GetAsync($"{rota}?ano={c.Hoje.Year}&mes={futuro}"))).GetProperty("data").GetProperty("mes").ValueKind);
        Assert.Equal(c.Hoje.Month, (await CorpoAsync(await cliente.GetAsync($"{rota}?ano={c.Hoje.Year}&mes={c.Hoje.Month}"))).GetProperty("data").GetProperty("mes").GetInt32());

        var todas = (await CorpoAsync(await cliente.GetAsync($"{rota}/atividades"))).GetProperty("data");
        Assert.True(todas.GetProperty("temAlguma").GetBoolean());
        Assert.False(todas.GetProperty("comFiltro").GetBoolean());
        Assert.True(todas.GetProperty("total").GetInt32() > 0);
        var categoria = todas.GetProperty("categorias")[0].GetProperty("valor").GetString();
        var filtrada = (await CorpoAsync(await cliente.GetAsync($"{rota}/atividades?periodo=30d&categoria={categoria}&pagina=99"))).GetProperty("data");
        Assert.True(filtrada.GetProperty("comFiltro").GetBoolean());
        Assert.Equal("nos últimos 30 dias", filtrada.GetProperty("textoDoPeriodo").GetString());
        Assert.Equal(filtrada.GetProperty("totalPaginas").GetInt32(), filtrada.GetProperty("pagina").GetInt32());
        Assert.All(filtrada.GetProperty("atividades").EnumerateArray(), a => Assert.Equal(categoria, a.GetProperty("categoria").GetString()));
        // Filtro desconhecido: sem ele
        Assert.False((await CorpoAsync(await cliente.GetAsync($"{rota}/atividades?periodo=xyz&tipo=nada"))).GetProperty("data").GetProperty("comFiltro").GetBoolean());
    }

    [FatoComApi]
    public async Task Notificacoes_AbreMarcaTodasESoAsDaPessoa()
    {
        var c = await Cenario.MontarAsync(api);
        await new RepositorioNotificacoes(api.Fabrica).GravarAsync(c.Fazenda, [
            new(TipoNotificacao.ChuvaForte, "teste-1", c.Hoje, "Choveu forte", "40 mm ontem", $"/fazenda/{c.Fazenda}/chuva"),
            new(TipoNotificacao.FotoNova, "teste-2", c.Hoje, "Foto nova", "Chegou foto", null),
        ]);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var lista = (await CorpoAsync(await cliente.GetAsync("/api/v1/notificacoes"))).GetProperty("data");
        var novas = lista.GetProperty("novas").EnumerateArray().ToList();
        Assert.Equal(2, novas.Count);
        // O número do sino é a mesma conta da lista, e a mais nova é a de maior id
        var maisNova = novas.Max(n => n.GetProperty("id").GetInt64());
        var sino = (await CorpoAsync(await cliente.GetAsync("/api/v1/notificacoes/nao-lidas"))).GetProperty("data");
        Assert.Equal(2, sino.GetProperty("naoLidas").GetInt32());
        Assert.Equal(maisNova, sino.GetProperty("ultima").GetInt64());
        Assert.Equal(c.Fazenda, lista.GetProperty("fazendaDoMenu").GetGuid());
        var chuva = novas.Single(n => n.GetProperty("tipo").GetString() == "ChuvaForte");
        var foto = novas.Single(n => n.GetProperty("tipo").GetString() == "FotoNova");
        Assert.Equal("satelite", foto.GetProperty("icone").GetString());

        var aberta = (await CorpoAsync(await cliente.PostAsync($"/api/v1/notificacoes/{chuva.GetProperty("id").GetInt64()}/abrir", null))).GetProperty("data");
        Assert.Equal($"/fazenda/{c.Fazenda}/chuva", aberta.GetProperty("link").GetString());
        // Sem tela própria: vai para a lista (o banco já recusa endereço de fora)
        var deFora = (await CorpoAsync(await cliente.PostAsync($"/api/v1/notificacoes/{foto.GetProperty("id").GetInt64()}/abrir", null))).GetProperty("data");
        Assert.Equal("/notificacoes", deFora.GetProperty("link").GetString());

        // Outra pessoa não abre nem vê
        var (_, outro) = await api.PessoaAsync();
        var doOutro = await api.EntrarAsync(outro);
        Assert.Equal(HttpStatusCode.NotFound, (await doOutro.PostAsync($"/api/v1/notificacoes/{chuva.GetProperty("id").GetInt64()}/abrir", null)).StatusCode);
        Assert.Equal(0, (await CorpoAsync(await doOutro.GetAsync("/api/v1/notificacoes"))).GetProperty("data").GetProperty("vistas").GetArrayLength());
        var sinoDoOutro = (await CorpoAsync(await doOutro.GetAsync("/api/v1/notificacoes/nao-lidas"))).GetProperty("data");
        Assert.Equal(0, sinoDoOutro.GetProperty("naoLidas").GetInt32());
        Assert.Equal(JsonValueKind.Null, sinoDoOutro.GetProperty("ultima").ValueKind);

        Assert.True((await CorpoAsync(await cliente.PostAsync("/api/v1/notificacoes/vistas", null))).GetProperty("success").GetBoolean());
        var depois = (await CorpoAsync(await cliente.GetAsync("/api/v1/notificacoes"))).GetProperty("data");
        Assert.Equal(0, depois.GetProperty("novas").GetArrayLength());
        Assert.Equal(2, depois.GetProperty("vistas").GetArrayLength());
        // Vistas: o sino zera, e a mais nova continua a mesma
        var sinoDepois = (await CorpoAsync(await cliente.GetAsync("/api/v1/notificacoes/nao-lidas"))).GetProperty("data");
        Assert.Equal(0, sinoDepois.GetProperty("naoLidas").GetInt32());
        Assert.Equal(maisNova, sinoDepois.GetProperty("ultima").GetInt64());
        // Sem login: 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync("/api/v1/notificacoes/nao-lidas")).StatusCode);
    }
}
