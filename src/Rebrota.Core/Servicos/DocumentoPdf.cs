using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Rebrota.Core.Servicos;

/// <summary>As duas letras do documento: Helvetica e Helvetica negrito (as fontes que todo leitor de PDF já tem).</summary>
public enum FontePdf
{
    Normal,
    Negrito,
}

/// <summary>Uma cor do documento (RGB).</summary>
public readonly record struct CorPdf(byte R, byte G, byte B)
{
    /// <summary>"#3f772d".</summary>
    public static CorPdf Hex(string hex) =>
        new(Convert.ToByte(hex.Substring(1, 2), 16), Convert.ToByte(hex.Substring(3, 2), 16), Convert.ToByte(hex.Substring(5, 2), 16));

    internal string Comando(string operador) => FormattableString.Invariant($"{R / 255.0:0.###} {G / 255.0:0.###} {B / 255.0:0.###} {operador}");
}

/// <summary>
/// Uma página A4 do <see cref="DocumentoPdf"/>. As posições são em pontos (1/72 de polegada), contadas do canto de
/// cima à esquerda, como numa folha: <c>y</c> do texto é a linha de base.
/// </summary>
public sealed class PaginaPdf
{
    private readonly StringBuilder _conteudo = new();

    internal string Conteudo => _conteudo.ToString();

    private static string N(double valor) => valor.ToString("0.##", CultureInfo.InvariantCulture);

    private static double Y(double y) => DocumentoPdf.Altura - y;

    private void Comando(string comando) => _conteudo.Append(comando).Append('\n');

    /// <summary>Texto a partir de <paramref name="x"/>.</summary>
    public void Texto(double x, double y, string texto, FontePdf fonte, double tamanho, CorPdf cor)
    {
        if (texto.Length == 0) return;
        Comando($"BT {cor.Comando("rg")} /{(fonte == FontePdf.Negrito ? "F2" : "F1")} {N(tamanho)} Tf {N(x)} {N(Y(y))} Td <{DocumentoPdf.Hex(texto)}> Tj ET");
    }

    /// <summary>Texto que termina em <paramref name="xDireita"/> (os valores das tabelas).</summary>
    public void TextoADireita(double xDireita, double y, string texto, FontePdf fonte, double tamanho, CorPdf cor) =>
        Texto(xDireita - DocumentoPdf.Medir(texto, fonte, tamanho), y, texto, fonte, tamanho, cor);

    /// <summary>Texto centrado em <paramref name="xCentro"/>.</summary>
    public void TextoCentrado(double xCentro, double y, string texto, FontePdf fonte, double tamanho, CorPdf cor) =>
        Texto(xCentro - DocumentoPdf.Medir(texto, fonte, tamanho) / 2, y, texto, fonte, tamanho, cor);

    /// <summary>Retângulo (de cima à esquerda), cheio e/ou com borda, com os cantos arredondados quando há <paramref name="raio"/>.</summary>
    public void Retangulo(double x, double y, double largura, double altura, CorPdf? preenchimento, CorPdf? borda = null, double espessura = 0.75,
        double raio = 0)
    {
        if (preenchimento is null && borda is null) return;
        if (largura <= 0 || altura <= 0) return;
        var cores = (preenchimento?.Comando("rg") ?? "") + (borda is { } b ? $" {b.Comando("RG")} {N(espessura)} w" : "");
        var pintura = preenchimento is not null && borda is not null ? "B" : preenchimento is not null ? "f" : "S";
        Comando($"q {cores.Trim()} {Caminho(x, Y(y + altura), largura, altura, Math.Min(raio, Math.Min(largura, altura) / 2))} {pintura} Q");
    }

    /// <summary>Barra com só os cantos de cima arredondados (o gráfico de barras).</summary>
    public void BarraArredondadaEmCima(double x, double y, double largura, double altura, CorPdf cor, double raio)
    {
        if (largura <= 0 || altura <= 0) return;
        raio = Math.Min(raio, Math.Min(largura / 2, altura));
        const double k = 0.5523;
        double x0 = x, x1 = x + largura, baixo = Y(y + altura), alto = Y(y);
        Comando($"q {cor.Comando("rg")} {N(x0)} {N(baixo)} m {N(x1)} {N(baixo)} l {N(x1)} {N(alto - raio)} l " +
            $"{N(x1)} {N(alto - raio + raio * k)} {N(x1 - raio + raio * k)} {N(alto)} {N(x1 - raio)} {N(alto)} c {N(x0 + raio)} {N(alto)} l " +
            $"{N(x0 + raio - raio * k)} {N(alto)} {N(x0)} {N(alto - raio + raio * k)} {N(x0)} {N(alto - raio)} c h f Q");
    }

