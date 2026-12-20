using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>Os gastos: o mês, os custos fixos (reenvio, versão, parar, excluir), as despesas (já nas contas, diárias), a ida à fazenda com os caminhos e o relatório.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class CustosApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    [FatoComApi]
    public async Task CustoFixo_ReenvioVersaoPararEExcluir()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/custos";

        var mes = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(300, mes.GetProperty("fixos").GetDecimal());
        Assert.Equal(60, mes.GetProperty("deslocamento").GetDecimal());
        Assert.Equal(50, mes.GetProperty("km").GetDecimal());
        Assert.Contains(mes.GetProperty("porTipo").EnumerateArray(), p => p.GetProperty("categoria").GetString() == "Energia");

        var errado = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/fixos", new { valor = "abc", mes = "xx" }));
        Assert.True(errado.GetProperty("campos").TryGetProperty("categoria", out _), errado.ToString());
        Assert.True(errado.GetProperty("campos").TryGetProperty("valor", out _), errado.ToString());

        var envio = Guid.NewGuid();
        var novo = new { categoria = "MaoDeObra", descricao = "Vaqueiro", valor = "1.500", mes = $"{c.Hoje:yyyy-MM}", todoMes = true, envio };
        var lancou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/fixos", novo));
        Assert.False(lancou.GetProperty("data").GetProperty("jaRegistrado").GetBoolean(), lancou.ToString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/fixos", novo))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var aberto = (await CorpoAsync(await cliente.GetAsync($"{rota}/fixos/{c.Custo}"))).GetProperty("data");
        Assert.Equal("300", aberto.GetProperty("valor").GetString());
        var versao = aberto.GetProperty("versao").GetString();
        var correcao = new { categoria = "Energia", descricao = "Conta de luz", valor = "350", mes = aberto.GetProperty("mes").GetString(), todoMes = true, versao };
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/fixos/{c.Custo}", correcao)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync($"{rota}/fixos/{c.Custo}", correcao)).StatusCode);
        Assert.NotEmpty((await CorpoAsync(await cliente.GetAsync($"{rota}/fixos/{c.Custo}"))).GetProperty("data").GetProperty("historico").EnumerateArray());

        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"{rota}/fixos/{c.Custo}/parar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PostAsync($"{rota}/fixos/{c.Custo}/parar", null)).StatusCode);
        Assert.Equal(1, (await CorpoAsync(await cliente.GetAsync($"{rota}/fixos?situacao=parados"))).GetProperty("data").GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/fixos/{c.Custo}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/fixos/{c.Custo}")).StatusCode);
        var excluidos = (await CorpoAsync(await cliente.GetAsync($"{rota}/fixos?situacao=excluidos"))).GetProperty("data");
        Assert.Equal(1, excluidos.GetProperty("total").GetInt32());
        Assert.True((await CorpoAsync(await cliente.GetAsync($"{rota}/fixos/{c.Custo}"))).GetProperty("data").GetProperty("soConsulta").GetBoolean());
    }

    [FatoComApi]
    public async Task Despesa_JaNasContasDiariasEFiltro_VaqueiroNaoVe()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/custos/despesas";

        var nova = (await CorpoAsync(await cliente.GetAsync($"{rota}/nova?lote={c.Lote}&categoria=compras&descricao=Arame"))).GetProperty("data");
        Assert.Equal(c.Lote, nova.GetProperty("lote").GetGuid());
        Assert.Equal("Compras", nova.GetProperty("categoria").GetString());
        Assert.DoesNotContain(nova.GetProperty("categorias").EnumerateArray(), t => t.GetProperty("valor").GetString() == "deslocamento");

        // A vacina de R$ 150 da saúde já entra nas contas: avisa antes de lançar de novo
        var vacina = new { categoria = "Medicamentos", descricao = "Vacina", valor = "150", data = c.Hoje.AddDays(-5), envio = Guid.NewGuid() };
        var aviso = await CorpoAsync(await cliente.PostAsJsonAsync(rota, vacina));
        Assert.True(aviso.GetProperty("campos").TryGetProperty("outroGasto", out _), aviso.ToString());
        // "Ver onde foi lançado": o endereço da saúde, à parte da mensagem
        Assert.Equal($"/fazenda/{c.Fazenda}/saude", aviso.GetProperty("campos").GetProperty("outroGasto.link").GetString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync(rota, vacina))).GetProperty("campos").TryGetProperty("outroGasto", out _));
        var assimMesmo = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { vacina.categoria, vacina.descricao, vacina.valor, vacina.data, vacina.envio, outroGasto = true }));
        Assert.True(assimMesmo.GetProperty("success").GetBoolean(), assimMesmo.ToString());

        // Por diária: os dias vezes a diária dão o valor
        var diarias = await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { categoria = "MaoDeObra", dias = "3", valorDiaria = "100", data = c.Hoje, lote = c.Lote, envio = Guid.NewGuid() }));
        Assert.True(diarias.GetProperty("success").GetBoolean(), diarias.ToString());
        var doLote = (await CorpoAsync(await cliente.GetAsync($"{rota}?lote={c.Lote}"))).GetProperty("data");
        Assert.Equal(380, doLote.GetProperty("soma").GetDecimal());
        Assert.True(doLote.GetProperty("comFiltro").GetBoolean());

        // A ida à fazenda abre só no formulário dela
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{rota}/{c.Ida}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/{c.Ida}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/{c.Despesa}")).StatusCode);
        Assert.Equal(1, (await CorpoAsync(await cliente.GetAsync($"{rota}?excluidas=true"))).GetProperty("data").GetProperty("total").GetInt32());

        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        Assert.Equal(HttpStatusCode.NotFound, (await (await api.EntrarAsync(login)).GetAsync($"/api/v1/fazendas/{c.Fazenda}/custos")).StatusCode);
    }

    [FatoComApi]
    public async Task Ida_CaminhosERelatorio_SuporteNaTrilha()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/custos";

        var nova = (await CorpoAsync(await cliente.GetAsync($"{rota}/deslocamento/nova"))).GetProperty("data");
        Assert.Equal(c.Caminho, nova.GetProperty("caminho").GetInt64());
        Assert.Equal("Carro", nova.GetProperty("meio").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{rota}/deslocamento/{c.Despesa}")).StatusCode);

        // Outro caminho, salvo para as próximas viagens
        var ida = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/deslocamento",
            new { data = c.Hoje, valor = "90", caminho = 0, origem = "Casa da cidade", kmIda = "40", salvarCaminho = true, meio = "Moto", envio = Guid.NewGuid() }));
        Assert.True(ida.GetProperty("success").GetBoolean(), ida.ToString());
        var caminhos = (await CorpoAsync(await cliente.GetAsync($"{rota}/caminhos"))).GetProperty("data").GetProperty("caminhos");
        Assert.Equal(2, caminhos.GetArrayLength());

        var repetido = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/caminhos", new { origem = "casa da cidade", kmIda = "41" }));
        Assert.True(repetido.GetProperty("campos").TryGetProperty("origem", out _), repetido.ToString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/caminhos/{c.Caminho}/lista", new { ativo = false })).StatusCode);
        Assert.False((await CorpoAsync(await cliente.GetAsync($"{rota}/caminhos"))).GetProperty("data").GetProperty("caminhos").EnumerateArray()
            .Single(x => x.GetProperty("id").GetInt64() == c.Caminho).GetProperty("ativo").GetBoolean());

        var relatorio = (await CorpoAsync(await cliente.GetAsync($"{rota}/relatorio"))).GetProperty("data");
        Assert.Equal(12, relatorio.GetProperty("meses").GetArrayLength());
        Assert.Equal(150, relatorio.GetProperty("deslocamento").GetDecimal());
        var planilha = await cliente.GetAsync(relatorio.GetProperty("linkPlanilha").GetString());
        Assert.Equal("text/csv", planilha.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Total do ano", await planilha.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // O relatório em PDF (com os destaques em frases): o arquivo novo a cada pedido, com a fazenda e o ano no nome
        Assert.NotEmpty(relatorio.GetProperty("destaques").EnumerateArray());
        var pdf = await cliente.GetAsync(relatorio.GetProperty("linkPdf").GetString());
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.True(pdf.Headers.CacheControl?.NoStore);
        Assert.Matches(@"^gastos-.+-\d{4}\.pdf$", pdf.Content.Headers.ContentDisposition?.FileNameStar ?? pdf.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.StartsWith("%PDF-", System.Text.Encoding.Latin1.GetString(await pdf.Content.ReadAsByteArrayAsync()), StringComparison.Ordinal);
        // De outra pessoa: 404
        var (_, outro) = await api.PessoaAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await (await api.EntrarAsync(outro)).GetAsync(relatorio.GetProperty("linkPdf").GetString())).StatusCode);

        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var doSuporte = await api.EntrarAsync(suporte);
        Assert.Equal(HttpStatusCode.OK, (await doSuporte.DeleteAsync($"{rota}/deslocamento/{c.Ida}")).StatusCode);
        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono })).ToList();
        Assert.Contains(trilha, t => t.Contains("excluiu uma ida à fazenda", StringComparison.Ordinal));
    }
}
