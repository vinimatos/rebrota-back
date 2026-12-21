using System.Globalization;
using System.Text.RegularExpressions;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Uma linha de tabela de cotação lida num print: a praça, o preço por arroba, a variação e o dia da atualização.</summary>
/// <param name="Sentido">−1 caiu, 1 subiu, 0 sem a seta lida.</param>
public sealed record LinhaDoPrint(string Praca, string Uf, decimal Preco, decimal? Variacao, int Sentido, DateOnly? Data);

/// <summary>O que deu para ler de um print: as linhas e quantas pareciam de praça mas não deram para ler.</summary>
public sealed record PrintLido(IReadOnlyList<LinhaDoPrint> Linhas, int NaoLidas);

/// <summary>Uma linha de "Lançar o dia" montada a partir dos prints, para a área técnica conferir antes de lançar.</summary>
/// <param name="Ultima">A cotação mais nova da praça no sistema (nula: praça nova).</param>
/// <param name="Confira">O problema que fez a linha vir desmarcada (repetida, outro dia, longe do último...), ou nulo.</param>
/// <param name="DoPrint">Falso: praça acompanhada que não estava no print (vem desmarcada, com o último preço).</param>
/// <param name="Nova">Praça que o sistema ainda não tem: vem desmarcada (marca quem quiser começar a acompanhar).</param>
public sealed record LinhaDoDiaLida(string Praca, string Uf, decimal Preco, bool Lancar, string? Variacao, string? Confira, Cotacao? Ultima, bool DoPrint,
    bool Nova = false);

/// <summary>O "Lançar o dia" preenchido pelos prints: o dia que mais aparece, as linhas e o que não deu para ler.</summary>
public sealed record DiaLidoDosPrints(DateOnly Data, IReadOnlyList<LinhaDoDiaLida> Linhas, int Lidas, int NaoLidas);

/// <summary>
/// Lê o texto de prints de tabelas de cotação (como a do Agrolink: "Alagoinhas (BA) 410,00 ▼2,4% 21/12/26 Diário") e
/// monta o "Lançar o dia" para conferir. Nada aqui grava: quem lança é a área técnica, depois de conferir. Na dúvida a
/// linha vem desmarcada, com o motivo: repetida com preços diferentes, de outro dia, já lançada ou com o preço muito
/// longe do último. Praça nova vem desmarcada e marcada como nova (sem motivo: não há nada errado com ela).
/// </summary>
public static partial class LeituraDePrintDeCotacao
{
    /// <summary>Diferença para o último preço (em fração) a partir da qual a linha vem desmarcada para conferir.</summary>
    public const decimal DiferencaParaConferir = 0.15m;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    // "Praça (UF) 410,00 ▼2,4% 21/12/26": a praça vai até o "(UF)"; preço com vírgula e duas casas; a variação e o dia são opcionais
    [GeneratedRegex(@"(?<praca>[\p{L}][\p{L}'´`.\- ]*?)\s*\(\s*(?<uf>[A-Z]{2})\s*\)\s*(?<preco>\d{1,3}(?:\.\d{3})+,\d{2}|\d{1,4}[.,]\d{2})\b(?:\s*(?<seta>[▲▼△▽^vVyYaA+\-])?\s*(?<var>\d{1,3}(?:[.,]\d{1,2})?)\s*%)?(?:.*?(?<data>\b\d{2}/\d{2}/(?:\d{4}|\d{2})\b))?",
        RegexOptions.CultureInvariant)]
    private static partial Regex Linha();

    // Linha que parece de praça (tem "(XX)" e um preço) mas não casou: entra na conta das que não deram para ler
    [GeneratedRegex(@"\(\s*\S{2}\s*\).*\d+[.,]\d{2}", RegexOptions.CultureInvariant)]
    private static partial Regex PareceDePraca();

