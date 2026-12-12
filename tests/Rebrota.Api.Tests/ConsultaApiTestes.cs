using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Tests;

/// <summary>
/// Consulta por CAR e pela localização: só técnico, agente de crédito e administrador; "Minhas consultas" com a busca e
/// os selos, a consulta reaproveitada das últimas horas e o ponto marcado na fazenda (só quem marcou age; o administrador vê).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ConsultaApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private FrasesConsultaCar Textos => api.Services.GetRequiredService<Frases>().ConsultaCar;

    /// <summary>Uma consulta gravada direto no banco (sem perguntar às fontes de fora), como a do <see cref="Cenario"/>.</summary>
    private async Task<(Guid Id, string Codigo)> ConsultaAsync(Guid tecnico, string municipio)
    {
        var codigo = "BA-2917706-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        var id = await new RepositorioConsultaCar(api.Fabrica).GravarAsync(tecnico,
            new ImovelSicar(codigo, "AT", null, 25, municipio, 2917706, 0.4m, "IRU", null, null,
                """{"type":"Polygon","coordinates":[[[-40.0,-12.0],[-39.99,-12.0],[-39.99,-11.99],[-40.0,-11.99],[-40.0,-12.0]]]}""", "{}"),
            Bioma.Caatinga, new SituacoesConsulta(SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, 2019), [], [],
            new ComplementoConsulta());
        return (id, codigo);
    }

    [FatoComApi]
    public async Task Consultas_SoProfissional_ListaComBusca_EReaproveitaAConsultaRecente()
    {
        var (_, loginProdutor) = await api.PessoaAsync();
        var produtor = await api.EntrarAsync(loginProdutor);
        Assert.Equal(HttpStatusCode.Forbidden, (await produtor.GetAsync("/api/v1/consulta")).StatusCode);

        var (tecnico, login) = await api.PessoaAsync(Perfil.Tecnico);
        var cliente = await api.EntrarAsync(login);
        var (id, codigo) = await ConsultaAsync(tecnico, "Jacobina");
        await ConsultaAsync(tecnico, "Miguel Calmon");

        var tela = (await CorpoAsync(await cliente.GetAsync("/api/v1/consulta"))).GetProperty("data");
        Assert.Equal(2, tela.GetProperty("total").GetInt32());
        Assert.Equal(Textos.Titulo, tela.GetProperty("textos").GetProperty("titulo").GetString());
        Assert.False(tela.GetProperty("agenteDeCredito").GetBoolean());

        var busca = (await CorpoAsync(await cliente.GetAsync("/api/v1/consulta?busca=Jacobina&filtro=sem"))).GetProperty("data");
        var linha = Assert.Single(busca.GetProperty("consultas").EnumerateArray());
        Assert.Equal(codigo, linha.GetProperty("codigo").GetString());
        Assert.Equal($"/consulta/{id}", linha.GetProperty("link").GetString());
        Assert.Equal("ok", linha.GetProperty("marca").GetString());
        Assert.Contains(linha.GetProperty("selos").EnumerateArray(), s => s.GetProperty("texto").GetString() == Textos.ListaSemDesmatamento);
        Assert.Equal("Jacobina", busca.GetProperty("busca").GetString());

        var errado = await cliente.PostAsJsonAsync("/api/v1/consulta", new { numero = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, errado.StatusCode);
        Assert.True((await CorpoAsync(errado)).GetProperty("campos").TryGetProperty("numero", out _));

        // A mesma consulta das últimas horas: não pergunta às fontes de novo
        var deNovo = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/consulta", new { numero = codigo }))).GetProperty("data");
        Assert.True(deNovo.GetProperty("jaRegistrado").GetBoolean());
        Assert.Equal($"/consulta/{id}", deNovo.GetProperty("link").GetProperty("endereco").GetString());
    }

    [FatoComApi]
    public async Task PontoMarcado_SemCarEmVolta_SoQuemMarcouAge_EOAdministradorVe()
    {
        var (_, login) = await api.PessoaAsync(Perfil.Credito);
        var cliente = await api.EntrarAsync(login);

        var semPonto = await cliente.PostAsJsonAsync("/api/v1/consulta/local", new { envio = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, semPonto.StatusCode);
        Assert.True((await CorpoAsync(semPonto)).GetProperty("campos").TryGetProperty("local", out _));

        // No Piauí o SICAR dos testes não tem imóvel: nenhum CAR em volta
        var envio = Guid.NewGuid();
        var marcado = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var ponto = new { lat = "-7.0800000", lon = "-41.4700000", precisao = "15", marcadoEm = marcado, nota = "Porteira da sede", envio };
        var aviso = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/consulta/local", ponto))).GetProperty("data");
        Assert.Equal(Textos.Local.AvisoNenhum, aviso.GetProperty("titulo").GetString());
        var localId = aviso.GetProperty("id").GetString();
        Assert.Equal($"/consulta/local/{localId}", aviso.GetProperty("link").GetProperty("endereco").GetString());

        var repetido = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/consulta/local", ponto))).GetProperty("data");
        Assert.True(repetido.GetProperty("jaRegistrado").GetBoolean());

        var detalhe = (await CorpoAsync(await cliente.GetAsync($"/api/v1/consulta/local/{localId}"))).GetProperty("data");
        Assert.Equal("Nenhum", detalhe.GetProperty("situacao").GetString());
        Assert.Equal("Porteira da sede", detalhe.GetProperty("nota").GetString());
        Assert.False(string.IsNullOrEmpty(detalhe.GetProperty("nenhum").GetString()));
        Assert.True(detalhe.GetProperty("podeAgir").GetBoolean());

        var escolha = await cliente.PostAsJsonAsync($"/api/v1/consulta/local/{localId}/escolher", new { codigo = "BA-2917706-X" });
        Assert.True((await CorpoAsync(escolha)).GetProperty("campos").TryGetProperty("codigo", out _));

        var (_, loginOutro) = await api.PessoaAsync(Perfil.Tecnico);
        var outro = await api.EntrarAsync(loginOutro);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.GetAsync($"/api/v1/consulta/local/{localId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.PostAsync($"/api/v1/consulta/local/{localId}/buscar", null)).StatusCode);

        var (_, loginAdmin) = await api.PessoaAsync(Perfil.Admin);
        var admin = await api.EntrarAsync(loginAdmin);
        var visto = (await CorpoAsync(await admin.GetAsync($"/api/v1/consulta/local/{localId}"))).GetProperty("data");
        Assert.False(visto.GetProperty("podeAgir").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/v1/consulta/local/{localId}/buscar", null)).StatusCode);
    }
}
