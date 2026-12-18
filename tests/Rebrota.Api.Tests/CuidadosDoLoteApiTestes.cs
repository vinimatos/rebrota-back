using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>O cuidado com o lote: o que ele come, a nota do corpo, a água, a cor do olho, o detalhe, os animais e a guia.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class CuidadosDoLoteApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static readonly string[] Cinco = ["5"];
    private static readonly string[] Trinta = ["30"];

    [FatoComApi]
    public async Task Racao_ReenvioNaoDuplica_TipoEmUsoNaoEntraDeNovo_Corrige()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}/racao";

        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(Enum.GetValues<TipoSuplemento>().Length, tela.GetProperty("tipos").GetArrayLength());
        var nada = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { itens = Array.Empty<object>(), desde = c.Hoje }));
        Assert.True(nada.GetProperty("campos").TryGetProperty("itens", out _));
        var semKg = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { itens = new[] { new { tipo = "SalMineral", marcado = true } }, desde = c.Hoje }));
        Assert.True(semKg.GetProperty("campos").TryGetProperty("itens[0].kg", out _), semKg.ToString());

        var envio = Guid.NewGuid();
        var corpo = new { itens = new[] { new { tipo = "SalMineral", marcado = true, kg = "0,1", preco = "3,50" } }, desde = c.Hoje, envio };
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync(rota, corpo));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync(rota, corpo))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var depois = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.True(depois.GetProperty("tipos").EnumerateArray().First(t => t.GetProperty("tipo").GetString() == "SalMineral").GetProperty("jaEmUso").GetBoolean());
        var deNovo = await CorpoAsync(await cliente.PostAsJsonAsync(rota, corpo with { envio = Guid.NewGuid() }));
        Assert.False(deNovo.GetProperty("success").GetBoolean());

        var sal = (await new RepositorioGado(api.Fabrica).SuplementosAsync(c.Lote)).Single(s => s.EmUso && s.Tipo == TipoSuplemento.SalMineral);
        var corrigir = (await CorpoAsync(await cliente.GetAsync($"{rota}?corrigir={sal.Id}"))).GetProperty("data");
        Assert.Equal("0,1", corrigir.GetProperty("preenchido").GetProperty("kg").GetString());
        var corrigiu = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { itens = new[] { new { tipo = "SalMineral", marcado = true, kg = "0,08" } }, corrigir = sal.Id }));
        Assert.True(corrigiu.GetProperty("success").GetBoolean(), corrigiu.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{rota}?trocar=999999")).StatusCode);
    }

    [FatoComApi]
    public async Task Racao_TemUreia_GravaNosTiposQuePodemTer_VoltaNaCorrecao()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}/racao";
        var gado = new RepositorioGado(api.Fabrica);

        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new
        {
            itens = new object[]
            {
                new { tipo = "SalMineral", marcado = true, kg = "0,1", temUreia = true },
                new { tipo = "Silagem", marcado = true, kg = "12", temUreia = true },
            },
            desde = c.Hoje, envio = Guid.NewGuid(),
        }));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        var emUso = (await gado.SuplementosAsync(c.Lote)).Where(s => s.EmUso).ToList();
        var sal = emUso.Single(s => s.Tipo == TipoSuplemento.SalMineral);
        Assert.True(sal.TemUreia);
        Assert.True(sal.ComUreia);
        Assert.Null(emUso.Single(s => s.Tipo == TipoSuplemento.Silagem).TemUreia);

        // A correção vem com a resposta e grava a nova ("não tem")
        var corrigir = (await CorpoAsync(await cliente.GetAsync($"{rota}?corrigir={sal.Id}"))).GetProperty("data");
        Assert.True(corrigir.GetProperty("preenchido").GetProperty("temUreia").GetBoolean());
        var corrigiu = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { itens = new[] { new { tipo = "SalMineral", marcado = true, kg = "0,1", temUreia = false } }, corrigir = sal.Id }));
        Assert.True(corrigiu.GetProperty("success").GetBoolean(), corrigiu.ToString());
        var certo = (await gado.SuplementosAsync(c.Lote)).Single(s => s.EmUso && s.Tipo == TipoSuplemento.SalMineral);
        Assert.False(certo.TemUreia);
        Assert.False(certo.ComUreia);
    }

    [FatoComApi]
    public async Task Racao_CorrigirMudaODiaDeInicio_PararAceitaODia()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}/racao";
        var gado = new RepositorioGado(api.Fabrica);
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { itens = new[] { new { tipo = "ProteicoEnergetico", marcado = true, kg = "0,46" } }, desde = c.Hoje, envio = Guid.NewGuid() }));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        var lancado = (await gado.SuplementosAsync(c.Lote)).Single(s => s.EmUso && s.Tipo == TipoSuplemento.ProteicoEnergetico);

        // Lançou hoje, mas começou a dar há 12 dias: a correção leva a data certa (depois de hoje, não)
        var amanha = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { itens = new[] { new { tipo = "ProteicoEnergetico", marcado = true, kg = "0,47" } }, desde = c.Hoje.AddDays(1), corrigir = lancado.Id }));
        Assert.True(amanha.GetProperty("campos").TryGetProperty("desde", out _), amanha.ToString());
        var corrigiu = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { itens = new[] { new { tipo = "ProteicoEnergetico", marcado = true, kg = "0,47" } }, desde = c.Hoje.AddDays(-12), corrigir = lancado.Id }));
        Assert.True(corrigiu.GetProperty("success").GetBoolean(), corrigiu.ToString());
        var certo = (await gado.SuplementosAsync(c.Lote)).Single(s => s.EmUso && s.Tipo == TipoSuplemento.ProteicoEnergetico);
        Assert.Equal((c.Hoje.AddDays(-12), 0.47m), (certo.Desde, certo.KgDiaPorAnimal));

        // Sem a data, a correção mantém a de início
        var semData = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { itens = new[] { new { tipo = "ProteicoEnergetico", marcado = true, kg = "0,5" } }, corrigir = certo.Id }));
        Assert.True(semData.GetProperty("success").GetBoolean(), semData.ToString());
        var mesmaData = (await gado.SuplementosAsync(c.Lote)).Single(s => s.EmUso && s.Tipo == TipoSuplemento.ProteicoEnergetico);
        Assert.Equal(c.Hoje.AddDays(-12), mesmaData.Desde);

        // Parou de dar: não antes de começar, não depois de hoje; no dia certo encerra
        var parar = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}/comida/{mesmaData.Id}/parar";
        var antes = await CorpoAsync(await cliente.PostAsJsonAsync(parar, new { data = c.Hoje.AddDays(-13) }));
        Assert.True(antes.GetProperty("campos").TryGetProperty("data", out _), antes.ToString());
        var depois = await CorpoAsync(await cliente.PostAsJsonAsync(parar, new { data = c.Hoje.AddDays(1) }));
        Assert.True(depois.GetProperty("campos").TryGetProperty("data", out _), depois.ToString());
        var parou = await CorpoAsync(await cliente.PostAsJsonAsync(parar, new { data = c.Hoje.AddDays(-2) }));
        Assert.True(parou.GetProperty("success").GetBoolean(), parou.ToString());
        Assert.Equal(c.Hoje.AddDays(-2), (await gado.SuplementosAsync(c.Lote)).Single(s => s.Id == mesmaData.Id).Ate);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PostAsync(parar, null)).StatusCode);
    }

    [FatoComApi]
    public async Task Racao_Outro_PedeONome_VariosInsumosNoMesmoLote_ComSugestoesEOCuidadoDaUreia()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}/racao";

        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        var insumos = tela.GetProperty("insumos").EnumerateArray().Select(i => i.GetString()).ToList();
        Assert.Contains("DDG", insumos);
        Assert.Contains("Caroço de algodão", insumos);
        Assert.False(string.IsNullOrWhiteSpace(tela.GetProperty("ureia").GetProperty("adaptacao").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(tela.GetProperty("ureia").GetProperty("limite").GetString()));

        var semNome = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { itens = new[] { new { tipo = "Outro", marcado = true, kg = "2" } }, desde = c.Hoje }));
        Assert.True(semNome.GetProperty("campos").TryGetProperty("itens[0].nome", out _), semNome.ToString());

        var dois = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new
        {
            itens = new[] { new { tipo = "Outro", marcado = true, nome = "Milho grão moído", kg = "2" }, new { tipo = "Outro", marcado = true, nome = "Ureia pecuária", kg = "0,05" } },
            desde = c.Hoje,
            envio = Guid.NewGuid(),
        }));
        Assert.True(dois.GetProperty("success").GetBoolean(), dois.ToString());

        // Mais um insumo depois: o caroço entra; o milho, que ele já come, não
        var caroco = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { itens = new[] { new { tipo = "Outro", marcado = true, nome = "Caroço de algodão", kg = "1" } }, desde = c.Hoje, envio = Guid.NewGuid() }));
        Assert.True(caroco.GetProperty("success").GetBoolean(), caroco.ToString());
        var milhoDeNovo = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { itens = new[] { new { tipo = "Outro", marcado = true, nome = "milho grão moído", kg = "1" } }, desde = c.Hoje, envio = Guid.NewGuid() }));
        Assert.True(milhoDeNovo.GetProperty("campos").TryGetProperty("itens[0].nome", out _), milhoDeNovo.ToString());

        var emUso = (await new RepositorioGado(api.Fabrica).SuplementosAsync(c.Lote)).Where(s => s.EmUso && s.Tipo == TipoSuplemento.Outro)
            .Select(s => s.Nome).Order().ToList();
        Assert.Equal(["Caroço de algodão", "Milho grão moído", "Ureia pecuária"], emUso);
        var outro = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("tipos").EnumerateArray()
            .First(t => t.GetProperty("tipo").GetString() == "Outro");
        Assert.False(outro.GetProperty("jaEmUso").GetBoolean());
        Assert.Equal(3, outro.GetProperty("emUso").GetArrayLength());

        // Na compra do estoque, o "Outro" também pede o nome e sugere
        var compra = $"/api/v1/fazendas/{c.Fazenda}/estoque/movimentos/compra";
        Assert.Contains("DDG", (await CorpoAsync(await cliente.GetAsync(compra))).GetProperty("data").GetProperty("insumos").EnumerateArray().Select(i => i.GetString()));
        var compraSemNome = await CorpoAsync(await cliente.PostAsJsonAsync(compra,
            new { tipoProduto = "Outro", kg = "1560", valor = "4368", data = c.Hoje, envio = Guid.NewGuid() }));
        Assert.True(compraSemNome.GetProperty("campos").TryGetProperty("nome", out _), compraSemNome.ToString());
    }

    [FatoComApi]
    public async Task EscoreEAgua_GravamEAvisam()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";

        Assert.Equal(9, (await CorpoAsync(await cliente.GetAsync($"{rota}/escore"))).GetProperty("data").GetProperty("opcoes").GetArrayLength());
        var muitos = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/escore", new { nota = "3", data = c.Hoje, animais = "999" }));
        Assert.True(muitos.GetProperty("campos").TryGetProperty("animais", out _), muitos.ToString());
        var envio = Guid.NewGuid();
        var nota = new { nota = "3.5", data = c.Hoje, animais = "10", envio };
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/escore", nota))).GetProperty("success").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/escore", nota))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var agua = (await CorpoAsync(await cliente.GetAsync($"{rota}/agua"))).GetProperty("data");
        var represa = $"r:{c.Represa}";
        Assert.Contains(agua.GetProperty("opcoes").EnumerateArray(), o => o.GetProperty("valor").GetString() == represa);
        var fora = await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/agua", new { fontes = new[] { $"r:{Guid.NewGuid()}" }, reserva = "nenhuma" }));
        Assert.True(fora.GetProperty("campos").TryGetProperty("fontes", out _));
        var definiu = await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/agua", new { fontes = new[] { represa }, reserva = "nenhuma" }));
        Assert.True(definiu.GetProperty("success").GetBoolean(), definiu.ToString());
        Assert.EndsWith("/autonomia", definiu.GetProperty("data").GetProperty("link").GetProperty("endereco").GetString());
        var agora = (await CorpoAsync(await cliente.GetAsync($"{rota}/agua"))).GetProperty("data");
        Assert.Equal(represa, agora.GetProperty("fontes")[0].GetString());
    }

    [FatoComApi]
    public async Task Famacha_SoCabrasEOvelhas_TirarDoHistorico()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}/lotes";

        Assert.False((await CorpoAsync(await cliente.GetAsync($"{raiz}/{c.Lote}/famacha"))).GetProperty("data").GetProperty("temFamacha").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound,
            (await cliente.PostAsJsonAsync($"{raiz}/{c.Lote}/famacha", new { notas = Cinco, data = c.Hoje })).StatusCode);

        var cabras = await new RepositorioGado(api.Fabrica).CriarAsync(c.Fazenda, "Cabras", CategoriaLote.Cabra, 20, 35, c.Pasto, c.Hoje.AddDays(-10));
        var demais = await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/{cabras}/famacha", new { notas = Trinta, data = c.Hoje }));
        Assert.False(demais.GetProperty("success").GetBoolean());
        var envio = Guid.NewGuid();
        var conferencia = new { notas = new[] { "10", "5", "3", "2", "" }, data = c.Hoje, envio };
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/{cabras}/famacha", conferencia))).GetProperty("success").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{raiz}/{cabras}/famacha", conferencia))).GetProperty("data").GetProperty("jaRegistrado")
            .GetBoolean());
        var tela = (await CorpoAsync(await cliente.GetAsync($"{raiz}/{cabras}/famacha"))).GetProperty("data");
        var item = Assert.Single(tela.GetProperty("historico").EnumerateArray());
        Assert.Equal(2, item.GetProperty("claros").GetInt32());
        Assert.False(string.IsNullOrEmpty(item.GetProperty("linha").GetString()));

        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{raiz}/{cabras}/famacha/{item.GetProperty("id").GetInt64()}")).StatusCode);
        Assert.Equal(0, (await CorpoAsync(await cliente.GetAsync($"{raiz}/{cabras}/famacha"))).GetProperty("data").GetProperty("historico").GetArrayLength());
    }

    [FatoComApi]
    public async Task DetalheAnimaisEGuia()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";

        // Garrote: lote só de machos, a fase das fêmeas é ignorada
        var detalhe = (await CorpoAsync(await cliente.GetAsync($"{rota}/detalhe"))).GetProperty("data");
        Assert.False(detalhe.GetProperty("temFemeas").GetBoolean());
        var demais = await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/detalhe", new { improdutivos = "99" }));
        Assert.False(demais.GetProperty("success").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/detalhe", new { raca = "Nelore", prenhes = "5", pesoAbate = "3" })))
            .GetProperty("success").GetBoolean());
        var gravado = (await CorpoAsync(await cliente.GetAsync($"{rota}/detalhe"))).GetProperty("data");
        Assert.Equal("Nelore", gravado.GetProperty("raca").GetString());
        Assert.Equal("3", gravado.GetProperty("pesoAbate").GetString());
        Assert.Equal(JsonValueKind.Null, gravado.GetProperty("prenhes").ValueKind);

        var envio = Guid.NewGuid();
        var animal = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/animais", new { brinco = "A-12", sexo = "Macho", envio }));
        Assert.True(animal.GetProperty("success").GetBoolean(), animal.ToString());
        var mesmo = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/animais", new { brinco = "A-12", sexo = "Macho", envio }));
        Assert.Equal(animal.GetProperty("data").GetProperty("id").GetString(), mesmo.GetProperty("data").GetProperty("id").GetString());
        var repetido = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/animais", new { brinco = "A-12" }));
        Assert.True(repetido.GetProperty("campos").TryGetProperty("brinco", out _));
        var animais = (await CorpoAsync(await cliente.GetAsync($"{rota}/animais"))).GetProperty("data");
        Assert.Equal(2, animais.GetProperty("lista").GetArrayLength()); // o 101 do cenário e o A-12
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PostAsJsonAsync($"{rota}/animais/media", new { dia = c.Hoje })).StatusCode);

        var guia = (await CorpoAsync(await cliente.GetAsync($"{rota}/guia?animais=500&finalidade=Engorda"))).GetProperty("data");
        Assert.Equal(30, guia.GetProperty("animais").GetInt32());
        Assert.Equal("Engorda", guia.GetProperty("finalidade").GetString());
        Assert.NotEqual(0, guia.GetProperty("folha").GetProperty("dados").GetArrayLength());
    }
}