    /// <summary>Linha reta.</summary>
    public void Linha(double x1, double y1, double x2, double y2, CorPdf cor, double espessura = 0.75) =>
        Comando($"q {cor.Comando("RG")} {N(espessura)} w {N(x1)} {N(Y(y1))} m {N(x2)} {N(Y(y2))} l S Q");

    /// <summary>Bolinha cheia (o marcador das listas).</summary>
    public void Bolinha(double xCentro, double yCentro, double raio, CorPdf cor)
    {
        const double k = 0.5523;
        double cx = xCentro, cy = Y(yCentro), r = raio, c = raio * k;
        Comando($"q {cor.Comando("rg")} {N(cx + r)} {N(cy)} m {N(cx + r)} {N(cy + c)} {N(cx + c)} {N(cy + r)} {N(cx)} {N(cy + r)} c " +
            $"{N(cx - c)} {N(cy + r)} {N(cx - r)} {N(cy + c)} {N(cx - r)} {N(cy)} c {N(cx - r)} {N(cy - c)} {N(cx - c)} {N(cy - r)} {N(cx)} {N(cy - r)} c " +
            $"{N(cx + c)} {N(cy - r)} {N(cx + r)} {N(cy - c)} {N(cx + r)} {N(cy)} c h f Q");
    }

    /// <summary>
    /// A marca do Rebrota (o broto no quadrado verde, igual ao ícone do app), com o canto de cima à esquerda em
    /// (<paramref name="x"/>, <paramref name="y"/>) e <paramref name="tamanho"/> pontos de lado.
    /// </summary>
    public void Marca(double x, double y, double tamanho)
    {
        // Desenhada nas unidades do ícone (512 de lado, y para baixo): a escala vira o eixo y
        var s = tamanho / 512;
        var m = new StringBuilder();
        m.Append(FormattableString.Invariant($"q {s:0.#####} 0 0 {-s:0.#####} {x:0.##} {Y(y):0.##} cm "));
        m.Append(Caminho(0, 0, 512, 512, 116)).Append(" W n /Sh1 sh 1 0 0 1 16 8 cm 1 J 1 j ");
        // O caule
        m.Append(CorPdf.Hex("#f2f8ef").Comando("RG")).Append(" 54 w 182 404 m 182 150 l S ");
        // A folha pequena, a grande e o veio dela (o veio já com a transparência misturada na cor da folha)
        m.Append(CorPdf.Hex("#9bc987").Comando("rg")).Append(" 170 148 m ").Append(Q(170, 148, 112, 130, 106, 62)).Append(Q(106, 62, 166, 76, 170, 148)).Append("h f ");
        m.Append(CorPdf.Hex("#c3dfb5").Comando("rg")).Append(" 196 124 m 318 92 392 144 380 210 c 370 262 300 286 208 272 c ")
            .Append(Q(208, 272, 236, 196, 196, 124)).Append("h f ");
        m.Append(CorPdf.Hex("#6f8e64").Comando("RG")).Append(" 9 w 226 252 m 282 236 330 210 352 172 c S ");
        // A folha de baixo e o veio
        m.Append(CorPdf.Hex("#f2f8ef").Comando("rg")).Append(" 214 290 m ").Append(Q(214, 290, 340, 300, 382, 420)).Append(Q(382, 420, 262, 408, 214, 290)).Append("h f ");
        m.Append(CorPdf.Hex("#98aa93").Comando("RG")).Append(" 9 w 236 306 m ").Append(Q(236, 306, 300, 344, 354, 404)).Append("S Q");
        Comando(m.ToString());
    }

    /// <summary>Curva quadrática do SVG como a cúbica do PDF (de p0, controle q, até p2).</summary>
    private static string Q(double x0, double y0, double qx, double qy, double x2, double y2) =>
        $"{N(x0 + 2.0 / 3 * (qx - x0))} {N(y0 + 2.0 / 3 * (qy - y0))} {N(x2 + 2.0 / 3 * (qx - x2))} {N(y2 + 2.0 / 3 * (qy - y2))} {N(x2)} {N(y2)} c ";

