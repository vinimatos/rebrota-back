using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.Extensions.Options;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Infrastructure.Email;

/// <summary>
/// Os e-mails do Rebrota: as frases vêm de <c>emails</c> no frases.pt-BR.json; aqui só o desenho (HTML simples, com
/// estilo na própria tag, que é o que os leitores de e-mail aceitam) e o texto puro. Todo valor que vem da pessoa (o
/// nome) entra escapado.
/// </summary>
public sealed class ModelosDeEmail(Frases frases, IOptions<ConfiguracaoEmail> opcoes)
{
    private const string Verde = "#3f772d";
    private FrasesEmails Textos => frases.Emails;

    public MensagemDeEmail Codigo(string para, string nome, string codigo, int minutos) =>
        Montar(para, nome, Frases.Preencher(Textos.CodigoAssunto, ("codigo", codigo)),
            [Frases.Preencher(Textos.CodigoTexto, ("minutos", minutos))], destaque: codigo, aviso: Textos.CodigoAviso, botao: false);

    public MensagemDeEmail PedidoRecebido(string para, string nome) =>
        Montar(para, nome, Textos.PedidoAssunto, [Textos.PedidoTexto], destaque: null, aviso: null, botao: false);

    public MensagemDeEmail AcessoAprovado(string para, string nome) =>
        Montar(para, nome, Textos.AprovadoAssunto, [Textos.AprovadoTexto], destaque: null, aviso: null, botao: true);

    public MensagemDeEmail Bloqueio(string para, string nome, int tentativas, int minutos) =>
        Montar(para, nome, Textos.BloqueioAssunto, [Frases.Preencher(Textos.BloqueioTexto, ("tentativas", tentativas), ("minutos", minutos))],
            destaque: null, aviso: Textos.BloqueioAviso, botao: false);

    /// <summary>Para o e-mail antigo: a conta passou a usar outro (mascarado) ou ficou sem e-mail (<paramref name="novoMascarado"/> nulo).</summary>
    public MensagemDeEmail EmailTrocado(string para, string nome, string? novoMascarado) =>
        Montar(para, nome, Textos.EmailTrocadoAssunto,
            [novoMascarado is null ? Textos.EmailRemovidoTexto : Frases.Preencher(Textos.EmailTrocadoTexto, ("email", novoMascarado))],
            destaque: null, aviso: Textos.EmailTrocadoAviso, botao: false);

    /// <summary>
    /// Os avisos do estoque de uma fazenda que acabaram de chegar ao sino: um parágrafo por aviso (o título e a conta),
    /// como parar e o botão que abre a tela do estoque.
    /// </summary>
    public MensagemDeEmail AvisosDoEstoque(string para, string nome, string fazenda, IReadOnlyList<NovaNotificacao> avisos)
    {
        ArgumentNullException.ThrowIfNull(avisos);
        var t = frases.Estoque;
        var assunto = avisos.Count == 1
            ? Frases.Preencher(t.AvisoEmailAssunto, ("fazenda", fazenda), ("titulo", avisos[0].Titulo))
            : Frases.Preencher(t.AvisoEmailAssuntoVarios, ("fazenda", fazenda), ("n", avisos.Count));
        return Montar(para, nome, assunto, [.. avisos.Select(a => $"{a.Titulo}. {a.Texto}")], destaque: null, aviso: t.AvisoEmailComoParar,
            botao: true, caminho: avisos[0].Link);
    }

    /// <summary>"jo***@gmail.com": o bastante para a pessoa reconhecer (e para achar no log), sem expor o endereço.</summary>
    public static string Mascarar(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        var arroba = email.IndexOf('@', StringComparison.Ordinal);
        if (arroba <= 0) return "***";
        var nome = email[..arroba];
        return $"{nome[..Math.Min(2, nome.Length)]}***{email[arroba..]}";
    }