    /// <summary>As linhas de praça de um texto lido do print, na ordem do print.</summary>
    public static PrintLido Ler(string? texto)
    {
        var linhas = new List<LinhaDoPrint>();
        var naoLidas = 0;
        foreach (var bruta in (texto ?? "").Split('\n'))
        {
            var linha = bruta.Trim();
            if (linha.Length == 0) continue;
            var m = Linha().Match(linha);
            var praca = m.Success ? LimparPraca(m.Groups["praca"].Value) : null;
            if (!m.Success || praca is null || !ContextoClimatico.Ufs.Contains(m.Groups["uf"].Value) || Preco(m.Groups["preco"].Value) is not { } preco)
            {
                if (PareceDePraca().IsMatch(linha)) naoLidas++;
                continue;
            }
            linhas.Add(new LinhaDoPrint(praca, m.Groups["uf"].Value, preco, Variacao(m.Groups["var"].Value), Sentido(m.Groups["seta"].Value), Dia(m.Groups["data"].Value)));
        }
        return new PrintLido(linhas, naoLidas);
    }

    /// <summary>
    /// Junta os prints com as praças que o sistema já tem (<paramref name="ultimas"/>: a cotação mais nova de cada praça)
    /// e monta o dia para conferir. O dia é o que mais aparece nos prints (sem nenhum lido, hoje).
    /// </summary>
    public static DiaLidoDosPrints Montar(IReadOnlyList<PrintLido> prints, IReadOnlyList<Cotacao> ultimas, DateOnly hoje)
    {
        var lidas = prints.SelectMany(p => p.Linhas).ToList();
        var conhecidas = ultimas
            .GroupBy(c => Chave(c.Uf, c.Praca))
            .ToDictionary(g => g.Key, g => g.MaxBy(c => (c.Data, c.CriadoEm))!);
        var data = lidas.Where(l => l.Data is { } d && d <= hoje).GroupBy(l => l.Data!.Value)
            .OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).Select(g => (DateOnly?)g.Key).FirstOrDefault() ?? hoje;

        // A mesma praça em dois prints (print que pega o fim do outro): com o mesmo preço e dia, vira uma linha só
        var porPraca = new Dictionary<string, List<LinhaDoPrint>>();
        var ordem = new List<string>();
        foreach (var lida in lidas)
        {
            var chave = ChaveConhecida(lida, conhecidas);
            if (!porPraca.TryGetValue(chave, out var lista)) { porPraca[chave] = lista = []; ordem.Add(chave); }
            if (!lista.Any(l => l.Preco == lida.Preco && l.Data == lida.Data)) lista.Add(lida);
        }

