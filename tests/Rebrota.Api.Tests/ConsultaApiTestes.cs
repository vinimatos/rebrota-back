using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rebrota.Api.Infrastructure;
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

    [FatoComApi]
    public async Task Relatorio_EnviarRetirar_Anotar_EPedirOsDados()
    {
        var (_, loginProdutor) = await api.PessoaAsync();
        var (agente, login) = await api.PessoaAsync(Perfil.TecnicoCredito);
        var cliente = await api.EntrarAsync(login);
        var (id, codigo) = await ConsultaAsync(agente, "Jacobina");
        var rota = $"/api/v1/consulta/{id}";

        var relatorio = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(codigo, relatorio.GetProperty("relatorio").GetProperty("consulta").GetProperty("codigo").GetString());
        Assert.True(relatorio.GetProperty("podeEnviar").GetBoolean());
        Assert.True(relatorio.GetProperty("podePedirDados").GetBoolean());
        Assert.Equal(JsonValueKind.Object, relatorio.GetProperty("mapa").ValueKind);

        var (_, loginOutro) = await api.PessoaAsync(Perfil.Tecnico);
        var outro = await api.EntrarAsync(loginOutro);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.GetAsync(rota)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.PostAsJsonAsync($"{rota}/envios", new { celular = loginProdutor })).StatusCode);
        var (_, loginAdmin) = await api.PessoaAsync(Perfil.Admin);
        var admin = await api.EntrarAsync(loginAdmin);
        Assert.False((await CorpoAsync(await admin.GetAsync(rota))).GetProperty("data").GetProperty("podeEnviar").GetBoolean());

        // Enviar ao produtor pelo celular; de novo, já está com ele
        var semProdutor = await cliente.PostAsJsonAsync($"{rota}/envios", new { celular = "71900000000" });
        Assert.Equal(Textos.ErroSemProdutor, (await CorpoAsync(semProdutor)).GetProperty("campos").GetProperty("celular").GetString());
        var enviado = (await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/envios", new { celular = loginProdutor, envio = Guid.NewGuid() })))
            .GetProperty("data");
        Assert.Equal(Textos.Enviado, enviado.GetProperty("titulo").GetString());
        var deNovo = (await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/envios", new { celular = loginProdutor, envio = Guid.NewGuid() })))
            .GetProperty("data");
        Assert.True(deNovo.GetProperty("jaRegistrado").GetBoolean());

        var envio = Assert.Single((await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("envios").EnumerateArray());
        Assert.Equal("aguardando", envio.GetProperty("selo").GetProperty("codigo").GetString());
        Assert.True(envio.GetProperty("podeRetirar").GetBoolean());
        var envioId = envio.GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/envios/{envioId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.DeleteAsync($"{rota}/envios/{envioId}")).StatusCode);

        // Anotação com foto; o mesmo envio não grava duas vezes
        var vazia = await cliente.PostAsync($"{rota}/notas", new MultipartFormDataContent());
        Assert.Equal(HttpStatusCode.BadRequest, vazia.StatusCode);
        var envioNota = Guid.NewGuid().ToString();
        MultipartFormDataContent Nota()
        {
            var foto = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 1, 2, 3]);
            foto.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            return new MultipartFormDataContent { { new StringContent("Cerca nova na divisa"), "texto" }, { new StringContent(envioNota), "envio" }, { foto, "foto", "cerca.png" } };
        }
        var salva = (await CorpoAsync(await cliente.PostAsync($"{rota}/notas", Nota()))).GetProperty("data");
        Assert.False(salva.GetProperty("jaRegistrado").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsync($"{rota}/notas", Nota()))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var nota = Assert.Single((await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("notas").EnumerateArray());
        Assert.Equal("Cerca nova na divisa", nota.GetProperty("texto").GetString());
        var foto = await cliente.GetAsync(nota.GetProperty("foto").GetString());
        Assert.Equal("image/png", foto.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.GetAsync(nota.GetProperty("foto").GetString())).StatusCode);

        // Pedir para ver os dados: só o agente de crédito que consultou
        var pedido = (await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/pedidos-de-dados", new { celular = loginProdutor, envio = Guid.NewGuid() })))
            .GetProperty("data");
        Assert.Equal(Textos.Dados.Pedido, pedido.GetProperty("titulo").GetString());
        var pedidos = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("pedidosDados");
        Assert.Equal("Aguardando", Assert.Single(pedidos.EnumerateArray()).GetProperty("situacao").GetString());

        var (tecnico, loginTecnico) = await api.PessoaAsync(Perfil.Tecnico);
        var soTecnico = await api.EntrarAsync(loginTecnico);
        var (doTecnico, _) = await ConsultaAsync(tecnico, "Jacobina");
        Assert.Equal(HttpStatusCode.NotFound,
            (await soTecnico.PostAsJsonAsync($"/api/v1/consulta/{doTecnico}/pedidos-de-dados", new { celular = loginProdutor })).StatusCode);
    }

    [FatoComApi]
    public async Task FazendasQueAutorizaram_Retrato_DesistirEPedirDeNovo()
    {
        var (dono, _) = await api.PessoaAsync();
        var (fazenda, _, _) = await api.FazendaAsync(dono);
        var (agente, login) = await api.PessoaAsync(Perfil.Credito);
        // O "hoje" da Bahia, como o banco confere o aceite: das 21h às 24h na Bahia o dia em UTC já é o seguinte
        var hoje = api.Services.GetRequiredService<Relogio>().Hoje;
        var autorizacao = await new RepositorioAutorizacaoDados(api.Fabrica).AutorizarAsync(dono, fazenda, agente, ServicoAutorizacaoDados.PartesPadrao,
            ServicoAutorizacaoDados.ValidaAte(hoje), Guid.NewGuid());
        var cliente = await api.EntrarAsync(login);

        var lista = (await CorpoAsync(await cliente.GetAsync("/api/v1/consulta/fazendas"))).GetProperty("data");
        var linha = Assert.Single(lista.GetProperty("valendo").EnumerateArray());
        Assert.Equal("Fazenda Boa Vista", linha.GetProperty("fazenda").GetString());
        Assert.Equal($"/consulta/fazenda/{autorizacao}", linha.GetProperty("retrato").GetString());
        Assert.True(linha.GetProperty("podeDesistir").GetBoolean());
        Assert.False(linha.GetProperty("podePedirDeNovo").GetBoolean());

        var retrato = (await CorpoAsync(await cliente.GetAsync($"/api/v1/consulta/fazendas/{autorizacao}"))).GetProperty("data");
        Assert.Equal("Fazenda Boa Vista", retrato.GetProperty("fazenda").GetProperty("nome").GetString());
        Assert.Equal(ServicoAutorizacaoDados.PartesPadrao.Count, retrato.GetProperty("partes").GetArrayLength());
        Assert.False(retrato.GetProperty("peloAdministrador").GetBoolean());
        // A abertura fica registrada para o produtor ver
        Assert.NotEmpty(await new RepositorioAutorizacaoDados(api.Fabrica).LeiturasAsync(autorizacao));

        var (_, loginOutro) = await api.PessoaAsync(Perfil.Credito);
        var outro = await api.EntrarAsync(loginOutro);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.GetAsync($"/api/v1/consulta/fazendas/{autorizacao}")).StatusCode);
        // Desistir da autorização de outro agente não muda nada (o banco só desiste das dele)
        Assert.Equal(HttpStatusCode.Conflict, (await outro.PostAsync($"/api/v1/consulta/fazendas/{autorizacao}/desistir", null)).StatusCode);
        var (_, loginTecnico) = await api.PessoaAsync(Perfil.Tecnico);
        Assert.Equal(HttpStatusCode.NotFound, (await (await api.EntrarAsync(loginTecnico)).GetAsync("/api/v1/consulta/fazendas")).StatusCode);
        var (_, loginAdmin) = await api.PessoaAsync(Perfil.Admin);
        var peloAdmin = (await CorpoAsync(await (await api.EntrarAsync(loginAdmin)).GetAsync($"/api/v1/consulta/fazendas/{autorizacao}"))).GetProperty("data");
        Assert.True(peloAdmin.GetProperty("peloAdministrador").GetBoolean());

        Assert.Equal(Textos.Dados.Desistido, (await CorpoAsync(await cliente.PostAsync($"/api/v1/consulta/fazendas/{autorizacao}/desistir", null)))
            .GetProperty("data").GetProperty("titulo").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PostAsync($"/api/v1/consulta/fazendas/{autorizacao}/desistir", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"/api/v1/consulta/fazendas/{autorizacao}")).StatusCode);

        var tirada = Assert.Single((await CorpoAsync(await cliente.GetAsync("/api/v1/consulta/fazendas"))).GetProperty("data").GetProperty("outros").EnumerateArray());
        Assert.Equal("Tirada", tirada.GetProperty("situacao").GetString());
        Assert.True(tirada.GetProperty("podePedirDeNovo").GetBoolean());
        var deNovo = await cliente.PostAsJsonAsync($"/api/v1/consulta/fazendas/{autorizacao}/pedir-de-novo", new { envio = Guid.NewGuid() });
        var corpo = await CorpoAsync(deNovo);
        Assert.True(deNovo.StatusCode == HttpStatusCode.OK, corpo.ToString());
        Assert.Equal(Textos.Dados.Pedido, corpo.GetProperty("data").GetProperty("titulo").GetString());
    }
}