    /// <summary>"Maria" de "Maria das Dores Souza": o e-mail fala com a pessoa pelo primeiro nome.</summary>
    public static string PrimeiroNome(string nome)
    {
        var limpo = nome.Trim();
        var espaco = limpo.IndexOf(' ', StringComparison.Ordinal);
        return espaco > 0 ? limpo[..espaco] : limpo;
    }

    /// <param name="caminho">Com o botão: a tela que ele abre, dentro do app ("/fazenda/.../estoque"; nulo: o início).</param>
    private MensagemDeEmail Montar(string para, string nome, string assunto, IReadOnlyList<string> paragrafos, string? destaque, string? aviso,
        bool botao, string? caminho = null)
    {
        var ola = Frases.Preencher(Textos.Ola, ("nome", PrimeiroNome(nome)));
        var link = botao && Uri.TryCreate(opcoes.Value.EnderecoDoApp, UriKind.Absolute, out var endereco)
                   && endereco.Scheme == Uri.UriSchemeHttps
            ? caminho is ['/', not '/', ..] && Uri.TryCreate(endereco, caminho, out var tela) ? tela.ToString() : endereco.ToString()
            : null;

        var texto = new StringBuilder().AppendLine(ola).AppendLine();
        foreach (var p in paragrafos) texto.AppendLine(p).AppendLine();
        if (destaque is not null) texto.AppendLine(destaque).AppendLine();
        if (aviso is not null) texto.AppendLine(aviso).AppendLine();
        if (link is not null) texto.Append(Textos.Abrir).Append(": ").AppendLine(link).AppendLine();
        texto.AppendLine("--").Append(Textos.Rodape);

        var html = new StringBuilder();
        html.Append("<!DOCTYPE html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">")
            .Append("<title>").Append(H(assunto)).Append("</title></head>")
            .Append("<body style=\"margin:0;padding:0;background:#f3f5f1;font-family:Arial,Helvetica,sans-serif;color:#1f2a1c\">")
            .Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"background:#f3f5f1;padding:24px 12px\"><tr><td align=\"center\">")
            .Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"max-width:520px;background:#ffffff;border-radius:12px;overflow:hidden\">")
            .Append("<tr><td style=\"background:").Append(Verde).Append(";padding:18px 24px;color:#ffffff;font-size:20px;font-weight:bold\">Rebrota</td></tr>")
            .Append("<tr><td style=\"padding:24px;font-size:16px;line-height:1.5\">")
            .Append("<p style=\"margin:0 0 16px\">").Append(H(ola)).Append("</p>");
        foreach (var p in paragrafos) html.Append("<p style=\"margin:0 0 16px\">").Append(H(p)).Append("</p>");
        if (destaque is not null)
            html.Append("<p style=\"margin:8px 0 24px;text-align:center;font-size:32px;font-weight:bold;letter-spacing:8px;color:").Append(Verde).Append("\">")
                .Append(H(destaque)).Append("</p>");
        if (aviso is not null) html.Append("<p style=\"margin:0 0 16px;color:#5b6657;font-size:14px\">").Append(H(aviso)).Append("</p>");
        if (link is not null)
            html.Append("<p style=\"margin:8px 0 16px\">")
                .Append("<a href=\"").Append(H(link)).Append("\" style=\"display:inline-block;background:").Append(Verde)
                .Append(";color:#ffffff;text-decoration:none;padding:12px 20px;border-radius:8px;font-weight:bold\">")
                .Append(H(Textos.Abrir)).Append("</a></p>");
        html.Append("</td></tr>")
            .Append("<tr><td style=\"padding:16px 24px;border-top:1px solid #e3e8df;color:#5b6657;font-size:12px\">").Append(H(Textos.Rodape)).Append("</td></tr>")
            .Append("</table></td></tr></table></body></html>");

        return new MensagemDeEmail(para, nome.Trim(), assunto, html.ToString(), texto.ToString());
    }

    // Escapa o que é HTML (< > & " '), mas deixa os acentos como estão (o e-mail vai em UTF-8)
    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);

    private static string H(string valor) => Html.Encode(valor);
}