    /// <summary>O contorno do retângulo em coordenadas do PDF (x, y de baixo), com os cantos arredondados.</summary>
    private static string Caminho(double x, double y, double largura, double altura, double raio)
    {
        if (raio <= 0) return $"{N(x)} {N(y)} {N(largura)} {N(altura)} re";
        const double k = 0.5523;
        double x1 = x + largura, y1 = y + altura, c = raio * k;
        return $"{N(x + raio)} {N(y)} m {N(x1 - raio)} {N(y)} l {N(x1 - raio + c)} {N(y)} {N(x1)} {N(y + raio - c)} {N(x1)} {N(y + raio)} c " +
            $"{N(x1)} {N(y1 - raio)} l {N(x1)} {N(y1 - raio + c)} {N(x1 - raio + c)} {N(y1)} {N(x1 - raio)} {N(y1)} c " +
            $"{N(x + raio)} {N(y1)} l {N(x + raio - c)} {N(y1)} {N(x)} {N(y1 - raio + c)} {N(x)} {N(y1 - raio)} c " +
            $"{N(x)} {N(y + raio)} l {N(x)} {N(y + raio - c)} {N(x + raio - c)} {N(y)} {N(x + raio)} {N(y)} c h";
    }
}

/// <summary>
/// Um PDF simples, sem biblioteca: páginas A4 com texto, retângulos, linhas e a marca do Rebrota. As letras são as
/// Helvetica que todo leitor de PDF tem (acentos do português pela codificação WinAnsi), e as medidas delas estão aqui
/// para alinhar os valores à direita e quebrar as linhas. O conteúdo de cada página vai comprimido.
/// </summary>
public sealed class DocumentoPdf
{
    public const double Largura = 595.28;
    public const double Altura = 841.89;

    private readonly List<PaginaPdf> _paginas = [];

    public IReadOnlyList<PaginaPdf> Paginas => _paginas;

    public PaginaPdf NovaPagina()
    {
        var pagina = new PaginaPdf();
        _paginas.Add(pagina);
        return pagina;
    }

