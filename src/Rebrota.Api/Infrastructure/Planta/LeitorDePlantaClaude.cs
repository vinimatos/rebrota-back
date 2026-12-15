using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Infrastructure.Planta;

/// <summary>
/// Lê a planta com a API de mensagens do Claude (pedido HTTP direto, sem pacote): a foto ou o PDF vai junto com as
/// instruções (<c>prompt-planta.md</c>) e a resposta vem no formato garantido (<c>esquema-planta.json</c>, em
/// <c>output_config.format</c>). A resposta vem aos pedaços (streaming), porque a leitura de uma planta leva minutos.
/// <list type="bullet">
/// <item>Recusa dos filtros de segurança: a própria API tenta outro modelo (<c>fallbacks: "default"</c>); se todos
/// recusarem, fica <see cref="FalhaPlanta.Recusada"/>.</item>
/// <item>Sobrecarga, limite de pedidos, rede ou tempo esgotado: <see cref="FalhaPlanta.Indisponivel"/>, passageira (a
/// rotina tenta de novo).</item>
/// <item>Resposta cortada, que não abre ou pedido recusado pela API (imagem ilegível): <see cref="FalhaPlanta.NaoEntendida"/>.</item>
/// </list>
/// </summary>
public sealed class LeitorDePlantaClaude(HttpClient http, IOptions<ConfiguracaoLeituraDePlanta> opcoes, ILogger<LeitorDePlantaClaude> logger)
    : ILeitorDePlanta
{
    public const string Versao = "2026-10-21";
    public const string BetaDoOutroModelo = "server-side-fallback-2026-07-01";

    private const string Pedido = "Leia esta planta baixa de curral e devolva o modelo no formato pedido. Só medidas da planta: o que não der " +
        "para ler com certeza vai para as incertezas.";

    private static readonly Lazy<string> Instrucoes = new(() => Recurso("prompt-planta.md"));
    private static readonly Lazy<JsonNode> Esquema = new(() => JsonNode.Parse(Recurso("esquema-planta.json"))!);

    private readonly ConfiguracaoLeituraDePlanta _config = opcoes.Value;

    public bool Ligado => _config.Ligado;

    public async Task<ResultadoDaLeitura> LerAsync(string tipo, byte[] conteudo, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        if (!Ligado) return ResultadoDaLeitura.Falhou(FalhaPlanta.Indisponivel);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
        limite.CancelAfter(TimeSpan.FromMinutes(_config.MinutosLimite));
        try
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Post, _config.Endereco)
            {
                Content = new StringContent(Corpo(_config, tipo, conteudo).ToJsonString(), Encoding.UTF8, "application/json"),
            };
            pedido.Headers.TryAddWithoutValidation("x-api-key", _config.Chave);
            pedido.Headers.TryAddWithoutValidation("anthropic-version", Versao);
            pedido.Headers.TryAddWithoutValidation("anthropic-beta", BetaDoOutroModelo);
            pedido.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            using var resposta = await http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, limite.Token);
            if (!resposta.IsSuccessStatusCode)
            {
                var corpo = await resposta.Content.ReadAsStringAsync(limite.Token);
                var status = (int)resposta.StatusCode;
                if (logger.IsEnabled(LogLevel.Warning)) logger.PlantaRecusadaPelaApi(status, TipoDoErro(corpo));
                return status is 408 or 409 or 429 or >= 500
                    ? ResultadoDaLeitura.Falhou(FalhaPlanta.Indisponivel, passageira: true)
                    : status is 401 or 402 or 403 or 404
                        ? ResultadoDaLeitura.Falhou(FalhaPlanta.Indisponivel)
                        : ResultadoDaLeitura.Falhou(FalhaPlanta.NaoEntendida);
            }
            await using var fluxo = await resposta.Content.ReadAsStreamAsync(limite.Token);
            return await LerRespostaAsync(fluxo, logger, limite.Token);
        }
        catch (Exception erro) when (erro is HttpRequestException or OperationCanceledException or IOException && !cancelamento.IsCancellationRequested)
        {
            logger.PlantaSemResposta(erro);
            return ResultadoDaLeitura.Falhou(FalhaPlanta.Indisponivel, passageira: true);
        }
    }

    /// <summary>O corpo do pedido: modelo, instruções, a planta e o formato da resposta.</summary>
    public static JsonObject Corpo(ConfiguracaoLeituraDePlanta config, string tipo, byte[] conteudo)
    {
        ArgumentNullException.ThrowIfNull(config);
        var arquivo = new JsonObject
        {
            ["type"] = tipo == "application/pdf" ? "document" : "image",
            ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = tipo, ["data"] = Convert.ToBase64String(conteudo) },
        };
        return new JsonObject
        {
            ["model"] = config.Modelo,
            ["max_tokens"] = config.MaximoDeTokens,
            ["stream"] = true,
            ["system"] = Instrucoes.Value,
            ["messages"] = new JsonArray(new JsonObject
            {
                ["role"] = "user",
                ["content"] = new JsonArray(arquivo, new JsonObject { ["type"] = "text", ["text"] = Pedido }),
            }),
            ["output_config"] = new JsonObject
            {
                ["effort"] = config.Esforco,
                ["format"] = new JsonObject { ["type"] = "json_schema", ["schema"] = Esquema.Value.DeepClone() },
            },
            // Recusa dos filtros: a API refaz no modelo que recomenda para o motivo
            ["fallbacks"] = "default",
        };
    }

    /// <summary>
    /// Lê os eventos da resposta: junta o texto, guarda o modelo que respondeu e o motivo da parada. Quando um modelo
    /// recusa no meio e outro continua, um bloco <c>fallback</c> marca a troca: vale o texto depois dele (ou o texto todo,
    /// se o outro modelo continuou de onde o primeiro parou).
    /// </summary>
    public static async Task<ResultadoDaLeitura> LerRespostaAsync(Stream fluxo, ILogger logger, CancellationToken cancelamento)
    {
        using var leitor = new StreamReader(fluxo, Encoding.UTF8);
        var texto = new StringBuilder();
        var depoisDaTroca = -1;
        string? modelo = null, parada = null;
        while (await leitor.ReadLineAsync(cancelamento) is { } linha)
        {
            if (!linha.StartsWith("data:", StringComparison.Ordinal)) continue;
            JsonNode? evento;
            try { evento = JsonNode.Parse(linha.AsSpan(5).Trim().ToString()); }
            catch (JsonException) { continue; }
            var tipoDoBloco = (string?)evento?["content_block"]?["type"];
            var tipoDoPedaco = (string?)evento?["delta"]?["type"];
            switch ((string?)evento?["type"])
            {
                case "message_start":
                    modelo = (string?)evento!["message"]?["model"] ?? modelo;
                    break;
                case "content_block_start" when tipoDoBloco == "fallback":
                    depoisDaTroca = texto.Length;
                    modelo = (string?)evento["content_block"]?["to"]?["model"] ?? modelo;
                    break;
                case "content_block_delta" when tipoDoPedaco == "text_delta":
                    texto.Append((string?)evento["delta"]?["text"]);
                    break;
                case "message_delta":
                    parada = (string?)evento["delta"]?["stop_reason"] ?? parada;
                    break;
                case "error":
                    var tipoErro = (string?)evento["error"]?["type"];
                    if (logger.IsEnabled(LogLevel.Warning)) logger.PlantaRecusadaPelaApi(200, tipoErro ?? "");
                    return ResultadoDaLeitura.Falhou(FalhaPlanta.Indisponivel, passageira: tipoErro is "overloaded_error" or "api_error" or "rate_limit_error");
            }
        }

        switch (parada)
        {
            case "refusal":
                return ResultadoDaLeitura.Falhou(FalhaPlanta.Recusada);
            case "end_turn":
                var todo = texto.ToString();
                string[] candidatos = depoisDaTroca >= 0 ? [todo[depoisDaTroca..], todo] : [todo];
                foreach (var json in candidatos)
                    if (LeituraDaPlanta.Ler(json) is not null) return ResultadoDaLeitura.Lida(json.Trim(), modelo);
                if (logger.IsEnabled(LogLevel.Warning)) logger.PlantaNaoAbriu(parada, texto.Length);
                return ResultadoDaLeitura.Falhou(FalhaPlanta.NaoEntendida);
            case null:
                // A conexão caiu antes do fim
                return ResultadoDaLeitura.Falhou(FalhaPlanta.Indisponivel, passageira: true);
            default:
                if (logger.IsEnabled(LogLevel.Warning)) logger.PlantaNaoAbriu(parada, texto.Length);
                return ResultadoDaLeitura.Falhou(FalhaPlanta.NaoEntendida);
        }
    }

    /// <summary>Só o tipo do erro, para o log (a mensagem pode trazer pedaço do pedido).</summary>
    private static string TipoDoErro(string corpo)
    {
        try { return (string?)JsonNode.Parse(corpo)?["error"]?["type"] ?? ""; }
        catch (JsonException) { return ""; }
    }

    private static string Recurso(string nome)
    {
        using var fluxo = typeof(LeitorDePlantaClaude).Assembly.GetManifestResourceStream($"Rebrota.Planta.{nome}")
            ?? throw new InvalidOperationException($"Falta {nome} na API.");
        using var leitor = new StreamReader(fluxo, Encoding.UTF8);
        return leitor.ReadToEnd();
    }
}
