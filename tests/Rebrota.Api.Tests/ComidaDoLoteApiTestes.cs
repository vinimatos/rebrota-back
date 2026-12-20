using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// As perguntas de um toque sobre a comida do lote, de ponta a ponta: o lote sem nada lançado ganha "O que come no cocho
/// hoje?" (no lugar do "Lance o que o lote come"), "só pasto", a troca da ração para o proteico do outro lote, a conta
/// do suplemento com ele comendo também e "Já passou?".
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ComidaDoLoteApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Pergunta_SoPasto_Troca_JaPassou()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var gado = new RepositorioGado(api.Fabrica);
        var bezerros = await gado.CriarAsync(c.Fazenda, "Bezerros", CategoriaLote.Bezerro, 20, 150, c.Pasto, c.Hoje.AddDays(-60));
        Assert.True(await gado.ComecarSuplementoAsync(bezerros, TipoSuplemento.ProteicoEnergetico, null, 1m, 3m, c.Hoje.AddDays(-10), null));
        await new RepositorioEstoque(api.Fabrica).RegistrarCompraAsync(c.Fazenda, new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, null), 1000, 3000,
            c.Hoje.AddDays(-10), c.Dono);
        var proteico = (await gado.SuplementosAsync(bezerros)).Single().Id;
        var fazenda = $"/api/v1/fazendas/{c.Fazenda}";
        var perguntas = $"{fazenda}/comida-dos-lotes/perguntas?loteId={c.Lote}";
        var responder = $"{fazenda}/lotes/{c.Lote}/comida/resposta";
        async Task<JsonElement> PerguntasAsync() => (await CorpoAsync(await cliente.GetAsync(perguntas))).GetProperty("data").GetProperty("perguntas");

        // O lote Garrotes não come nada: a pergunta oferece o proteico dos Bezerros de um toque
        var oQueCome = Assert.Single((await PerguntasAsync()).EnumerateArray());
        Assert.Equal("OQueCome", oQueCome.GetProperty("tipo").GetString());
        var igual = oQueCome.GetProperty("opcoes")[0];
        Assert.Equal("igual", igual.GetProperty("resposta").GetString());
        Assert.Equal(proteico, igual.GetProperty("suplementoId").GetInt64());
        // A linha genérica sai do que falta lançar na tela da seca
        var falta = (await CorpoAsync(await cliente.GetAsync($"{fazenda}/autonomia"))).GetProperty("data").GetProperty("falta");
        Assert.DoesNotContain(falta.EnumerateArray(), f => f.GetString()!.Contains("lote Garrotes come"));

        // "Nada no cocho, só pasto": a pergunta some
        var soPasto = await CorpoAsync(await cliente.PostAsJsonAsync(responder, new { resposta = "soPasto" }));
        Assert.True(soPasto.GetProperty("success").GetBoolean(), soPasto.ToString());
        Assert.Equal(0, (await PerguntasAsync()).GetArrayLength());

        // Começou o resto de ração: o "só pasto" deixa de valer e vem a troca
        Assert.True(await gado.ComecarSuplementoAsync(c.Lote, TipoSuplemento.Racao, "Boi Forte", 2m, null, c.Hoje, null));
        Assert.Empty(await new RepositorioComidaDoLote(api.Fabrica).SoPastoAsync(c.Fazenda));
        var troca = Assert.Single((await PerguntasAsync()).EnumerateArray());
        Assert.Equal("Troca", troca.GetProperty("tipo").GetString());
        var depoisDe = troca.GetProperty("depoisDe").GetInt64();
        Assert.Equal(proteico, troca.GetProperty("opcoes")[0].GetProperty("suplementoId").GetInt64());

        var semEscolha = await CorpoAsync(await cliente.PostAsJsonAsync(responder, new { resposta = "trocar", depoisDe }));
        Assert.False(semEscolha.GetProperty("success").GetBoolean());
        var combinou = await CorpoAsync(await cliente.PostAsJsonAsync(responder, new { resposta = "trocar", depoisDe, suplementoId = proteico }));
        Assert.True(combinou.GetProperty("success").GetBoolean(), combinou.ToString());
        // A ração ainda tem estoque pela conta: nada a perguntar agora
        Assert.Equal(0, (await PerguntasAsync()).GetArrayLength());

        // A tela da seca mostra a ração (acaba primeiro) e para onde os Garrotes vão, com os dias do proteico comendo também
        var resposta = (await CorpoAsync(await cliente.GetAsync($"{fazenda}/autonomia"))).GetProperty("data").GetProperty("resposta");
        var comida = resposta.EnumerateArray().First(l => l.GetProperty("tipo").GetString() == "Comida");
        Assert.StartsWith("Quando acabar, o lote Garrotes passa para proteico", comida.GetProperty("troca").GetString());

        // O Início traz os mesmos quadros da comida e da água, com o do Pasto entre eles (sem capim medido: "Falta medir"), a
        // troca na linha de baixo e cada quadro abrindo a sua tela
        var semChuva = (await CorpoAsync(await cliente.GetAsync($"{fazenda}/inicio"))).GetProperty("data").GetProperty("semChuva");
        var lados = semChuva.GetProperty("lados").EnumerateArray().ToList();
        Assert.Equal(["Comida", "Pasto", "Agua"], lados.Select(l => l.GetProperty("tipo").GetString()));
        Assert.Equal(comida.GetProperty("destaque").GetString(), lados[0].GetProperty("destaque").GetString());
        Assert.Equal("Falta medir", lados[1].GetProperty("destaque").GetString());
        Assert.Equal([$"/fazenda/{c.Fazenda}/autonomia", $"/fazenda/{c.Fazenda}/lotacao", $"/fazenda/{c.Fazenda}/agua"],
            lados.Select(l => l.GetProperty("link").GetString()));
        Assert.StartsWith("Depois o lote Garrotes passa para proteico", semChuva.GetProperty("rodape").GetString());
        Assert.Equal($"/fazenda/{c.Fazenda}/autonomia", semChuva.GetProperty("link").GetString());

        // "Sim, desde hoje": a ração encerra e o proteico começa
        var trocaId = (await new RepositorioComidaDoLote(api.Fabrica).TrocasAsync(c.Fazenda)).Single().Id;
        var feita = await CorpoAsync(await cliente.PostAsJsonAsync(responder, new { resposta = "acabou", trocaId }));
        Assert.True(feita.GetProperty("success").GetBoolean(), feita.ToString());
        var come = (await gado.SuplementosAsync(c.Lote)).Where(s => s.EmUso).ToList();
        Assert.Equal(TipoSuplemento.ProteicoEnergetico, Assert.Single(come).Tipo);
        Assert.Equal(1m, come[0].KgDiaPorAnimal);
        var deNovo = await CorpoAsync(await cliente.PostAsJsonAsync(responder, new { resposta = "acabou", trocaId }));
        Assert.True(deNovo.GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
    }

    [FatoComApi]
    public async Task Igual_CopiaOSuplementoDoOutroLote_DesdeHoje()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var gado = new RepositorioGado(api.Fabrica);
        var bezerros = await gado.CriarAsync(c.Fazenda, "Bezerros", CategoriaLote.Bezerro, 20, 150, c.Pasto, c.Hoje.AddDays(-60));
        Assert.True(await gado.ComecarSuplementoAsync(bezerros, TipoSuplemento.Proteinado, "Proteinado das águas", 0.5m, 2.8m, c.Hoje.AddDays(-3), null));
        var proteinado = (await gado.SuplementosAsync(bezerros)).Single().Id;
        var responder = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}/comida/resposta";

        // O registro de um lote de outra fazenda ou que não existe não vale
        var errado = await CorpoAsync(await cliente.PostAsJsonAsync(responder, new { resposta = "igual", suplementoId = 999999 }));
        Assert.False(errado.GetProperty("success").GetBoolean());

        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync(responder, new { resposta = "igual", suplementoId = proteinado }));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        var novo = Assert.Single(await gado.SuplementosAsync(c.Lote), s => s.EmUso);
        Assert.Equal((TipoSuplemento.Proteinado, "Proteinado das águas", 0.5m, 2.8m, c.Hoje), (novo.Tipo, novo.Nome, novo.KgDiaPorAnimal, novo.PrecoKg, novo.Desde));
        var deNovo = await CorpoAsync(await cliente.PostAsJsonAsync(responder, new { resposta = "igual", suplementoId = proteinado }));
        Assert.True(deNovo.GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
    }
}
