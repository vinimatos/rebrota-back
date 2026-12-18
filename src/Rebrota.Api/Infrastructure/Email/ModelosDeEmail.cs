using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.Extensions.Options;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Infrastructure.Email;

/// <summary>
/// Os e-mails do Rebrota: as frases vêm de <c>emails</c> no frases.pt-BR.json; aqui só o desenho, igual para todos
/// (veja <c>docs/emails.md</c>): prévia escondida, marca, título, saudação, o conteúdo (caixa do código, passos ou
/// avisos), o alerta de segurança, o botão (com o endereço por extenso embaixo), a assinatura e o rodapé. HTML de
/// e-mail: tabelas, estilo na própria tag (o que o Gmail e o Outlook aceitam) e, no &lt;style&gt;, só o celular e o
/// modo escuro (Mail do iPhone e Apple Mail). Todo valor que vem da pessoa (o nome, o nome da fazenda) entra escapado.
/// O código de acesso nunca vai no assunto nem na prévia: só no corpo.
/// </summary>
public sealed class ModelosDeEmail(Frases frases, IOptions<ConfiguracaoEmail> opcoes)
{
    /// <summary>A marca servida pelo app (o mesmo ícone do celular), em PNG: SVG e imagem embutida não abrem no Gmail.</summary>
    public const string CaminhoDaMarca = "/img/marca/icone-192.png";

    private const string Marca = "Rebrota";
    private const string Verde = "#3f772d";
    private const string VerdeEscuro = "#1c3517";
    private const string CorDoTexto = "#1f2a1c";
    private const string Apagado = "#5b6657";
    private const string Fundo = "#f3f5f1";
    private const string Fonte = "-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif";

    private FrasesEmails Textos => frases.Emails;

    public MensagemDeEmail Codigo(string para, string nome, string codigo, int minutos) =>
        Montar(para, nome, new Corpo(Textos.CodigoAssunto, Frases.Preencher(Textos.CodigoPrevia, ("minutos", minutos)), Textos.CodigoTitulo,
            [Frases.Preencher(Textos.CodigoTexto, ("minutos", minutos))])
        {
            Destaque = new Destaque(Textos.CodigoLegenda, codigo, Frases.Preencher(Textos.CodigoValidade, ("minutos", minutos))),
            Nota = Textos.CodigoNaoPasse,
            Alerta = Textos.CodigoAviso,
        });

    public MensagemDeEmail PedidoRecebido(string para, string nome) =>
        Montar(para, nome, new Corpo(Textos.PedidoAssunto, Textos.PedidoPrevia, Textos.PedidoTitulo, [Textos.PedidoTexto]));

    public MensagemDeEmail AcessoAprovado(string para, string nome) =>
        Montar(para, nome, new Corpo(Textos.AprovadoAssunto, Textos.AprovadoPrevia, Textos.AprovadoTitulo, [Textos.AprovadoTexto])
        {
            PassosTitulo = Textos.AprovadoPassosTitulo,
            Passos = [Textos.AprovadoPassoEntrar, Textos.AprovadoPassoFazenda],
            Botao = Textos.AprovadoBotao,
        });

    public MensagemDeEmail Bloqueio(string para, string nome, int tentativas, int minutos) =>
        Montar(para, nome, new Corpo(Textos.BloqueioAssunto, Frases.Preencher(Textos.BloqueioPrevia, ("tentativas", tentativas)), Textos.BloqueioTitulo,
            [Frases.Preencher(Textos.BloqueioTexto, ("tentativas", tentativas), ("minutos", minutos))])
        {
            Alerta = Textos.BloqueioAviso,
        });

    /// <summary>Para o e-mail antigo: a conta passou a usar outro (mascarado) ou ficou sem e-mail (<paramref name="novoMascarado"/> nulo).</summary>
    public MensagemDeEmail EmailTrocado(string para, string nome, string? novoMascarado) =>
        Montar(para, nome, new Corpo(Textos.EmailTrocadoAssunto, Textos.EmailTrocadoPrevia, Textos.EmailTrocadoTitulo,
            [novoMascarado is null ? Textos.EmailRemovidoTexto : Frases.Preencher(Textos.EmailTrocadoTexto, ("email", novoMascarado))])
        {
            Alerta = Textos.EmailTrocadoAviso,
        });

