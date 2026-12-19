using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Tests;

/// <summary>
/// Crédito: a tela com a escolha do produtor, os documentos marcados, os relatórios do CAR aceitos, os agentes de crédito
/// que veem os dados (só o dono autoriza e tira) e as respostas pelo sino (relatório do CAR e pedido de dados).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class CreditoApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static readonly string[] SoChuva = ["chuva"];

    private static string Texto(long id) => id.ToString(CultureInfo.InvariantCulture);

    [FatoComApi]
    public async Task Tela_MarcarEDesmarcarDocumento_RelatorioDoCarEAberturas_VaqueiroNaoAbre()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/credito";

        var tela = (await CorpoAsync(await cliente.GetAsync($"{rota}?perfil=familiar&objetivo=nao_existe"))).GetProperty("data");
        Assert.True(tela.GetProperty("filtrado").GetBoolean());
        Assert.Equal("Familiar", tela.GetProperty("guia").GetProperty("perfil").GetString());
        Assert.Equal($"/fazenda/{c.Fazenda}/credito/documentos?perfil=familiar", tela.GetProperty("links").GetProperty("documentos").GetString());
        Assert.Contains(tela.GetProperty("relatoriosCar").EnumerateArray(), r => r.GetProperty("id").GetInt64() == c.RelatorioCar);
        var autorizada = Assert.Single(tela.GetProperty("autorizacoes").EnumerateArray());
        Assert.True(autorizada.GetProperty("podeTirar").GetBoolean());
        Assert.True(tela.GetProperty("podeAutorizar").GetBoolean());
        Assert.NotEmpty(tela.GetProperty("textos").GetProperty("passos").EnumerateArray());

        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PutAsJsonAsync($"{rota}/documentos/nao_existe", new { situacao = "tenho" })).StatusCode);
        var semSituacao = await CorpoAsync(await cliente.PutAsJsonAsync($"{rota}/documentos/car", new { situacao = "talvez" }));
        Assert.True(semSituacao.GetProperty("campos").TryGetProperty("situacao", out _), semSituacao.ToString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/documentos/car", new { situacao = "tenho" })).StatusCode);
        var marcado = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("lista");
        Assert.Equal("Tenho", marcado.GetProperty("estados").GetProperty("car").GetProperty("marca").GetProperty("situacao").GetString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/documentos/car")).StatusCode);
        var desmarcado = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("lista");
        Assert.Equal(JsonValueKind.Null, desmarcado.GetProperty("estados").GetProperty("car").GetProperty("marca").ValueKind);

        var car = (await CorpoAsync(await cliente.GetAsync($"{rota}/car/{c.RelatorioCar}"))).GetProperty("data");
        Assert.True(car.GetProperty("podeTirar").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, car.GetProperty("tela").GetProperty("relatorio").ValueKind);
        var aberturas = (await CorpoAsync(await cliente.GetAsync($"{rota}/dados/{c.AutorizacaoDados}"))).GetProperty("data");
        Assert.Empty(aberturas.GetProperty("aberturas").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{rota}/dados/{c.AutorizacaoDados + 1000}")).StatusCode);

        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        Assert.Equal(HttpStatusCode.NotFound, (await (await api.EntrarAsync(login)).GetAsync(rota)).StatusCode);
    }

    [FatoComApi]
    public async Task Agente_AutorizarETirar_SoODono_ETirarORelatorioDoCar()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/credito";
        var (_, loginAgente) = await api.PessoaAsync(Perfil.Credito);
        var (_, loginProdutor) = await api.PessoaAsync();

        var naoAgente = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/autorizacoes", new { celularAgente = loginProdutor, partes = SoChuva }));
        Assert.True(naoAgente.GetProperty("campos").TryGetProperty("celularAgente", out _), naoAgente.ToString());
        var semPartes = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/autorizacoes", new { celularAgente = loginAgente, partes = Array.Empty<string>() }));
        Assert.True(semPartes.GetProperty("campos").TryGetProperty("partes", out _), semPartes.ToString());

        var (gerente, loginGerente) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, gerente, PapelEquipe.Gerente, c.Dono);
        var doGerente = await api.EntrarAsync(loginGerente);
        var pedido = new { celularAgente = loginAgente, partes = new[] { ServicoAutorizacaoDados.Chave(ParteRetrato.Chuva) }, envio = Guid.NewGuid() };
        Assert.Equal(HttpStatusCode.NotFound, (await doGerente.PostAsJsonAsync($"{rota}/autorizacoes", pedido)).StatusCode);
        Assert.False((await CorpoAsync(await doGerente.GetAsync(rota))).GetProperty("data").GetProperty("podeAutorizar").GetBoolean());

        var autorizou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/autorizacoes", pedido));
        Assert.True(autorizou.GetProperty("success").GetBoolean(), autorizou.ToString());
        var id = autorizou.GetProperty("data").GetProperty("id").GetString();
        Assert.Equal(id, (await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/autorizacoes", pedido))).GetProperty("data").GetProperty("id").GetString());
        Assert.Equal(2, (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("autorizacoes").GetArrayLength());

        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/autorizacoes/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.DeleteAsync($"{rota}/autorizacoes/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await doGerente.DeleteAsync($"{rota}/car/{c.RelatorioCar}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/car/{c.RelatorioCar}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{rota}/car/{c.RelatorioCar}")).StatusCode);
    }

    [FatoComApi]
    public async Task Sino_AceitarRelatorioDoCarEPedidoDeDados_SoQuemRecebeu()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var (tecnico, _) = await api.PessoaAsync(Perfil.Tecnico);
        var (agente, _) = await api.PessoaAsync(Perfil.Credito);
        var (_, loginEstranho) = await api.PessoaAsync();
        var estranho = await api.EntrarAsync(loginEstranho);

        var consulta = await new RepositorioConsultaCar(api.Fabrica).GravarAsync(tecnico,
            new ImovelSicar("BA-2917706-6D5C4B3A2F1E0D9C8B7A6F5E4D3C2B1A", "AT", null, 30, "Jacobina", 2917706, 0.5m, "IRU", null, null,
                """{"type":"Polygon","coordinates":[[[-40.1,-12.1],[-40.09,-12.1],[-40.09,-12.09],[-40.1,-12.09],[-40.1,-12.1]]]}""", "{}"),
            Bioma.Caatinga, new SituacoesConsulta(SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, 2019), [], [],
            new ComplementoConsulta());
        var envios = new RepositorioEnvioCar(api.Fabrica);
        await envios.EnviarAsync(consulta, tecnico, Guid.NewGuid(), c.Dono, null);
        var envio = (await envios.DaConsultaAsync(consulta)).Single().Id;
        var autorizacoes = new RepositorioAutorizacaoDados(api.Fabrica);
        await autorizacoes.PedirAsync(agente, c.Dono, null, null, Guid.NewGuid(), ServicoAutorizacaoDados.PartesPadrao);
        var pedido = (await autorizacoes.AguardandoAsync(c.Dono)).Single().Id;

        var sino = (await CorpoAsync(await cliente.GetAsync("/api/v1/notificacoes"))).GetProperty("data");
        Assert.Contains(sino.GetProperty("relatoriosCar").EnumerateArray(), x => x.GetProperty("id").GetInt64() == envio);

        var rotaCar = $"/api/v1/notificacoes/car/{Texto(envio)}";
        Assert.Equal(HttpStatusCode.NotFound, (await estranho.GetAsync(rotaCar)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await estranho.PostAsJsonAsync($"{rotaCar}/aceitar", new { fazendaId = c.Fazenda })).StatusCode);
        var relatorio = (await CorpoAsync(await cliente.GetAsync(rotaCar))).GetProperty("data");
        Assert.Equal(c.Fazenda, relatorio.GetProperty("fazendaId").GetGuid());
        Assert.Equal("Pessoa de teste", relatorio.GetProperty("enviadoPorNome").GetString());
        var outra = await CorpoAsync(await cliente.PostAsJsonAsync($"{rotaCar}/aceitar", new { fazendaId = Guid.NewGuid() }));
        Assert.True(outra.GetProperty("campos").TryGetProperty("fazendaId", out _), outra.ToString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync($"{rotaCar}/aceitar", new { fazendaId = c.Fazenda })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PostAsync($"{rotaCar}/recusar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync(rotaCar)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/credito/car/{Texto(envio)}")).StatusCode);

        var rotaDados = $"/api/v1/notificacoes/dados/{Texto(pedido)}";
        var aberto = (await CorpoAsync(await cliente.GetAsync(rotaDados))).GetProperty("data");
        Assert.Contains(aberto.GetProperty("partes").EnumerateArray(), p => !p.GetProperty("marcada").GetBoolean());
        Assert.Equal(c.Hoje.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), aberto.GetProperty("pedidoEm").GetString());
        var semPartes = await CorpoAsync(await cliente.PostAsJsonAsync($"{rotaDados}/aceitar", new { fazendaId = c.Fazenda, partes = Array.Empty<string>() }));
        Assert.True(semPartes.GetProperty("campos").TryGetProperty("partes", out _), semPartes.ToString());
        var partes = aberto.GetProperty("partes").EnumerateArray().Where(p => p.GetProperty("marcada").GetBoolean())
            .Select(p => p.GetProperty("chave").GetString()).ToList();
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync($"{rotaDados}/aceitar", new { fazendaId = c.Fazenda, partes })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PostAsync($"{rotaDados}/recusar", null)).StatusCode);
        Assert.Equal(2, (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/credito"))).GetProperty("data")
            .GetProperty("autorizacoes").GetArrayLength());
    }
}