    // Larguras (em milésimos do tamanho da letra) dos caracteres 32 a 126, das métricas oficiais da Helvetica
    private static readonly short[] LargurasNormal =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556,
        278, 278, 584, 584, 584, 556, 1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667,
        611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, 333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833,
        556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
    ];

    private static readonly short[] LargurasNegrito =
    [
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556,
        333, 333, 584, 584, 584, 611, 975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778, 667, 778, 722, 667,
        611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556, 333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889,
        611, 611, 611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584,
    ];

    private static readonly Encoding Latin1 = Encoding.Latin1;

    /// <summary>O caractere na codificação WinAnsi do PDF (o que não existe nela vira "?"; o menos tipográfico vira hífen).</summary>
    internal static byte WinAnsi(char c) => c switch
    {
        < '\u0080' => (byte)c,
        >= ' ' and <= 'ÿ' => (byte)c,
        '€' => 0x80,
        '…' => 0x85,
        '‘' => 0x91,
        '’' => 0x92,
        '“' => 0x93,
        '”' => 0x94,
        '•' => 0x95,
        '–' => 0x96,
        '—' => 0x97,
        '−' or '‐' or '‑' => (byte)'-',
        ' ' or ' ' => (byte)' ',
        _ => (byte)'?',
    };

    internal static string Hex(string texto)
    {
        var hex = new StringBuilder(texto.Length * 2);
        foreach (var c in texto) hex.Append(WinAnsi(c).ToString("X2", CultureInfo.InvariantCulture));
        return hex.ToString();
    }

    /// <summary>A largura do texto, em pontos.</summary>
    public static double Medir(string texto, FontePdf fonte, double tamanho)
    {
        var tabela = fonte == FontePdf.Negrito ? LargurasNegrito : LargurasNormal;
        double soma = 0;
        foreach (var c in texto) soma += LarguraDoCaractere(WinAnsi(c), tabela, fonte);
        return soma * tamanho / 1000;
    }

    private static int LarguraDoCaractere(byte b, short[] tabela, FontePdf fonte)
    {
        if (b is >= 32 and <= 126) return tabela[b - 32];
        var negrito = fonte == FontePdf.Negrito;
        switch (b)
        {
            case 0xA0: return 278;
            case 0xB7: return 278;
            case 0xBA: return 365;
            case 0xAA: return 370;
            case 0xB0: return 400;
            case 0xD7: return 584;
            case 0x80: return 556;
            case 0x85: return 1000;
            case 0x91 or 0x92: return negrito ? 278 : 222;
            case 0x93 or 0x94: return negrito ? 500 : 333;
            case 0x95: return 350;
            case 0x96: return 556;
            case 0x97: return 1000;
        }
        // Letra acentuada: a largura da letra sem o acento (á = a, Ç = C)
        if (b >= 0xC0)
        {
            var semAcento = Latin1.GetString([b]).Normalize(NormalizationForm.FormD)[0];
            if (semAcento is >= ' ' and <= '~') return tabela[semAcento - 32];
        }
        return 556;
    }

    /// <summary>Quebra o texto em linhas que cabem em <paramref name="largura"/> (palavra que não cabe sozinha fica inteira).</summary>
    public static IReadOnlyList<string> Quebrar(string texto, FontePdf fonte, double tamanho, double largura)
    {
        var linhas = new List<string>();
        var atual = "";
        foreach (var palavra in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var tentativa = atual.Length == 0 ? palavra : atual + " " + palavra;
            if (atual.Length > 0 && Medir(tentativa, fonte, tamanho) > largura)
            {
                linhas.Add(atual);
                atual = palavra;
            }
            else
            {
                atual = tentativa;
            }
        }
        if (atual.Length > 0) linhas.Add(atual);
        return linhas;
    }

    /// <summary>O arquivo PDF, com o título e o autor nas propriedades do documento (<paramref name="criadoEm"/> em UTC).</summary>
    public byte[] Gerar(string titulo, string autor, DateTime criadoEm)
    {
        if (_paginas.Count == 0) NovaPagina();
        using var saida = new MemoryStream();
        var posicoes = new List<long>();

        void Escrever(string texto) => saida.Write(Latin1.GetBytes(texto));
        void Abrir(int numero)
        {
            while (posicoes.Count < numero) posicoes.Add(0);
            posicoes[numero - 1] = saida.Position;
            Escrever(FormattableString.Invariant($"{numero} 0 obj\n"));
        }

        // 1 catálogo, 2 páginas, 3 e 4 as letras, 5 o degradê da marca, 6 as propriedades; depois, página e conteúdo de cada uma
        const int primeiraPagina = 7;
        var numerosDasPaginas = Enumerable.Range(0, _paginas.Count).Select(i => primeiraPagina + i * 2).ToList();

        saida.Write([.. Latin1.GetBytes("%PDF-1.4\n%"), 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);
        Abrir(1);
        Escrever("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Abrir(2);
        Escrever(FormattableString.Invariant(
            $"<< /Type /Pages /Kids [{string.Join(" ", numerosDasPaginas.Select(n => FormattableString.Invariant($"{n} 0 R")))}] /Count {_paginas.Count} >>\nendobj\n"));
        Abrir(3);
        Escrever("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");
        Abrir(4);
        Escrever("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>\nendobj\n");
        Abrir(5);
        Escrever("<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 512 512] /Extend [true true] " +
            "/Function << /FunctionType 2 /Domain [0 1] /C0 [0.247 0.467 0.176] /C1 [0.11 0.208 0.09] /N 1 >> >>\nendobj\n");
        Abrir(6);
        Escrever(FormattableString.Invariant(
            $"<< /Title <{TextoDasPropriedades(titulo)}> /Author <{TextoDasPropriedades(autor)}> /Creator (Rebrota) /Producer (Rebrota) /CreationDate (D:{criadoEm:yyyyMMddHHmmss}Z) >>\nendobj\n"));

        for (var i = 0; i < _paginas.Count; i++)
        {
            var numero = numerosDasPaginas[i];
            Abrir(numero);
            Escrever(FormattableString.Invariant(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Largura:0.##} {Altura:0.##}] /Contents {numero + 1} 0 R /Resources << /Font << /F1 3 0 R /F2 4 0 R >> /Shading << /Sh1 5 0 R >> >> >>\nendobj\n"));
            var comprimido = Comprimir(Latin1.GetBytes(_paginas[i].Conteudo));
            Abrir(numero + 1);
            Escrever(FormattableString.Invariant($"<< /Length {comprimido.Length} /Filter /FlateDecode >>\nstream\n"));
            saida.Write(comprimido);
            Escrever("\nendstream\nendobj\n");
        }

        var xref = saida.Position;
        var xrefTexto = new StringBuilder();
        xrefTexto.Append(CultureInfo.InvariantCulture, $"xref\n0 {posicoes.Count + 1}\n0000000000 65535 f \n");
        foreach (var p in posicoes) xrefTexto.Append(CultureInfo.InvariantCulture, $"{p:0000000000} 00000 n \n");
        xrefTexto.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {posicoes.Count + 1} /Root 1 0 R /Info 6 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Escrever(xrefTexto.ToString());
        return saida.ToArray();
    }

    /// <summary>Texto das propriedades (título, autor) em UTF-16 com a marca de ordem: qualquer acento aparece certo.</summary>
    private static string TextoDasPropriedades(string texto) =>
        "FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(texto));

    private static byte[] Comprimir(byte[] dados)
    {
        using var saida = new MemoryStream();
        using (var zlib = new ZLibStream(saida, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(dados);
        return saida.ToArray();
    }
}
