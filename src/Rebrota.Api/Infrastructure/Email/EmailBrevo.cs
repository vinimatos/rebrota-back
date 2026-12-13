using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Rebrota.Api.Infrastructure.Email;

/// <summary>
/// Envio pela API HTTP da Brevo (<c>POST /v3/smtp/email</c>, chave no cabeçalho <c>api-key</c>), sem o pacote da Brevo.
/// Tempo limite curto (<see cref="ConfiguracaoEmail.SegundosLimite"/>): uma Brevo lenta não prende o login. O endereço de
/// quem recebe vai mascarado no log.
/// </summary>
public sealed class EmailBrevo(HttpClient http, IOptions<ConfiguracaoEmail> opcoes, ILogger<EmailBrevo> logger) : IEnvioDeEmail
{
    private readonly ConfiguracaoEmail _config = opcoes.Value;

    public bool Ligado => _config.Ligado;

    public async Task<bool> EnviarAsync(MensagemDeEmail mensagem, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        if (!Ligado) return false;
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
        limite.CancelAfter(TimeSpan.FromSeconds(_config.SegundosLimite));
        try
        {
            // Corpo inteiro, com Content-Length (sem envio em pedaços)
            var corpo = JsonSerializer.Serialize(new CorpoBrevo(
                new Contato(_config.Remetente, _config.NomeRemetente),
                [new Contato(mensagem.Para, string.IsNullOrWhiteSpace(mensagem.NomePara) ? null : mensagem.NomePara)],
                mensagem.Assunto, mensagem.Html, mensagem.Texto));
            using var pedido = new HttpRequestMessage(HttpMethod.Post, _config.Endereco)
            {
                Content = new StringContent(corpo, Encoding.UTF8, "application/json"),
            };
            pedido.Headers.TryAddWithoutValidation("api-key", _config.BrevoChave);
            pedido.Headers.Accept.ParseAdd("application/json");
            using var resposta = await http.SendAsync(pedido, limite.Token);
            if (resposta.IsSuccessStatusCode) return true;
            if (logger.IsEnabled(LogLevel.Warning)) logger.EmailRecusado(ModelosDeEmail.Mascarar(mensagem.Para), (int)resposta.StatusCode);
            return false;
        }
        catch (Exception erro) when (erro is HttpRequestException or OperationCanceledException or TaskCanceledException)
        {
            if (logger.IsEnabled(LogLevel.Warning)) logger.EmailFalhou(ModelosDeEmail.Mascarar(mensagem.Para), erro);
            return false;
        }
    }

    private sealed record Contato([property: JsonPropertyName("email")] string Email,
        [property: JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Nome);

    private sealed record CorpoBrevo(
        [property: JsonPropertyName("sender")] Contato Remetente,
        [property: JsonPropertyName("to")] Contato[] Para,
        [property: JsonPropertyName("subject")] string Assunto,
        [property: JsonPropertyName("htmlContent")] string Html,
        [property: JsonPropertyName("textContent")] string Texto);
}

/// <summary>Sem a chave da Brevo: nada sai, e o log diz o que teria saído (sem o conteúdo, que pode ter o código).</summary>
public sealed class EmailDesligado(ILogger<EmailDesligado> logger) : IEnvioDeEmail
{
    public bool Ligado => false;

    public Task<bool> EnviarAsync(MensagemDeEmail mensagem, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        // O endereço mascarado só é montado se o log for sair (CA1873)
        if (logger.IsEnabled(LogLevel.Information)) logger.EmailDesligado(ModelosDeEmail.Mascarar(mensagem.Para), mensagem.Assunto);
        return Task.FromResult(false);
    }
}
