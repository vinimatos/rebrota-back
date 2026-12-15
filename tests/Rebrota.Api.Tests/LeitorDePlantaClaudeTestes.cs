using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Rebrota.Api.Infrastructure.Planta;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// O pedido à API do Claude e a leitura da resposta aos pedaços, sem rede: o corpo (modelo, formato garantido, outro
/// modelo na recusa), os cabeçalhos, a resposta normal, a recusa, a troca de modelo no meio, o corte e a sobrecarga.
/// </summary>
public sealed class LeitorDePlantaClaudeTestes
{
    private static readonly ConfiguracaoLeituraDePlanta Config = new() { Chave = "chave-de-teste" };

    private static string Sse(params object[] eventos) =>
        string.Concat(eventos.Select(e => $"event: x\ndata: {JsonSerializer.Serialize(e)}\n\n"));

    private static object Texto(string texto) => new { type = "content_block_delta", index = 0, delta = new { type = "text_delta", text = texto } };
    private static object Parada(string motivo) => new { type = "message_delta", delta = new { stop_reason = motivo } };
    private static object Inicio(string modelo) => new { type = "message_start", message = new { model = modelo } };

    private static Task<ResultadoDaLeitura> LerAsync(string sse) =>
        LeitorDePlantaClaude.LerRespostaAsync(new MemoryStream(Encoding.UTF8.GetBytes(sse)), NullLogger.Instance, CancellationToken.None);

    [Fact]
    public void Corpo_FormatoGarantidoEOutroModeloNaRecusa()
    {
        var corpo = LeitorDePlantaClaude.Corpo(Config, "application/pdf", "%PDF"u8.ToArray());
        Assert.Equal("claude-opus-5-5", (string?)corpo["model"]);
        Assert.True((bool?)corpo["stream"]);
        Assert.Equal("default", (string?)corpo["fallbacks"]);
        Assert.Equal("high", (string?)corpo["output_config"]!["effort"]);
        Assert.Equal("json_schema", (string?)corpo["output_config"]!["format"]!["type"]);
        Assert.NotNull(corpo["output_config"]!["format"]!["schema"]!["properties"]!["recintos"]);
        Assert.Contains("plantas baixas", (string?)corpo["system"], StringComparison.Ordinal);
        var arquivo = corpo["messages"]![0]!["content"]![0]!;
        Assert.Equal("document", (string?)arquivo["type"]);
        Assert.Equal("application/pdf", (string?)arquivo["source"]!["media_type"]);
        // Sem temperatura nem pensamento desligado (a versão da API recusa)
        Assert.Null(corpo["temperature"]);
        Assert.Null(corpo["thinking"]);
        Assert.Equal("image", (string?)LeitorDePlantaClaude.Corpo(Config, "image/png", [1])["messages"]![0]!["content"]![0]!["type"]);
    }

    [Fact]
    public void Esquema_TodoObjetoFechadoETodoCampoObrigatorio()
    {
        var esquema = LeitorDePlantaClaude.Corpo(Config, "image/png", [1])["output_config"]!["format"]!["schema"]!;
        void Conferir(JsonNode? no, string caminho)
        {
            if (no is JsonObject objeto)
            {
                if ((string?)objeto["type"] == "object")
                {
                    Assert.False((bool?)objeto["additionalProperties"] ?? true, $"{caminho} aceita campo a mais");
                    var obrigatorios = objeto["required"]!.AsArray().Select(r => (string?)r).ToHashSet();
                    foreach (var p in objeto["properties"]!.AsObject()) Assert.Contains(p.Key, obrigatorios);
                }
                Assert.Null(objeto["anyOf"]);
                Assert.Null(objeto["oneOf"]);
                foreach (var p in objeto) Conferir(p.Value, $"{caminho}.{p.Key}");
            }
            else if (no is JsonArray lista)
                foreach (var item in lista) Conferir(item, caminho);
        }
        Conferir(esquema, "$");
    }