    /// <summary>
    /// Os avisos do estoque de uma fazenda que acabaram de chegar ao sino: um bloco por aviso (o título e a conta), o
    /// botão que abre a tela do estoque e, no rodapé, como parar.
    /// </summary>
    public MensagemDeEmail AvisosDoEstoque(string para, string nome, string fazenda, IReadOnlyList<NovaNotificacao> avisos)
    {
        ArgumentNullException.ThrowIfNull(avisos);
        var t = frases.Estoque;
        var um = avisos.Count == 1;
        var assunto = um
            ? Frases.Preencher(t.AvisoEmailAssunto, ("fazenda", fazenda), ("titulo", avisos[0].Titulo))
            : Frases.Preencher(t.AvisoEmailAssuntoVarios, ("fazenda", fazenda), ("n", avisos.Count));
        var previa = um ? avisos[0].Texto : Frases.Preencher(t.AvisoEmailPreviaVarios, ("fazenda", fazenda), ("n", avisos.Count));
        return Montar(para, nome, new Corpo(assunto, previa, t.AvisoEmailTitulo, [])
        {
            Subtitulo = fazenda,
            Itens = [.. avisos.Select(a => new Item(a.Titulo, a.Texto))],
            Botao = t.AvisoEmailBotao,
            Caminho = avisos[0].Link,
            PorQue = t.AvisoEmailComoParar,
        });
    }