        var linhas = new List<LinhaDoDiaLida>();
        foreach (var chave in ordem)
        {
            var mesmas = porPraca[chave];
            conhecidas.TryGetValue(chave, out var ultima);
            foreach (var lida in mesmas)
            {
                var praca = ultima?.Praca ?? lida.Praca;
                var confira = mesmas.Count > 1
                    ? $"Apareceu {mesmas.Count} vezes no print ({string.Join(" e ", mesmas.Select(m => Numeros.Reais(m.Preco)))}): marque a certa."
                    : Conferir(lida, ultima, data, hoje);
                linhas.Add(new LinhaDoDiaLida(praca, lida.Uf, lida.Preco, confira is null && ultima is not null, TextoDaVariacao(lida), confira, ultima,
                    DoPrint: true, Nova: ultima is null));
            }
        }
        // As praças acompanhadas que não estavam nos prints: desmarcadas, com o último preço (como o "Lançar o dia" abre)
        foreach (var ultima in ultimas.Where(u => !porPraca.ContainsKey(Chave(u.Uf, u.Praca))))
            linhas.Add(new LinhaDoDiaLida(ultima.Praca, ultima.Uf, ultima.Preco, false, null, null, ultima, DoPrint: false));
        return new DiaLidoDosPrints(data, linhas, lidas.Count, prints.Sum(p => p.NaoLidas));
    }

    private static string? Conferir(LinhaDoPrint lida, Cotacao? ultima, DateOnly data, DateOnly hoje)
    {
        if (lida.Data is { } futuro && futuro > hoje) return $"No print, atualizada em {futuro:dd/MM}, depois de hoje: confira o dia do print.";
        if (lida.Data is { } dia && dia != data) return $"No print, atualizada em {dia:dd/MM}, não no dia do lançamento.";
        if (ultima is null) return null;
        if (ultima.Data > data) return $"Já tem uma cotação mais nova ({Numeros.Reais(ultima.Preco)} em {ultima.Data:dd/MM}).";
        if (ultima.Data == data && ultima.Preco == lida.Preco) return "Já lançada com esse preço nesse dia.";
        if (ultima.Preco > 0 && Math.Abs(lida.Preco - ultima.Preco) / ultima.Preco > DiferencaParaConferir)
            return $"Bem longe do último ({Numeros.Reais(ultima.Preco)} em {ultima.Data:dd/MM}): confira no print.";
        return null;
    }

    /// <summary>"▼ 2,4%" (caiu), "▲ 1,2%" (subiu) ou "2,4%" quando a seta não deu para ler.</summary>
    private static string? TextoDaVariacao(LinhaDoPrint lida) =>
        lida.Variacao is not { } v ? null
            : $"{(lida.Sentido < 0 ? "▼ " : lida.Sentido > 0 ? "▲ " : "")}{v.ToString("0.0", PtBr)}%";

    /// <summary>A chave da praça; um nome com sobra do print na frente ("sr Eunápolis") acha a praça que já existe ("Eunápolis").</summary>
    private static string ChaveConhecida(LinhaDoPrint lida, Dictionary<string, Cotacao> conhecidas)
    {
        var chave = Chave(lida.Uf, lida.Praca);
        if (conhecidas.ContainsKey(chave)) return chave;
        var semUf = ServicoCotacao.ChavePraca(lida.Praca);
        return conhecidas.Keys.Where(k => k.StartsWith($"{lida.Uf}|", StringComparison.Ordinal) && semUf.EndsWith($" {k[3..]}", StringComparison.Ordinal))
            .OrderByDescending(k => k.Length).FirstOrDefault() ?? chave;
    }

    private static string Chave(string uf, string praca) => $"{uf.Trim().ToUpperInvariant()}|{ServicoCotacao.ChavePraca(praca)}";

    /// <summary>
    /// Tira a sobra do ícone da linha (a estrela vira "sr", "ir", "“"): a praça começa na primeira palavra com maiúscula
    /// e pelo menos três letras ("Feira de Santana", "São Gonçalo"). Sem nenhuma, a linha não vale.
    /// </summary>
    private static string? LimparPraca(string bruta)
    {
        var palavras = bruta.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim('.', '-', '\'', '´', '`')).Where(p => p.Length > 0).ToList();
        var inicio = palavras.FindIndex(p => char.IsUpper(p[0]) && p.Count(char.IsLetter) >= 3);
        return inicio < 0 ? null : string.Join(' ', palavras.Skip(inicio));
    }

    /// <summary>"410,00", "1.410,00" (ponto no milhar) ou "410.00" (a vírgula lida como ponto).</summary>
    private static decimal? Preco(string texto)
    {
        var normal = texto.Contains(',', StringComparison.Ordinal) ? texto.Replace(".", "", StringComparison.Ordinal).Replace(',', '.') : texto;
        return decimal.TryParse(normal, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    /// <summary>
    /// A variação em %, sempre com uma casa, como o Agrolink mostra ("2,4"). O leitor às vezes perde a vírgula ("24%"):
    /// sem vírgula, a última casa é a decimal.
    /// </summary>
    private static decimal? Variacao(string texto)
    {
        if (texto.Length == 0) return null;
        var normal = texto.Replace(',', '.');
        if (!normal.Contains('.', StringComparison.Ordinal)) normal = normal.Length == 1 ? $"0.{normal}" : $"{normal[..^1]}.{normal[^1]}";
        return decimal.TryParse(normal, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    private static int Sentido(string seta) => seta switch
    {
        "▼" or "▽" or "v" or "V" or "y" or "Y" or "-" => -1,
        "▲" or "△" or "^" or "a" or "A" or "+" => 1,
        _ => 0,
    };

    private static DateOnly? Dia(string texto)
    {
        if (texto.Length == 0) return null;
        var formato = texto.Length == 10 ? "dd/MM/yyyy" : "dd/MM/yy";
        return DateOnly.TryParseExact(texto, formato, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }
}