    [Fact]
    public async Task Resposta_JuntaOsPedacos()
    {
        var json = LeitorDePlantaDeTeste.Exemplo;
        var meio = json.Length / 2;
        var r = await LerAsync(Sse(Inicio("claude-opus-5-5"), Texto(json[..meio]), Texto(json[meio..]), Parada("end_turn")));
        Assert.Null(r.Falha);
        Assert.Equal("claude-opus-5-5", r.Modelo);
        Assert.NotNull(LeituraDaPlanta.Ler(r.Json));
    }

    [Fact]
    public async Task Resposta_TrocaDeModeloNoMeio_ValeODepois()
    {
        var json = LeitorDePlantaDeTeste.Exemplo;
        var troca = new { type = "content_block_start", index = 1, content_block = new { type = "fallback", from = new { model = "a" }, to = new { model = "b" } } };
        var r = await LerAsync(Sse(Inicio("a"), Texto("{\"cabecalho\": {"), troca, Texto(json), Parada("end_turn")));
        Assert.Equal("b", r.Modelo);
        Assert.NotNull(LeituraDaPlanta.Ler(r.Json));
    }

    [Theory]
    [InlineData("refusal", FalhaPlanta.Recusada, false)]
    [InlineData("max_tokens", FalhaPlanta.NaoEntendida, false)]
    [InlineData("end_turn", FalhaPlanta.NaoEntendida, false)]
    public async Task Resposta_QueNaoServe(string parada, FalhaPlanta falha, bool passageira)
    {
        var r = await LerAsync(Sse(Inicio("claude-opus-5-5"), Texto("{\"cabecalho\":"), Parada(parada)));
        Assert.Equal(falha, r.Falha);
        Assert.Equal(passageira, r.Passageira);
    }

    [Fact]
    public async Task Resposta_SobrecargaOuConexaoCaida_TentaDeNovo()
    {
        var sobrecarga = await LerAsync(Sse(Inicio("x"), new { type = "error", error = new { type = "overloaded_error", message = "..." } }));
        Assert.True(sobrecarga.Passageira);
        var caiu = await LerAsync(Sse(Inicio("x"), Texto("{")));
        Assert.True(caiu.Passageira);
    }

    private sealed class Servidor(HttpStatusCode status, string corpo) : HttpMessageHandler
    {
        public HttpRequestMessage? Pedido { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedido = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(corpo) });
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, true, FalhaPlanta.Indisponivel)]
    [InlineData((HttpStatusCode)529, true, FalhaPlanta.Indisponivel)]
    [InlineData(HttpStatusCode.Unauthorized, false, FalhaPlanta.Indisponivel)]
    [InlineData(HttpStatusCode.BadRequest, false, FalhaPlanta.NaoEntendida)]
    public async Task Status_DizSeTentaDeNovo(HttpStatusCode status, bool passageira, FalhaPlanta falha)
    {
        var servidor = new Servidor(status, "{\"type\":\"error\",\"error\":{\"type\":\"x\"}}");
        var leitor = new LeitorDePlantaClaude(new HttpClient(servidor), Options.Create(Config), NullLogger<LeitorDePlantaClaude>.Instance);
        var r = await leitor.LerAsync("image/jpeg", [1, 2, 3], CancellationToken.None);
        Assert.Equal(falha, r.Falha);
        Assert.Equal(passageira, r.Passageira);
        var pedido = servidor.Pedido!;
        Assert.Equal("chave-de-teste", pedido.Headers.GetValues("x-api-key").Single());
        Assert.Equal(LeitorDePlantaClaude.Versao, pedido.Headers.GetValues("anthropic-version").Single());
        Assert.Equal(LeitorDePlantaClaude.BetaDoOutroModelo, pedido.Headers.GetValues("anthropic-beta").Single());
    }

    [Fact]
    public async Task SemChave_NaoChama()
    {
        var servidor = new Servidor(HttpStatusCode.OK, "");
        var leitor = new LeitorDePlantaClaude(new HttpClient(servidor), Options.Create(new ConfiguracaoLeituraDePlanta()), NullLogger<LeitorDePlantaClaude>.Instance);
        Assert.False(leitor.Ligado);
        Assert.Equal(FalhaPlanta.Indisponivel, (await leitor.LerAsync("image/jpeg", [1], CancellationToken.None)).Falha);
        Assert.Null(servidor.Pedido);
    }
}