    /// <summary>
    /// O convite de quem já usa o Rebrota (tela "Convidar fazendeiros"): de quem e, se foi em nome de uma fazenda, qual
    /// (no assunto e embaixo do título), o código em destaque, os passos e o botão que abre o "Criar meu acesso" com o
    /// código. O rodapé diz por que a pessoa recebeu (ela não tem conta) e que é só ignorar se não conhece quem convidou.
    /// <paramref name="nome"/> é como quem convidou chamou a pessoa (opcional: sem ele, "Olá!").
    /// </summary>
    public MensagemDeEmail Convite(string para, string? nome, string quem, string? fazenda, string codigo, string validade)
    {
        var assunto = fazenda is null
            ? Frases.Preencher(Textos.ConviteAssunto, ("quem", quem))
            : Frases.Preencher(Textos.ConviteAssuntoFazenda, ("fazenda", fazenda));
        return Montar(para, nome, new Corpo(assunto, Frases.Preencher(Textos.ConvitePrevia, ("quem", quem), ("validade", validade)), Textos.ConviteTitulo,
            [Frases.Preencher(Textos.ConviteTexto, ("quem", quem))])
        {
            Subtitulo = fazenda,
            Destaque = new Destaque(Textos.ConviteLegenda, codigo, Frases.Preencher(Textos.ConviteValidade, ("validade", validade))),
            Nota = Textos.ConviteNota,
            PassosTitulo = Textos.ConvitePassosTitulo,
            Passos = [Textos.ConvitePassoBotao, Frases.Preencher(Textos.ConvitePassoSenha, ("email", para)), Textos.ConvitePassoFazenda],
            Botao = Textos.ConviteBotao,
            Caminho = $"/cadastro?convite={Uri.EscapeDataString(codigo)}",
            Rodape = Frases.Preencher(Textos.ConviteRodape, ("quem", quem)),
        });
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

    /// <summary>O que vai no e-mail, de cima para baixo. Só o assunto, a prévia, o título e os parágrafos são obrigatórios.</summary>
    private sealed record Corpo(string Assunto, string Previa, string Titulo, IReadOnlyList<string> Paragrafos)
    {
        /// <summary>Linha pequena embaixo do título (o nome da fazenda dos avisos).</summary>
        public string? Subtitulo { get; init; }
        /// <summary>A caixa em destaque (o código de acesso).</summary>
        public Destaque? Destaque { get; init; }
        /// <summary>Frase pequena logo abaixo da caixa em destaque.</summary>
        public string? Nota { get; init; }
        public string? PassosTitulo { get; init; }
        public IReadOnlyList<string> Passos { get; init; } = [];
        public IReadOnlyList<Item> Itens { get; init; } = [];
        /// <summary>O alerta de segurança ("se não foi você..."), em caixa amarela.</summary>
        public string? Alerta { get; init; }
        /// <summary>O texto do botão; sem ele (ou sem o endereço do app), o e-mail vai sem botão.</summary>
        public string? Botao { get; init; }
        /// <summary>A tela que o botão abre, dentro do app ("/fazenda/.../estoque"; nulo: o início).</summary>
        public string? Caminho { get; init; }
        /// <summary>Por que a pessoa recebe e como parar, no rodapé (além do rodapé de sempre).</summary>
        public string? PorQue { get; init; }
        /// <summary>No lugar do rodapé de sempre ("porque tem uma conta"), para quem ainda não tem conta (o convite).</summary>
        public string? Rodape { get; init; }
    }

    private sealed record Destaque(string Legenda, string Valor, string Validade);

    private sealed record Item(string Titulo, string Texto);

    private MensagemDeEmail Montar(string para, string? nome, Corpo c)
    {
        var ola = string.IsNullOrWhiteSpace(nome) ? Textos.OlaSemNome : Frases.Preencher(Textos.Ola, ("nome", PrimeiroNome(nome)));
        var app = Uri.TryCreate(opcoes.Value.EnderecoDoApp, UriKind.Absolute, out var endereco) && endereco.Scheme == Uri.UriSchemeHttps
            ? endereco
            : null;
        var link = c.Botao is not null && app is not null
            ? c.Caminho is ['/', not '/', ..] && Uri.TryCreate(app, c.Caminho, out var tela) ? tela.ToString() : app.ToString()
            : null;
        var marca = app is not null && Uri.TryCreate(app, CaminhoDaMarca, out var imagem) ? imagem.ToString() : null;

        return new MensagemDeEmail(para, string.IsNullOrWhiteSpace(nome) ? null : nome.Trim(), c.Assunto, Html(c, ola, link, marca), TextoPuro(c, ola, link));
    }

    /// <summary>A versão sem HTML (quem lê assim, os relógios, a leitura em voz alta): a mesma ordem, sem enfeite.</summary>
    private string TextoPuro(Corpo c, string ola, string? link)
    {
        var t = new StringBuilder().AppendLine(c.Titulo);
        if (c.Subtitulo is not null) t.AppendLine(c.Subtitulo);
        t.AppendLine().AppendLine(ola).AppendLine();
        foreach (var p in c.Paragrafos) t.AppendLine(p).AppendLine();
        if (c.Destaque is { } d) t.Append(d.Legenda).Append(": ").AppendLine(d.Valor).AppendLine(d.Validade).AppendLine();
        if (c.Nota is not null) t.AppendLine(c.Nota).AppendLine();
        if (c.Passos.Count > 0)
        {
            if (c.PassosTitulo is not null) t.AppendLine(c.PassosTitulo);
            for (var i = 0; i < c.Passos.Count; i++) t.Append(i + 1).Append(". ").AppendLine(c.Passos[i]);
            t.AppendLine();
        }
        foreach (var item in c.Itens) t.Append("- ").Append(item.Titulo).Append(". ").AppendLine(item.Texto);
        if (c.Itens.Count > 0) t.AppendLine();
        if (c.Alerta is not null) t.AppendLine(c.Alerta).AppendLine();
        if (link is not null) t.Append(c.Botao).Append(": ").AppendLine(link).AppendLine();
        t.AppendLine(Textos.Despedida).AppendLine(Textos.Assinatura).AppendLine();
        t.AppendLine("--");
        if (c.PorQue is not null) t.AppendLine(c.PorQue);
        return t.Append(c.Rodape ?? Textos.Rodape).ToString();
    }

    private string Html(Corpo c, string ola, string? link, string? marca)
    {
        var h = new StringBuilder(8_000);
        h.Append("<!DOCTYPE html><html lang=\"pt-BR\" xmlns=\"http://www.w3.org/1999/xhtml\"><head>")
            .Append("<meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
            .Append("<meta name=\"x-apple-disable-message-reformatting\">")
            .Append("<meta name=\"format-detection\" content=\"telephone=no,date=no,address=no,email=no,url=no\">")
            .Append("<meta name=\"color-scheme\" content=\"light dark\"><meta name=\"supported-color-schemes\" content=\"light dark\">")
            .Append("<title>").Append(H(c.Assunto)).Append("</title>")
            .Append("<style>").Append(Estilo).Append("</style></head>")
            .Append("<body class=\"rb-fundo\" style=\"margin:0;padding:0;width:100%;background:").Append(Fundo)
            .Append(";-webkit-text-size-adjust:100%;-ms-text-size-adjust:100%\">");

        // Prévia: a linha da caixa de entrada. O enchimento invisível impede o leitor de completar com o corpo (o código)
        h.Append("<div style=\"display:none;max-height:0;max-width:0;overflow:hidden;mso-hide:all;font-size:1px;line-height:1px;opacity:0;color:transparent\">")
            .Append(H(c.Previa)).Append(string.Concat(Enumerable.Repeat("&#847;&zwnj;&nbsp;", 90))).Append("</div>");

        h.Append("<table role=\"presentation\" class=\"rb-fundo\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\" style=\"background:")
            .Append(Fundo).Append("\"><tr><td align=\"center\" class=\"rb-margem\" style=\"padding:32px 16px\">")
            .Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\" style=\"max-width:560px\">");

        // Marca: o ícone (se o app tem endereço) e o nome, que é texto e aparece mesmo com as imagens bloqueadas
        h.Append("<tr><td style=\"padding:0 8px 16px\"><table role=\"presentation\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\"><tr>");
        if (marca is not null)
            h.Append("<td style=\"padding-right:10px;vertical-align:middle\"><img src=\"").Append(H(marca))
                .Append("\" width=\"36\" height=\"36\" alt=\"\" style=\"display:block;border:0;border-radius:9px\"></td>");
        h.Append("<td class=\"rb-marca\" style=\"vertical-align:middle;font-family:").Append(Fonte)
            .Append(";font-size:22px;font-weight:700;letter-spacing:-0.3px;color:").Append(Verde).Append("\">").Append(Marca).Append("</td></tr></table></td></tr>");

        // Cartão
        h.Append("<tr><td class=\"rb-cartao\" style=\"background:#ffffff;border-radius:16px;border-top:4px solid ").Append(Verde)
            .Append(";font-family:").Append(Fonte).Append(";color:").Append(CorDoTexto).Append("\">")
            .Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\"><tr><td class=\"rb-dentro\" style=\"padding:32px 32px 28px\">");

        h.Append("<h1 class=\"rb-texto\" style=\"margin:0 0 ").Append(c.Subtitulo is null ? "20px" : "4px")
            .Append(";font-size:24px;line-height:30px;font-weight:700;color:").Append(CorDoTexto).Append("\">").Append(H(c.Titulo)).Append("</h1>");
        if (c.Subtitulo is not null)
            h.Append("<p class=\"rb-apagado\" style=\"margin:0 0 20px;font-size:15px;line-height:22px;color:").Append(Apagado).Append("\">")
                .Append(H(c.Subtitulo)).Append("</p>");
        Paragrafo(h, ola);
        foreach (var p in c.Paragrafos) Paragrafo(h, p);

        if (c.Destaque is { } d)
            h.Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\" style=\"margin:8px 0 12px\"><tr>")
                .Append("<td align=\"center\" class=\"rb-caixa\" style=\"background:#eef5ea;border:1px solid #d5e6cc;border-radius:12px;padding:20px 12px\">")
                .Append("<p class=\"rb-apagado\" style=\"margin:0 0 6px;font-size:14px;line-height:20px;color:").Append(Apagado).Append("\">").Append(H(d.Legenda)).Append("</p>")
                .Append(d.Valor.Length > 8
                    // O código do convite (14 caracteres) não cabe no tamanho do código de acesso numa tela de 320 px
                    ? "<p class=\"rb-codigo rb-codigo-longo\" style=\"margin:0;font-size:26px;line-height:34px;font-weight:700;letter-spacing:3px;font-family:ui-monospace,SFMono-Regular,Menlo,Consolas,monospace;color:"
                    : "<p class=\"rb-codigo\" style=\"margin:0;font-size:36px;line-height:44px;font-weight:700;letter-spacing:8px;font-variant-numeric:tabular-nums;color:")
                .Append(VerdeEscuro).Append("\"><span>").Append(H(d.Valor)).Append("</span></p>")
                .Append("<p class=\"rb-apagado\" style=\"margin:6px 0 0;font-size:14px;line-height:20px;color:").Append(Apagado).Append("\">").Append(H(d.Validade)).Append("</p>")
                .Append("</td></tr></table>");
        if (c.Nota is not null)
            h.Append("<p class=\"rb-apagado\" style=\"margin:0 0 20px;font-size:14px;line-height:20px;color:").Append(Apagado).Append("\">").Append(H(c.Nota)).Append("</p>");

