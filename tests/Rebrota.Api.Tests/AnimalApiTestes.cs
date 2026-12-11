using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>A ficha do animal: pesar (reenvio não duplica, correção guarda a antiga), corrigir o cadastro, tirar e a trilha do suporte.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class AnimalApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task Pesar_ReenvioNaoDuplica_CorrecaoGuardaAAntiga()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/animais/{c.Animal}";

        var ficha = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal("Animal 101", ficha.GetProperty("titulo").GetString());
        Assert.StartsWith("Macho · Nelore · ", ficha.GetProperty("detalhes").GetString());
        Assert.Equal($"/lote/{c.Lote}/animais", ficha.GetProperty("linkLote").GetString());
        Assert.Equal(1, ficha.GetProperty("pesagens").GetArrayLength());

        var vazio = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/pesagens", new { data = c.Hoje }));
        Assert.True(vazio.GetProperty("campos").TryGetProperty("peso", out _), vazio.ToString());

        var envio = Guid.NewGuid();
        var pesagem = new { peso = "320,5", data = c.Hoje, metodo = "Fita", envio };
        var pesou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/pesagens", pesagem));
        Assert.True(pesou.GetProperty("success").GetBoolean(), pesou.ToString());
        Assert.False(pesou.GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/pesagens", pesagem))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var depois = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(2, depois.GetProperty("pesagens").GetArrayLength());
        var nova = depois.GetProperty("ultima");
        Assert.Equal(320.5m, nova.GetProperty("pesoKg").GetDecimal());
        var id = nova.GetProperty("id").GetInt64();

        var aberta = (await CorpoAsync(await cliente.GetAsync($"{rota}?corrigir={id}"))).GetProperty("data");
        Assert.StartsWith("Corrigir a pesagem de", aberta.GetProperty("tituloPesar").GetString());
        var corrigiu = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/pesagens", new { peso = "318", data = c.Hoje, metodo = "Balanca", corrige = id }));
        Assert.Equal("Pesagem corrigida.", corrigiu.GetProperty("data").GetProperty("titulo").GetString());
        var corrigida = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(3, corrigida.GetProperty("pesagens").GetArrayLength());
        Assert.Equal(318m, corrigida.GetProperty("ultima").GetProperty("pesoKg").GetDecimal());
        // A corrigida não se corrige de novo
        Assert.Equal(HttpStatusCode.NotFound,
            (await cliente.PostAsJsonAsync($"{rota}/pesagens", new { peso = "300", data = c.Hoje, metodo = "Balanca", corrige = id })).StatusCode);
    }

    [FatoComApi]
    public async Task Editar_LoteDaLista_BrincoRepetido_TirarFechaAFicha()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/animais/{c.Animal}";

        var outroLote = await CorpoAsync(await cliente.PutAsJsonAsync(rota, new { brinco = "101", loteId = Guid.NewGuid() }));
        Assert.True(outroLote.GetProperty("campos").TryGetProperty("loteId", out _), outroLote.ToString());
        var cadastrou = await CorpoAsync(await cliente.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}/animais", new { brinco = "202" }));
        Assert.True(cadastrou.GetProperty("success").GetBoolean(), cadastrou.ToString());
        var repetido = await CorpoAsync(await cliente.PutAsJsonAsync(rota, new { brinco = "202", loteId = c.Lote }));
        Assert.True(repetido.GetProperty("campos").TryGetProperty("brinco", out _), repetido.ToString());

        var editou = await CorpoAsync(await cliente.PutAsJsonAsync(rota, new { brinco = "101-A", sexo = "Femea", raca = "Gir", loteId = c.LoteLeite }));
        Assert.True(editou.GetProperty("success").GetBoolean(), editou.ToString());
        var ficha = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal("Vacas de leite", ficha.GetProperty("lote").GetString());

        var semMotivo = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/saida", new { saiuEm = c.Hoje.AddDays(1) }));
        Assert.True(semMotivo.GetProperty("campos").TryGetProperty("saida", out _));
        Assert.True(semMotivo.GetProperty("campos").TryGetProperty("saiuEm", out _));
        var tirou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/saida", new { saida = "Vendido", saiuEm = c.Hoje }));
        Assert.Equal($"/lote/{c.LoteLeite}/animais", tirou.GetProperty("data").GetProperty("link").GetProperty("endereco").GetString());

        var fechada = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.True(fechada.GetProperty("soConsulta").GetBoolean());
        Assert.Contains("vendido", fechada.GetProperty("saiu").GetString());
        Assert.Equal(HttpStatusCode.NotFound,
            (await cliente.PostAsJsonAsync($"{rota}/pesagens", new { peso = "300", data = c.Hoje, metodo = "Balanca" })).StatusCode);
    }

    [FatoComApi]
    public async Task DeOutraFazenda_404_Suporte_VaiParaATrilha()
    {
        var c = await Cenario.MontarAsync(api);
        var outro = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/animais/{outro.Animal}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/animais/{outro.Animal}/pesagens",
            new { peso = "300", data = c.Hoje, metodo = "Balanca" })).StatusCode);

        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var doSuporte = await api.EntrarAsync(suporte);
        var pesou = await doSuporte.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/animais/{c.Animal}/pesagens",
            new { peso = "300", data = c.Hoje, metodo = "Estimado" });
        Assert.Equal(HttpStatusCode.OK, pesou.StatusCode);
        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono })).ToList();
        Assert.Contains(trilha, t => t.Contains("pesou um animal", StringComparison.Ordinal));
    }
}
