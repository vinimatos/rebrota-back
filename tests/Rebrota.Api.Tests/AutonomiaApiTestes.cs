using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>Autonomia, ajuste de lotação (a medida do capim), simulador (cenários guardados) e mercado do boi (os avisos da pessoa).</summary>
[Collection(ColecaoApi.Nome)]
public sealed class AutonomiaApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private async Task<HttpClient> VaqueiroAsync(Cenario c)
    {
        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        return await api.EntrarAsync(login);
    }

    [FatoComApi]
    public async Task Autonomia_ELotacao_ComAMedidaDoCapim()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var fazenda = $"/api/v1/fazendas/{c.Fazenda}";

        var autonomia = (await CorpoAsync(await cliente.GetAsync($"{fazenda}/autonomia"))).GetProperty("data");
        Assert.False(string.IsNullOrEmpty(autonomia.GetProperty("frases").GetProperty("comida").GetString()));
        // A resposta curta da tela: um lado para a comida e outro para a água, com o destaque e a situação (cor e ícone)
        var resposta = autonomia.GetProperty("resposta");
        Assert.Equal(["Comida", "Agua"], resposta.EnumerateArray().Select(l => l.GetProperty("tipo").GetString()));
        Assert.All(resposta.EnumerateArray(), l => Assert.False(string.IsNullOrEmpty(l.GetProperty("destaque").GetString())));
        Assert.True(autonomia.GetProperty("podeSimular").GetBoolean());
        Assert.False(string.IsNullOrEmpty(autonomia.GetProperty("resumoDoBalanco").GetString()));
        var doVaqueiro = await VaqueiroAsync(c);
        Assert.False((await CorpoAsync(await doVaqueiro.GetAsync($"{fazenda}/autonomia"))).GetProperty("data").GetProperty("podeSimular").GetBoolean());

        var ate = c.Hoje.AddDays(60).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var rota = $"{fazenda}/lotacao";
        var lotacao = (await CorpoAsync(await cliente.GetAsync($"{rota}?ate={ate}"))).GetProperty("data");
        Assert.Equal(ate, lotacao.GetProperty("ate").GetString());
        Assert.False(string.IsNullOrEmpty(lotacao.GetProperty("resposta").GetProperty("frase").GetString()));
        Assert.Contains(lotacao.GetProperty("pastos").EnumerateArray(), p => p.GetProperty("id").GetGuid() == c.Pasto);

        var errado = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/medidas", new { kg = "-1" }));
        foreach (var campo in new[] { "pasto", "kg", "data" })
            Assert.True(errado.GetProperty("campos").TryGetProperty(campo, out _), errado.ToString());

        var envio = Guid.NewGuid();
        var medida = new { pasto = c.Pasto, kg = "350,5", data = c.Hoje, envio, ate };
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/medidas", medida));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        Assert.Equal($"/fazenda/{c.Fazenda}/lotacao?ate={ate}#capim", gravou.GetProperty("data").GetProperty("link").GetProperty("endereco").GetString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/medidas", medida))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var pasto = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("pastos").EnumerateArray()
            .Single(p => p.GetProperty("id").GetGuid() == c.Pasto);
        Assert.Contains("350,5", pasto.GetProperty("medida").GetString(), StringComparison.Ordinal);
        var medidaId = pasto.GetProperty("medidaId").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/medidas/{medidaId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/medidas/{medidaId}")).StatusCode);

        // A medida do produtor: sem os kg, pede a altura, a cobertura e o estado do capim
        var semAltura = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/medidas", new { pasto = c.Pasto, data = c.Hoje }));
        foreach (var campo in new[] { "altura", "cobertura", "estado" })
            Assert.True(semAltura.GetProperty("campos").TryGetProperty(campo, out _), semAltura.ToString());
        Assert.False(semAltura.GetProperty("campos").TryGetProperty("kg", out _));

        // Na canela, cobrindo metade do chão: de 320 a 1.240 kg por tarefa (a conta usa 320), pelos parâmetros padrão
        var pelaAltura = new { pasto = c.Pasto, data = c.Hoje, envio = Guid.NewGuid(), ate, altura = "canela", cobertura = "metade", estado = "seco" };
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/medidas", pelaAltura))).GetProperty("success").GetBoolean());
        var comAltura = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("pastos").EnumerateArray()
            .Single(p => p.GetProperty("id").GetGuid() == c.Pasto).GetProperty("medida").GetString()!;
        foreach (var trecho in new[] { "1.240", "a conta usa 320", "na canela", "cobre metade do chão", "seco" })
            Assert.Contains(trecho, comAltura, StringComparison.Ordinal);
        // A mesma medida aparece na tela do pasto (o lembrete de 15 dias), com a cobertura e o estado
        var medidaNoPasto = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/areas/{c.Pasto}"))).GetProperty("data")
            .GetProperty("capim").GetProperty("medidas")[0];
        Assert.Equal("Canela", medidaNoPasto.GetProperty("altura").GetString());
        Assert.Equal("Metade", medidaNoPasto.GetProperty("cobertura").GetString());
        Assert.Equal("Seco", medidaNoPasto.GetProperty("estado").GetString());
    }

    [FatoComApi]
    public async Task Simulador_VendaComOFizIsso_EOCenarioGuardado()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/simulador";

        var padrao = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(90, padrao.GetProperty("horizonte").GetInt32());
        Assert.False(padrao.GetProperty("temMudanca").GetBoolean());
        Assert.Equal(JsonValueKind.Null, padrao.GetProperty("resultado").GetProperty("depois").ValueKind);

        var simulado = (await CorpoAsync(await cliente.GetAsync($"{rota}?h=180&vLote={c.Lote}&vAnimais=2&vArroba=300&foco=venda"))).GetProperty("data");
        Assert.Equal(180, simulado.GetProperty("horizonte").GetInt32());
        Assert.True(simulado.GetProperty("focoVenda").GetBoolean());
        Assert.True(simulado.GetProperty("temMudanca").GetBoolean());
        var venda = simulado.GetProperty("resultado").GetProperty("venda");
        Assert.StartsWith("Vender 2 de", venda.GetProperty("titulo").GetString(), StringComparison.Ordinal);
        Assert.Equal($"/lote/{c.Lote}/venda?animais=2&arroba=300", venda.GetProperty("fizIsso").GetProperty("endereco").GetString());
        Assert.Contains($"vLote={c.Lote}", simulado.GetProperty("consulta").GetString(), StringComparison.Ordinal);

        var guardou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/cenarios", new { h = 180, vLote = c.Lote, vAnimais = "2", vArroba = "300" }));
        Assert.True(guardou.GetProperty("success").GetBoolean(), guardou.ToString());
        var guardados = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("guardados");
        var cenario = Assert.Single(guardados.EnumerateArray());
        Assert.StartsWith("Seca de", cenario.GetProperty("resumo").GetString(), StringComparison.Ordinal);
        Assert.StartsWith($"/fazenda/{c.Fazenda}/simulador?h=180", cenario.GetProperty("link").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/cenarios/{cenario.GetProperty("id").GetInt64()}")).StatusCode);
        Assert.Equal(0, (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("guardados").GetArrayLength());

        // Tela de dinheiro: o vaqueiro não abre
        Assert.Equal(HttpStatusCode.NotFound, (await (await VaqueiroAsync(c)).GetAsync(rota)).StatusCode);
    }

    [FatoComApi]
    public async Task Mercado_OsAvisosSaoDaPessoa()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/mercado";

        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.False(tela.GetProperty("avisos").GetProperty("recebendo").GetBoolean());
        Assert.False(string.IsNullOrEmpty(tela.GetProperty("historico").GetProperty("ano").GetString()));

        Assert.False((await CorpoAsync(await cliente.PostAsync($"{rota}/avisos", null))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsync($"{rota}/avisos", null))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var avisos = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("avisos");
        Assert.True(avisos.GetProperty("recebendo").GetBoolean());
        Assert.Equal(c.Hoje.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), avisos.GetProperty("desde").GetString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/avisos")).StatusCode);
        Assert.False((await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("avisos").GetProperty("recebendo").GetBoolean());

        Assert.Equal(HttpStatusCode.NotFound, (await (await VaqueiroAsync(c)).GetAsync(rota)).StatusCode);
    }

    [FatoComApi]
    public async Task Mercado_AMediaDoEstadoDesde2017_SoNoEstadoQueTem()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/mercado";

        // A fazenda é da Bahia: a média de cada mês desde janeiro de 2017 (migração 0119)
        var estado = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("historicoDoEstado");
        Assert.Equal("Média da Bahia desde 2017", estado.GetProperty("titulo").GetString());
        Assert.Equal("Médias mensais do estado: Agrolink", estado.GetProperty("fonte").GetString());
        Assert.Equal("Nesses anos, a arroba costumou ficar mais alta em novembro e dezembro e mais baixa em junho e julho.",
            estado.GetProperty("epoca").GetString());
        var grafico = estado.GetProperty("grafico");
        Assert.Equal("jan 2017", grafico.GetProperty("rotulos")[0].GetString());
        Assert.Equal("2017", grafico.GetProperty("eixo")[0].GetString());
        Assert.Equal("", grafico.GetProperty("eixo")[1].GetString());
        Assert.Equal(154.24m, grafico.GetProperty("precos")[0].GetDecimal());
        var anos = estado.GetProperty("anos").EnumerateArray().ToList();
        // O mais novo primeiro; o mais velho é 2017, com a média do ano da fonte
        Assert.Equal(("2017", "R$ 142"), (anos[^1].GetProperty("anoTexto").GetString(), anos[^1].GetProperty("preco").GetString()));
        Assert.True(anos[0].GetProperty("ano").GetProperty("ano").GetInt32() > anos[1].GetProperty("ano").GetProperty("ano").GetInt32());

        // Fazenda de um estado sem a média dos meses: o bloco não vem
        await using (var conexao = await api.Fabrica.AbrirAsync())
            await conexao.ExecuteAsync("UPDATE fazenda SET uf = 'PE' WHERE id = @id", new { id = c.Fazenda });
        var semEstado = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("historicoDoEstado");
        Assert.Equal(JsonValueKind.Null, semEstado.ValueKind);
    }
}
