using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Api.Infrastructure.Planta;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// A planta do projeto na obra de curral: mandar (só curral, só foto ou PDF de verdade), a leitura em segundo plano, a
/// conferência do servidor, "Está certo" (as peças vão para o mapa da obra), ler de novo depois de uma falha, e quem
/// pode (o de fora não acha, o suporte deixa trilha). As rotas de gravação também passam pelo RotasDeGravacaoTestes.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PlantaDaObraApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static MultipartFormDataContent Arquivo(byte[] conteudo, string tipo, string nome = "planta.jpg", Guid? envio = null)
    {
        var arquivo = new ByteArrayContent(conteudo);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue(tipo);
        var formulario = new MultipartFormDataContent { { arquivo, "arquivo", nome } };
        if (envio is not null) formulario.Add(new StringContent(envio.ToString()!), "envio");
        return formulario;
    }

    private async Task<(Cenario C, HttpClient Cliente, string Rota)> CurralAsync()
    {
        var c = await Cenario.MontarAsync(api);
        var curral = await new RepositorioMelhorias(api.Fabrica).CriarAsync(c.Fazenda, TipoMelhoria.Curral, "Curral novo", c.Dono, null);
        return (c, await api.EntrarAsync(c.LoginDono), $"/api/v1/fazendas/{c.Fazenda}/melhorias/{curral}");
    }

    /// <summary>Pergunta até a planta sair de "lendo" (a leitura é em segundo plano).</summary>
    private static async Task<JsonElement> EsperarLeituraAsync(HttpClient cliente, string rota)
    {
        for (var i = 0; i < 100; i++)
        {
            var planta = (await CorpoAsync(await cliente.GetAsync($"{rota}/planta"))).GetProperty("data");
            if (planta.GetProperty("situacao").GetString() != "lendo") return planta;
            await Task.Delay(100);
        }
        throw new TimeoutException("A planta não saiu de lendo.");
    }

    [FatoComApi]
    public async Task MandarLerConferirEPorNoMapa()
    {
        var (_, cliente, rota) = await CurralAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{rota}/planta")).StatusCode);
        var mapa = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("mapa");
        Assert.True(mapa.GetProperty("lerPlanta").GetBoolean());
        Assert.Equal(JsonValueKind.Null, mapa.GetProperty("planta").ValueKind);

        var envio = Guid.NewGuid();
        var mandou = await CorpoAsync(await cliente.PostAsync($"{rota}/planta", Arquivo(LeitorDePlantaDeTeste.Jpeg(), "image/jpeg", envio: envio)));
        Assert.True(mandou.GetProperty("success").GetBoolean(), mandou.ToString());
        // O mesmo envio de novo não guarda outra
        var deNovo = await CorpoAsync(await cliente.PostAsync($"{rota}/planta", Arquivo(LeitorDePlantaDeTeste.Jpeg(), "image/jpeg", envio: envio)));
        Assert.True(deNovo.GetProperty("data").GetProperty("jaRegistrado").GetBoolean(), deNovo.ToString());

        var planta = await EsperarLeituraAsync(cliente, rota);
        Assert.Equal("lida", planta.GetProperty("situacao").GetString());
        Assert.Equal(15, planta.GetProperty("leitura").GetProperty("recintos").GetArrayLength());
        var conferencia = planta.GetProperty("conferencia");
        Assert.Contains(conferencia.GetProperty("areas").EnumerateArray(), a => a.GetProperty("recintoId").GetString() == "curral_01" && !a.GetProperty("confere").GetBoolean());
        Assert.True(conferencia.GetProperty("pontos").GetArrayLength() > 0);
        var pecas = planta.GetProperty("modeloPronto").GetProperty("pecas");
        Assert.Contains(pecas.EnumerateArray(), p => p.GetProperty("modelo").GetString() == "curral" && p.GetProperty("rotulo").GetString() == "Remanga 01");
        Assert.Equal("planta.jpg", planta.GetProperty("nomeArquivo").GetString());
        var arquivo = await cliente.GetAsync(planta.GetProperty("linkArquivo").GetString());
        Assert.Equal("image/jpeg", arquivo.Content.Headers.ContentType?.MediaType);

        // Antes de conferir, o mapa não tem as peças da planta
        Assert.Equal(JsonValueKind.Null, (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("mapa").GetProperty("modeloDaPlanta").ValueKind);
        var conferiu = await CorpoAsync(await cliente.PutAsync($"{rota}/planta/conferida", null));
        Assert.True(conferiu.GetProperty("success").GetBoolean(), conferiu.ToString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsync($"{rota}/planta/conferida", null)).StatusCode);
        mapa = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("mapa");
        Assert.Equal("conferida", mapa.GetProperty("planta").GetString());
        Assert.Equal("planta", mapa.GetProperty("modeloDaPlanta").GetProperty("valor").GetString());

        // Mandar outra troca a que valia
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"{rota}/planta", Arquivo("%PDF-1.7 teste"u8.ToArray(), "application/pdf", "planta.pdf"))).StatusCode);
        planta = await EsperarLeituraAsync(cliente, rota);
        Assert.Equal("planta.pdf", planta.GetProperty("nomeArquivo").GetString());
        Assert.Equal("lida", planta.GetProperty("situacao").GetString());
    }

    [FatoComApi]
    public async Task SoCurral_SoFotoOuPdfDeVerdade()
    {
        var (c, cliente, rota) = await CurralAsync();
        var vazio = await CorpoAsync(await cliente.PostAsync($"{rota}/planta", new MultipartFormDataContent { { new StringContent(Guid.NewGuid().ToString()), "envio" } }));
        Assert.True(vazio.GetProperty("campos").TryGetProperty("arquivo", out _), vazio.ToString());
        var texto = await CorpoAsync(await cliente.PostAsync($"{rota}/planta", Arquivo("oi"u8.ToArray(), "text/plain", "planta.txt")));
        Assert.True(texto.GetProperty("campos").TryGetProperty("arquivo", out _), texto.ToString());
        // Diz que é JPEG, mas não é
        var falso = await CorpoAsync(await cliente.PostAsync($"{rota}/planta", Arquivo("não é foto"u8.ToArray(), "image/jpeg")));
        Assert.True(falso.GetProperty("campos").TryGetProperty("arquivo", out _), falso.ToString());
        // Foto acima de 5 MB
        var grande = new byte[6 * 1024 * 1024];
        LeitorDePlantaDeTeste.Jpeg().CopyTo(grande, 0);
        var muito = await CorpoAsync(await cliente.PostAsync($"{rota}/planta", Arquivo(grande, "image/jpeg")));
        Assert.Contains("5 MB", muito.GetProperty("campos").GetProperty("arquivo").GetString(), StringComparison.Ordinal);

        // A obra da balança não tem planta
        var balanca = $"/api/v1/fazendas/{c.Fazenda}/melhorias/{c.Melhoria}";
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PostAsync($"{balanca}/planta", Arquivo(LeitorDePlantaDeTeste.Jpeg(), "image/jpeg"))).StatusCode);
        Assert.False((await CorpoAsync(await cliente.GetAsync(balanca))).GetProperty("data").GetProperty("mapa").GetProperty("lerPlanta").GetBoolean());

        // Quem é de outra fazenda não acha
        var outro = await Cenario.MontarAsync(api);
        var deFora = await api.EntrarAsync(outro.LoginDono);
        Assert.Equal(HttpStatusCode.NotFound, (await deFora.GetAsync($"{rota}/planta")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await deFora.GetAsync($"{rota}/planta/arquivo")).StatusCode);
    }

    [FatoComApi]
    public async Task FalhaMostraOPorQue_ELerDeNovo()
    {
        var (_, cliente, rota) = await CurralAsync();
        api.Planta.Proximos.Enqueue(ResultadoDaLeitura.Falhou(FalhaPlanta.NaoEntendida));
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"{rota}/planta", Arquivo(LeitorDePlantaDeTeste.Jpeg(), "image/jpeg"))).StatusCode);
        var planta = await EsperarLeituraAsync(cliente, rota);
        Assert.Equal("falhou", planta.GetProperty("situacao").GetString());
        Assert.StartsWith("Não deu para ler esta planta", planta.GetProperty("falha").GetString(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, planta.GetProperty("leitura").ValueKind);
        // Não dá para conferir o que não foi lido
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsync($"{rota}/planta/conferida", null)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"{rota}/planta/ler-de-novo", null)).StatusCode);
        Assert.Equal("lida", (await EsperarLeituraAsync(cliente, rota)).GetProperty("situacao").GetString());
    }

    [FatoComApi]
    public async Task FalhaPassageira_TentaDeNovo()
    {
        var (_, cliente, rota) = await CurralAsync();
        Jobs.LeituraDePlantas.Espera = TimeSpan.FromMilliseconds(50);
        api.Planta.Proximos.Enqueue(ResultadoDaLeitura.Falhou(FalhaPlanta.Indisponivel, passageira: true));
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"{rota}/planta", Arquivo(LeitorDePlantaDeTeste.Jpeg(), "image/jpeg"))).StatusCode);
        Assert.Equal("lida", (await EsperarLeituraAsync(cliente, rota)).GetProperty("situacao").GetString());
    }

    [FatoComApi]
    public async Task Suporte_MandaEConfere_VaiParaATrilha()
    {
        var (c, _, rota) = await CurralAsync();
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var cliente = await api.EntrarAsync(suporte);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"{rota}/planta", Arquivo(LeitorDePlantaDeTeste.Jpeg(), "image/jpeg"))).StatusCode);
        await EsperarLeituraAsync(cliente, rota);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsync($"{rota}/planta/conferida", null)).StatusCode);
        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono })).ToList();
        Assert.Contains(trilha, t => t.Contains("mandou a planta de uma obra", StringComparison.Ordinal));
        Assert.Contains(trilha, t => t.Contains("conferiu a planta de uma obra", StringComparison.Ordinal));
    }
}
