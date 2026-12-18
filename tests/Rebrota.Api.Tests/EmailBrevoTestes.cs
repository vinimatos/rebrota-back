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

    [Fact]
    public void Codigo_SoNoCorpo_NuncaNoAssuntoNemNaPrevia()
    {
        var m = Modelos.Codigo("ana@teste.com", "Ana Souza", "483920", 5);

        Assert.Equal(Frases.Padrao.Emails.CodigoAssunto, m.Assunto);
        Assert.DoesNotContain("483920", m.Assunto, StringComparison.Ordinal);
        Assert.DoesNotContain("483920", Previa(m.Html), StringComparison.Ordinal);
        Assert.Contains("Use o código para entrar no Rebrota. Ele vale por 5 minutos.", Previa(m.Html), StringComparison.Ordinal);
        Assert.Contains("<span>483920</span>", m.Html, StringComparison.Ordinal);
        Assert.Contains("Código de acesso: 483920", m.Texto, StringComparison.Ordinal);
        Assert.Contains("Vale por 5 minutos", m.Html, StringComparison.Ordinal);
        Assert.Contains(Frases.Padrao.Emails.CodigoNaoPasse, m.Html, StringComparison.Ordinal);
        // Código não leva botão: ninguém precisa sair do e-mail para usá-lo
        Assert.DoesNotContain("href=", m.Html, StringComparison.Ordinal);
    }

    public static TheoryData<string> Todos => ["codigo", "pedido", "aprovado", "bloqueio", "trocado", "removido", "estoque", "convite"];

    [Theory]
    [MemberData(nameof(Todos))]
    public void TodosOsEmails_SeguemOMesmoPadrao(string qual)
    {
        var m = Montar(Modelos, qual);

        Assert.StartsWith("<!DOCTYPE html><html lang=\"pt-BR\"", m.Html, StringComparison.Ordinal);
        // A marca: o ícone servido pelo app e o nome em texto (aparece mesmo com as imagens bloqueadas)
        Assert.Contains("src=\"https://rebrota.app/img/marca/icone-192.png\"", m.Html, StringComparison.Ordinal);
        Assert.Contains("<h1 ", m.Html, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(Previa(m.Html)));
        // iPhone: sem reformatar, sem transformar número em link, com modo escuro
        Assert.Contains("x-apple-disable-message-reformatting", m.Html, StringComparison.Ordinal);
        Assert.Contains("a[x-apple-data-detectors]", m.Html, StringComparison.Ordinal);
        Assert.Contains("prefers-color-scheme:dark", m.Html, StringComparison.Ordinal);
        Assert.Contains("Olá, Maria!", m.Html, StringComparison.Ordinal);
        Assert.Contains(Frases.Padrao.Emails.Assinatura, m.Html, StringComparison.Ordinal);
        // O convite vai para quem ainda não tem conta: o rodapé diz por que a pessoa recebeu
        var rodape = qual == "convite" ? Frases.Preencher(Frases.Padrao.Emails.ConviteRodape, ("quem", "Joana Souza")) : Frases.Padrao.Emails.Rodape;
        Assert.Contains(rodape, m.Html, StringComparison.Ordinal);
        Assert.Contains(Frases.Padrao.Emails.Assinatura, m.Texto, StringComparison.Ordinal);
        Assert.Contains(rodape, m.Texto, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\{[a-z]+\}", m.Html + m.Assunto + m.Texto);
    }

    [Fact]
    public void Convite_AFazendaNoAssunto_OCodigoSoNoCorpo_EOBotaoLevaOCodigo()
    {
        var m = Modelos.Convite("pedro@teste.com", null, "Joana Souza", "Fazenda <Campo> Formoso", "K7QM-4XTR-9PNC", "17 de janeiro");

        Assert.Equal("Fazenda <Campo> Formoso convidou você para o Rebrota", m.Assunto);
        Assert.Null(m.NomePara);
        Assert.Contains("Olá!", m.Html, StringComparison.Ordinal);
        Assert.Contains("Fazenda &lt;Campo&gt; Formoso", m.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<Campo>", m.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("K7QM", m.Assunto + Previa(m.Html), StringComparison.Ordinal);
        Assert.Contains("Crie o seu acesso com o convite de Joana Souza. Vale até 17 de janeiro.", Previa(m.Html), StringComparison.Ordinal);
        // O código em letra menor que o de acesso (14 caracteres), e o botão já com ele
        Assert.Contains("rb-codigo-longo", m.Html, StringComparison.Ordinal);
        Assert.Contains("<span>K7QM-4XTR-9PNC</span>", m.Html, StringComparison.Ordinal);
        Assert.Contains("href=\"https://rebrota.app/cadastro?convite=K7QM-4XTR-9PNC\"", m.Html, StringComparison.Ordinal);
        Assert.Contains("Use este e-mail (pedro@teste.com) e crie a sua senha.", m.Html, StringComparison.Ordinal);
        Assert.Contains($"{Frases.Padrao.Emails.ConviteBotao}: https://rebrota.app/cadastro?convite=K7QM-4XTR-9PNC", m.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Frases.Padrao.Emails.Rodape, m.Html, StringComparison.Ordinal);

        var semFazenda = Modelos.Convite("pedro@teste.com", "Pedro Alves", "Joana Souza", null, "K7QM-4XTR-9PNC", "17 de janeiro");
        Assert.Equal("Joana Souza convidou você para o Rebrota", semFazenda.Assunto);
        Assert.Contains("Olá, Pedro!", semFazenda.Html, StringComparison.Ordinal);
        Assert.Equal("Pedro Alves", semFazenda.NomePara);
    }

    [Fact]
    public void Aprovado_TemOsPassos_OBotao_EOEnderecoPorExtenso()
    {
        var m = Modelos.AcessoAprovado("maria@teste.com", "Maria");

        Assert.Contains(Frases.Padrao.Emails.AprovadoPassoEntrar, m.Html, StringComparison.Ordinal);
        Assert.Contains(Frases.Padrao.Emails.AprovadoPassoFazenda, m.Html, StringComparison.Ordinal);
        Assert.Contains($">{Frases.Padrao.Emails.AprovadoBotao}</a>", m.Html, StringComparison.Ordinal);
        Assert.Contains(Frases.Padrao.Emails.LinkAlternativo, m.Html, StringComparison.Ordinal);
        Assert.Contains($"1. {Frases.Padrao.Emails.AprovadoPassoEntrar}", m.Texto, StringComparison.Ordinal);
        Assert.Contains($"{Frases.Padrao.Emails.AprovadoBotao}: https://rebrota.app/", m.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void SemEnderecoDoApp_VaiSemIconeESemBotao_MasComONome()
    {
        var semApp = new ModelosDeEmail(Frases.Padrao, Options.Create(new ConfiguracaoEmail { BrevoChave = "x" }));
        var m = semApp.AcessoAprovado("maria@teste.com", "Maria");

        Assert.DoesNotContain("<img", m.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=", m.Html, StringComparison.Ordinal);
        Assert.Contains(">Rebrota</td>", m.Html, StringComparison.Ordinal);
    }

    private static MensagemDeEmail Montar(ModelosDeEmail modelos, string qual)
    {
        var aviso = new Rebrota.Core.Dominio.NovaNotificacao(Rebrota.Core.Dominio.TipoNotificacao.Estoque, "a", new DateOnly(2026, 12, 13),
            "Boi Forte: o estoque acaba em cerca de 9 dias", "Deve ter cerca de 270 kg.", "/fazenda/7d0c3e1a-0000-4000-8000-000000000001/estoque");
        return qual switch
        {
            "codigo" => modelos.Codigo("maria@teste.com", "Maria", "123456", 5),
            "pedido" => modelos.PedidoRecebido("maria@teste.com", "Maria"),
            "aprovado" => modelos.AcessoAprovado("maria@teste.com", "Maria"),
            "bloqueio" => modelos.Bloqueio("maria@teste.com", "Maria", 5, 15),
            "trocado" => modelos.EmailTrocado("maria@teste.com", "Maria", "jo***@gmail.com"),
            "removido" => modelos.EmailTrocado("maria@teste.com", "Maria", null),
            "convite" => modelos.Convite("maria@teste.com", "Maria", "Joana Souza", "Fazenda Campo Formoso", "K7QM-4XTR-9PNC", "17 de janeiro"),
            _ => modelos.AvisosDoEstoque("maria@teste.com", "Maria", "Fazenda Boa Vista", [aviso]),
        };
    }

    /// <summary>A prévia escondida (a linha da caixa de entrada), sem o enchimento invisível.</summary>
    private static string Previa(string html)
    {
        var inicio = html.IndexOf("<div style=\"display:none", StringComparison.Ordinal);
        var corpo = html[(html.IndexOf('>', inicio) + 1)..html.IndexOf("</div>", inicio, StringComparison.Ordinal)];
        return corpo[..corpo.IndexOf("&#847;", StringComparison.Ordinal)];
    }
}
