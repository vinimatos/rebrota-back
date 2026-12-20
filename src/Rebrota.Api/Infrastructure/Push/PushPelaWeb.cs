using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Infrastructure.Push;

/// <summary>
/// Web Push pelo padrão (RFC 8030), sem pacote de fora: cifra o aviso com as chaves do navegador
/// (<see cref="CifraWebPush"/>), assina com a chave VAPID (<see cref="AssinaturaVapid"/>) e entrega ao serviço de push dele,
/// que guarda até o celular ter sinal (<see cref="ConfiguracaoWebPush.HorasGuardado"/>). 404 ou 410: a inscrição acabou.
/// Só manda para os serviços de <see cref="ServicosDePush"/>. Nunca lança.
/// </summary>
public sealed class PushPelaWeb(HttpClient http, AssinaturaVapid vapid, IOptions<ConfiguracaoWebPush> opcoes, ILogger<PushPelaWeb> logger)
    : IEnvioDePush
{
    private readonly ConfiguracaoWebPush _config = opcoes.Value;

    public bool Ligado => true;

    public string? ChavePublica => vapid.ChavePublica;

    public async Task<ResultadoDoPush> MandarAsync(AparelhoPush aparelho, string conteudo, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(aparelho);
        ArgumentNullException.ThrowIfNull(conteudo);
        if (!ServicosDePush.Permitido(aparelho.Endpoint)) return ResultadoDoPush.Falhou;
        var servico = ServicosDePush.Nome(aparelho.Endpoint);
        byte[] corpo;
        try
        {
            corpo = CifraWebPush.Cifrar(Base64Url.DecodeFromChars(aparelho.P256dh), Base64Url.DecodeFromChars(aparelho.Auth),
                Encoding.UTF8.GetBytes(conteudo));
        }
        catch (Exception erro) when (erro is FormatException or ArgumentException or CryptographicException)
        {
            // Chaves do navegador que não servem para cifrar (o cadastro confere, mas não custa)
            logger.PushFalhou(servico, erro);
            return ResultadoDoPush.Falhou;
        }

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
        limite.CancelAfter(TimeSpan.FromSeconds(_config.SegundosLimite));
        try
        {
            var endereco = new Uri(aparelho.Endpoint);
            using var pedido = new HttpRequestMessage(HttpMethod.Post, endereco) { Content = new ByteArrayContent(corpo) };
            pedido.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            pedido.Content.Headers.ContentEncoding.Add("aes128gcm");
            pedido.Headers.TryAddWithoutValidation("TTL", (_config.HorasGuardado * 3600).ToString(System.Globalization.CultureInfo.InvariantCulture));
            pedido.Headers.TryAddWithoutValidation("Authorization", vapid.Autorizacao(endereco));
            using var resposta = await http.SendAsync(pedido, limite.Token);
            if (resposta.IsSuccessStatusCode) return ResultadoDoPush.Entregue;
            if (resposta.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return ResultadoDoPush.Sumiu;
            // O motivo que o serviço dá (a Apple manda {"reason":"BadJwtToken"}), curto, ajuda a achar o que está errado
            var motivo = await resposta.Content.ReadAsStringAsync(limite.Token);
            logger.PushRecusado(servico, (int)resposta.StatusCode, motivo.Length > 200 ? motivo[..200] : motivo);
            return ResultadoDoPush.Falhou;
        }
        catch (Exception erro) when (!cancelamento.IsCancellationRequested && erro is HttpRequestException or OperationCanceledException)
        {
            logger.PushFalhou(servico, erro);
            return ResultadoDoPush.Falhou;
        }
    }
}
