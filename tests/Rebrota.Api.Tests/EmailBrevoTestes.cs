using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Tests;

/// <summary>O envio pela Brevo sem a Brevo: o pedido que sai (endereço, chave, corpo) e a falha que não lança.</summary>
public sealed class EmailBrevoTestes
{
    private sealed class Servidor(HttpStatusCode status, bool cair = false) : HttpMessageHandler
    {
        public HttpRequestMessage? Pedido { get; private set; }
        public string? Corpo { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (cair) throw new HttpRequestException("sem conexão");
            Pedido = request;
            Corpo = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent("{\"messageId\":\"<x@brevo>\"}") };
        }
    }

    private static readonly ConfiguracaoEmail Config = new() { BrevoChave = "chave-de-teste", EnderecoDoApp = "https://rebrota.app" };

    private static EmailBrevo Brevo(Servidor servidor) =>
        new(new HttpClient(servidor), Options.Create(Config), NullLogger<EmailBrevo>.Instance);

    private static ModelosDeEmail Modelos => new(Frases.Padrao, Options.Create(Config));

    [Fact]
    public async Task Envia_ComAChaveNoCabecalho_EOCorpoDaApi()
    {
        var servidor = new Servidor(HttpStatusCode.Created);
        var saiu = await Brevo(servidor).EnviarAsync(Modelos.AcessoAprovado("maria@teste.com", "Maria <b>das</b> Dores"));

        Assert.True(saiu);
        Assert.Equal("https://api.brevo.com/v3/smtp/email", servidor.Pedido!.RequestUri!.ToString());
        Assert.Equal("chave-de-teste", Assert.Single(servidor.Pedido.Headers.GetValues("api-key")));
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(servidor.Corpo!), servidor.Pedido.Content!.Headers.ContentLength);
        var corpo = JsonDocument.Parse(servidor.Corpo!).RootElement;
        Assert.Equal("nao-responda@rebrota.app", corpo.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal("Rebrota", corpo.GetProperty("sender").GetProperty("name").GetString());
        Assert.Equal("maria@teste.com", corpo.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal(Frases.Padrao.Emails.AprovadoAssunto, corpo.GetProperty("subject").GetString());
        var html = corpo.GetProperty("htmlContent").GetString()!;
        // O nome entra escapado; o botão leva ao app
        Assert.Contains("Olá, Maria!", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>das</b>", html, StringComparison.Ordinal);
        Assert.Contains("href=\"https://rebrota.app/\"", html, StringComparison.Ordinal);
        Assert.Contains("https://rebrota.app", corpo.GetProperty("textContent").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Recusado_OuSemConexao_DevolveFalsoSemLancar()
    {
        Assert.False(await Brevo(new Servidor(HttpStatusCode.Unauthorized)).EnviarAsync(Modelos.PedidoRecebido("a@b.com", "Ana")));
        Assert.False(await Brevo(new Servidor(HttpStatusCode.OK, cair: true)).EnviarAsync(Modelos.PedidoRecebido("a@b.com", "Ana")));
        var desligada = new EmailBrevo(new HttpClient(new Servidor(HttpStatusCode.OK)), Options.Create(new ConfiguracaoEmail()), NullLogger<EmailBrevo>.Instance);
        Assert.False(desligada.Ligado);
        Assert.False(await desligada.EnviarAsync(Modelos.PedidoRecebido("a@b.com", "Ana")));
    }

    [Theory]
    [InlineData("joana@gmail.com", "jo***@gmail.com")]
    [InlineData("j@x.com", "j***@x.com")]
    [InlineData("sem-arroba", "***")]
    public void Mascarar(string email, string esperado) => Assert.Equal(esperado, ModelosDeEmail.Mascarar(email));

    [Fact]
    public void AvisosDoEstoque_UmParagrafoPorAviso_EOBotaoAbreOEstoque()
    {
        var fazenda = Guid.Parse("7d0c3e1a-0000-4000-8000-000000000001");
        var link = $"/fazenda/{fazenda}/estoque";
        var hoje = new DateOnly(2026, 12, 13);
        var um = new Rebrota.Core.Dominio.NovaNotificacao(Rebrota.Core.Dominio.TipoNotificacao.Estoque, "a", hoje,
            "Boi Forte: o estoque acaba em cerca de 9 dias", "Deve ter cerca de 270 kg.", link);
        var dois = um with { Chave = "b", Titulo = "Boi Forte: confira a validade da compra", Texto = "Vence em 20 de dezembro." };

        var sozinho = Modelos.AvisosDoEstoque("maria@teste.com", "Maria", "Fazenda <Boa> Vista", [um]);
        Assert.Equal("Estoque da Fazenda <Boa> Vista: Boi Forte: o estoque acaba em cerca de 9 dias", sozinho.Assunto);
        Assert.Contains($"href=\"https://rebrota.app{link}\"", sozinho.Html, StringComparison.Ordinal);
        Assert.Contains("Boi Forte: o estoque acaba em cerca de 9 dias. Deve ter cerca de 270 kg.", sozinho.Texto, StringComparison.Ordinal);
        Assert.Contains(Frases.Padrao.Estoque.AvisoEmailComoParar, sozinho.Texto, StringComparison.Ordinal);

        var juntos = Modelos.AvisosDoEstoque("maria@teste.com", "Maria", "Fazenda Boa Vista", [um, dois]);
        Assert.Equal("Estoque da Fazenda Boa Vista: 2 avisos", juntos.Assunto);
        Assert.Contains("Vence em 20 de dezembro.", juntos.Html, StringComparison.Ordinal);
    }
}