        if (c.Passos.Count > 0)
        {
            if (c.PassosTitulo is not null)
                h.Append("<p class=\"rb-texto\" style=\"margin:4px 0 12px;font-size:16px;line-height:24px;font-weight:700;color:").Append(CorDoTexto).Append("\">")
                    .Append(H(c.PassosTitulo)).Append("</p>");
            h.Append("<table role=\"presentation\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\" style=\"margin:0 0 20px\">");
            for (var i = 0; i < c.Passos.Count; i++)
                h.Append("<tr><td style=\"padding:0 12px 12px 0;vertical-align:top\"><div style=\"width:28px;height:28px;border-radius:14px;background:")
                    .Append(Verde).Append(";color:#ffffff;font-size:14px;line-height:28px;font-weight:700;text-align:center\">").Append(i + 1).Append("</div></td>")
                    .Append("<td class=\"rb-texto\" style=\"padding:2px 0 12px;vertical-align:top;font-size:16px;line-height:24px;color:").Append(CorDoTexto).Append("\">")
                    .Append(H(c.Passos[i])).Append("</td></tr>");
            h.Append("</table>");
        }

        foreach (var item in c.Itens)
            h.Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\" style=\"margin:0 0 12px\"><tr>")
                .Append("<td class=\"rb-item\" style=\"background:#f6f8f4;border-left:4px solid ").Append(Verde).Append(";border-radius:8px;padding:14px 16px\">")
                .Append("<p class=\"rb-texto\" style=\"margin:0 0 4px;font-size:16px;line-height:22px;font-weight:700;color:").Append(CorDoTexto).Append("\">")
                .Append(H(item.Titulo)).Append("</p>")
                .Append("<p class=\"rb-apagado\" style=\"margin:0;font-size:15px;line-height:22px;color:").Append(Apagado).Append("\">").Append(H(item.Texto)).Append("</p>")
                .Append("</td></tr></table>");
        if (c.Itens.Count > 0) h.Append("<div style=\"height:8px;line-height:8px\">&nbsp;</div>");

        if (c.Alerta is not null)
            h.Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\" style=\"margin:4px 0 20px\"><tr>")
                .Append("<td class=\"rb-alerta\" style=\"background:#fff7e0;border:1px solid #f0d488;border-radius:10px;padding:14px 16px;font-size:14px;line-height:21px;color:#5c4300\">")
                .Append(H(c.Alerta)).Append("</td></tr></table>");

        if (link is not null)
        {
            // Botão de tabela (abre em todo leitor): a área de toque tem 48 px de altura, acima dos 44 pt do iOS
            h.Append("<table role=\"presentation\" class=\"rb-botao\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\" style=\"margin:8px 0 16px\"><tr>")
                .Append("<td align=\"center\" bgcolor=\"").Append(Verde).Append("\" style=\"border-radius:10px;background:").Append(Verde).Append("\">")
                .Append("<a href=\"").Append(H(link)).Append("\" target=\"_blank\" style=\"display:inline-block;padding:13px 28px;font-family:").Append(Fonte)
                .Append(";font-size:16px;line-height:22px;font-weight:700;color:#ffffff;text-decoration:none;border-radius:10px\">")
                .Append(H(c.Botao!)).Append("</a></td></tr></table>")
                .Append("<p class=\"rb-apagado\" style=\"margin:0 0 24px;font-size:13px;line-height:19px;color:").Append(Apagado).Append("\">")
                .Append(H(Textos.LinkAlternativo)).Append("<br><a href=\"").Append(H(link)).Append("\" class=\"rb-link\" style=\"color:").Append(Verde)
                .Append(";word-break:break-all\">").Append(H(link)).Append("</a></p>");
        }

        h.Append("<p class=\"rb-texto\" style=\"margin:8px 0 0;font-size:16px;line-height:24px;color:").Append(CorDoTexto).Append("\">")
            .Append(H(Textos.Despedida)).Append("<br><strong>").Append(H(Textos.Assinatura)).Append("</strong></p>");
        h.Append("</td></tr></table></td></tr>");

        // Rodapé, fora do cartão
        h.Append("<tr><td class=\"rb-apagado\" style=\"padding:24px 16px 0;font-family:").Append(Fonte).Append(";font-size:12px;line-height:18px;color:")
            .Append(Apagado).Append(";text-align:center\">");
        if (c.PorQue is not null) h.Append("<p style=\"margin:0 0 8px\">").Append(H(c.PorQue)).Append("</p>");
        h.Append("<p style=\"margin:0 0 8px\">").Append(H(c.Rodape ?? Textos.Rodape)).Append("</p>")
            .Append("<p class=\"rb-marca\" style=\"margin:0;font-weight:700;color:").Append(Verde).Append("\">").Append(Marca).Append("</p>")
            .Append("</td></tr></table></td></tr></table></body></html>");
        return h.ToString();
    }

    private static void Paragrafo(StringBuilder h, string texto) =>
        h.Append("<p class=\"rb-texto\" style=\"margin:0 0 16px;font-size:16px;line-height:24px;color:").Append(CorDoTexto).Append("\">")
            .Append(H(texto)).Append("</p>");

    /// <summary>
    /// Só o que estilo na tag não resolve: o celular (margens menores, botão da largura toda), os números que o iPhone
    /// transforma em link e o modo escuro (Mail do iPhone e Apple Mail; o Gmail inverte as cores sozinho).
    /// </summary>
    private const string Estilo =
        "a[x-apple-data-detectors]{color:inherit!important;text-decoration:none!important;font-size:inherit!important;" +
        "font-family:inherit!important;font-weight:inherit!important;line-height:inherit!important}" +
        "@media (max-width:600px){.rb-margem{padding:16px 8px!important}.rb-dentro{padding:24px 20px 22px!important}" +
        ".rb-botao{width:100%!important}.rb-botao a{display:block!important}.rb-codigo{font-size:32px!important;letter-spacing:6px!important}" +
        ".rb-codigo-longo{font-size:22px!important;letter-spacing:2px!important}}" +
        "@media (prefers-color-scheme:dark){.rb-fundo{background:#111611!important}.rb-cartao{background:#1b211a!important}" +
        ".rb-texto{color:#e6ede2!important}.rb-apagado{color:#a9b5a3!important}.rb-marca{color:#9bc987!important}.rb-link{color:#9bc987!important}" +
        ".rb-caixa{background:#22301d!important;border-color:#35502c!important}.rb-codigo{color:#cfe8c2!important}" +
        ".rb-item{background:#232a21!important}.rb-alerta{background:#3a2f12!important;border-color:#6b5521!important;color:#f3dca0!important}}";

    // Escapa o que é HTML (< > & " '), mas deixa os acentos como estão (o e-mail vai em UTF-8)
    private static readonly HtmlEncoder Codificador = HtmlEncoder.Create(UnicodeRanges.All);

    private static string H(string valor) => Codificador.Encode(valor);
}
