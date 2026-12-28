using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Um registro do arquivo de cotações, como veio: a praça, a UF, o dia e o preço por arroba (nulos: faltando ou ilegíveis).</summary>
public sealed record RegistroDoArquivo(string? Praca, string? Uf, DateOnly? Data, decimal? Preco);

/// <summary>O arquivo de cotações lido: o produto (para conferir a categoria), o endereço da fonte e os registros na ordem do arquivo.</summary>
public sealed record ArquivoLido(string? Produto, string? Url, IReadOnlyList<RegistroDoArquivo> Registros);

/// <summary>Uma cotação do arquivo pronta para gravar, com o código que impede gravar duas vezes.</summary>
public sealed record CotacaoDoArquivo(DateOnly Data, string Praca, string Uf, decimal Preco, Guid Envio);

/// <summary>Uma praça que veio mais de uma vez no mesmo dia com preços diferentes: não se grava, a pessoa escolhe o preço.</summary>
/// <param name="Ultima">A cotação mais nova da praça no sistema (nula: praça nova).</param>
public sealed record RepetidaNoArquivo(DateOnly Data, string Praca, string Uf, IReadOnlyList<decimal> Precos, Cotacao? Ultima);

/// <summary>Um registro que não deu para gravar: a praça como veio (nula sem nome) e o que estava errado ("preço", "dia"...).</summary>
public sealed record RegistroDeFora(string? Praca, string Problema);

/// <summary>
/// O arquivo separado: o que gravar, as repetidas (para a pessoa escolher), quantas já estavam no sistema com o mesmo
/// preço, os registros com problema e quantas praças o sistema ainda não acompanhava (entre as que vão ser gravadas).
/// </summary>
public sealed record ArquivoSeparado(IReadOnlyList<CotacaoDoArquivo> Lancar, IReadOnlyList<RepetidaNoArquivo> Repetidas, int JaEstavam,
    IReadOnlyList<RegistroDeFora> DeFora, int Novas);

/// <summary>
/// O arquivo de cotações do dia (o JSON que o job local gera do Agrolink, <c>docs/cotacoes-pelo-job.md</c>) no "Lançar o
/// dia". Ao contrário dos prints, não há conferência: o registro com praça, UF, dia e preço que passam na regra do
/// lançamento é gravado. Só fica de fora a praça que veio repetida no mesmo dia com preços diferentes (a pessoa escolhe
/// o certo) e o registro com problema. O que já está no sistema com o mesmo preço não se grava de novo.
/// </summary>
public static class ArquivoDeCotacoes
{
    /// <summary>Tamanho máximo do arquivo (o do dia, com umas 30 praças, tem uns 10 KB).</summary>
    public const int MaximoDeBytes = 1024 * 1024;

    /// <summary>Registros por arquivo, no máximo.</summary>
    public const int MaximoDeRegistros = 2000;

    private const string ComoOJobGera = "mande o JSON das cotações, como o job gera";

    /// <summary>
    /// Lê o JSON: <c>{"produto", "estado", "fonte" (o endereço), "registros": [{"data_cotacao", "praca", "uf",
    /// "preco_arroba"}]}</c>. Aceita também <c>data</c> e <c>preco</c>; sem <c>uf</c> no registro, vale o <c>estado</c>.
    /// Devolve o problema do arquivo inteiro (vazio, não é JSON, sem registros) em vez do arquivo.
    /// </summary>
    public static (ArquivoLido? Lido, string? Problema) Ler(byte[] conteudo)
    {
        if (conteudo.Length == 0) return (null, "Escolha o arquivo JSON das cotações.");
        if (conteudo.Length > MaximoDeBytes) return (null, $"O arquivo passa de 1 MB: {ComoOJobGera}.");
        // O BOM que alguns editores põem no começo não é JSON
        var json = conteudo.AsMemory(conteudo.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0);
        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException)
        {
            return (null, $"Não deu para ler o arquivo: {ComoOJobGera}.");
        }
        using (documento)
        {
            var raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("registros", out var registros) || registros.ValueKind != JsonValueKind.Array)
                return (null, $"O arquivo não tem a lista \"registros\": {ComoOJobGera}.");
            if (registros.GetArrayLength() == 0) return (null, "O arquivo não tem nenhuma cotação.");
            if (registros.GetArrayLength() > MaximoDeRegistros) return (null, $"Mande até {Numeros.Inteiro(MaximoDeRegistros)} cotações por arquivo.");

            var estado = Texto(raiz, "estado") ?? Texto(raiz, "uf");
            var lidos = registros.EnumerateArray()
                .Select(r => r.ValueKind != JsonValueKind.Object ? new RegistroDoArquivo(null, null, null, null)
                    : new RegistroDoArquivo(Texto(r, "praca"), Texto(r, "uf") ?? estado, Dia(r, "data_cotacao") ?? Dia(r, "data"),
                        Preco(r, "preco_arroba") ?? Preco(r, "preco")))
                .ToList();
            var fonte = Texto(raiz, "fonte");
            var url = fonte is not null && fonte.Length <= 500 && Uri.TryCreate(fonte, UriKind.Absolute, out var endereco)
                && endereco.Scheme is "http" or "https" ? fonte : null;
            return (new ArquivoLido(Texto(raiz, "produto"), url, lidos), null);
        }
    }

    /// <summary>
    /// A categoria que o produto do arquivo diz ("Boi gordo (15 kg)" é boi gordo), ou nula quando não diz nenhuma: o
    /// arquivo de vaca não entra na aba do boi.
    /// </summary>
    public static CategoriaCotacao? CategoriaDoProduto(string? produto)
    {
        var chave = ServicoCotacao.ChavePraca(produto ?? "");
        var palavras = chave.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (palavras.Contains("vaca") || palavras.Contains("vacas")) return CategoriaCotacao.VacaGorda;
        if (palavras.Contains("novilha") || palavras.Contains("novilhas")) return CategoriaCotacao.NovilhaGorda;
        if (palavras.Contains("magro") || palavras.Contains("magros")) return CategoriaCotacao.BoiMagro;
        if (palavras.Contains("boi") || palavras.Contains("bois")) return CategoriaCotacao.BoiGordo;
        return null;
    }

    /// <summary>
    /// O código do envio do arquivo: o mesmo para o mesmo arquivo na mesma categoria (mandar de novo não grava de novo).
    /// Cada cotação ganha o seu com <see cref="ServicoCotacao.EnvioDaPraca"/>.
    /// </summary>
    public static Guid Envio(CategoriaCotacao categoria, byte[] conteudo)
    {
        var bytes = SHA256.HashData([.. Encoding.UTF8.GetBytes($"arquivo|{categoria}|"), .. conteudo]);
        return new Guid(bytes.AsSpan(0, 16));
    }

    /// <summary>
    /// Separa o arquivo. Cada registro passa pela regra do lançamento de uma praça (<see cref="ServicoCotacao.ValidarManual"/>:
    /// praça, UF, dia até amanhã, preço entre R$ 50 e R$ 2.000); o que não passa fica de fora, com o problema. A mesma praça
    /// no mesmo dia vira uma cotação só; com preços diferentes, nenhuma: vai para as repetidas. A que já está no sistema
    /// com o mesmo preço (<paramref name="noSistema"/>: as cotações públicas da categoria nos dias do arquivo) conta como
    /// já estava; a repetida que já tem um dos preços no sistema também (a pessoa já escolheu).
    /// </summary>
    /// <param name="ultimas">A cotação mais nova de cada praça da categoria: o nome de costume da praça e as praças novas.</param>
    public static ArquivoSeparado Separar(CategoriaCotacao categoria, ArquivoLido arquivo, IReadOnlyList<Cotacao> noSistema, IReadOnlyList<Cotacao> ultimas,
        Guid envio, DateOnly hoje)
    {
        var conhecidas = ultimas.GroupBy(c => Chave(c.Uf, c.Praca)).ToDictionary(g => g.Key, g => g.MaxBy(c => (c.Data, c.CriadoEm))!);
        var jaNoSistema = noSistema.Where(c => c.Valendo).GroupBy(c => (Chave(c.Uf, c.Praca), c.Data)).ToDictionary(g => g.Key, g => g.Select(c => c.Preco).ToHashSet());

        var deFora = new List<RegistroDeFora>();
        var porPraca = new Dictionary<(string Chave, DateOnly Data), List<RegistroDoArquivo>>();
        foreach (var r in arquivo.Registros)
        {
            var erros = ServicoCotacao.ValidarManual(categoria, UnidadeCotacao.Arroba, null, r.Praca, r.Uf, r.Data, r.Preco, "fonte", null, hoje, naFazenda: false,
                ate: ServicoCotacao.UltimoDiaDoLancamento(hoje));
            if (!erros.ContainsKey("Uf") && !ContextoClimatico.Ufs.Contains(r.Uf!.Trim().ToUpperInvariant())) erros["Uf"] = "UF";
            if (erros.Count > 0)
            {
                var problema = string.Join(", ", new[] { ("Praca", "praça"), ("Uf", "UF"), ("Data", "dia"), ("Preco", "preço") }
                    .Where(c => erros.ContainsKey(c.Item1)).Select(c => c.Item2));
                deFora.Add(new RegistroDeFora(string.IsNullOrWhiteSpace(r.Praca) ? null : r.Praca.Trim(), problema));
                continue;
            }
            var chave = (Chave(r.Uf!, r.Praca!), r.Data!.Value);
            if (!porPraca.TryGetValue(chave, out var lista)) porPraca[chave] = lista = [];
            lista.Add(r);
        }

        var lancar = new List<CotacaoDoArquivo>();
        var repetidas = new List<RepetidaNoArquivo>();
        var jaEstavam = 0;
        var novas = new HashSet<string>();
        foreach (var ((chave, data), registros) in porPraca)
        {
            var precos = registros.Select(r => r.Preco!.Value).Distinct().ToList();
            conhecidas.TryGetValue(chave, out var ultima);
            var praca = ultima?.Praca ?? registros[0].Praca!.Trim();
            var uf = chave[..2];
            if (jaNoSistema.TryGetValue((chave, data), out var gravados) && precos.Any(gravados.Contains))
            {
                jaEstavam++;
                continue;
            }
            if (precos.Count > 1)
            {
                repetidas.Add(new RepetidaNoArquivo(data, praca, uf, precos, ultima));
                continue;
            }
            lancar.Add(new CotacaoDoArquivo(data, praca, uf, precos[0], ServicoCotacao.EnvioDaPraca(envio, $"{chave}|{data:yyyy-MM-dd}")));
            if (ultima is null) novas.Add(chave);
        }
        return new ArquivoSeparado(lancar, repetidas, jaEstavam, deFora, novas.Count);
    }

    private static string Chave(string uf, string praca) => $"{uf.Trim().ToUpperInvariant()}|{ServicoCotacao.ChavePraca(praca)}";

    private static string? Texto(JsonElement objeto, string nome) =>
        objeto.TryGetProperty(nome, out var valor) && valor.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(valor.GetString())
            ? valor.GetString()!.Trim() : null;

    /// <summary>"2026-12-21" (o do job) ou "21/12/2026".</summary>
    private static DateOnly? Dia(JsonElement objeto, string nome) =>
        Texto(objeto, nome) is { } texto
        && DateOnly.TryParseExact(texto.Length > 10 ? texto[..10] : texto, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia)
            ? dia : null;

    /// <summary>O número do JSON (410.0) ou o texto como digitado ("410,00").</summary>
    private static decimal? Preco(JsonElement objeto, string nome) =>
        !objeto.TryGetProperty(nome, out var valor) ? null
            : valor.ValueKind == JsonValueKind.Number ? (valor.TryGetDecimal(out var numero) ? numero : null)
            : valor.ValueKind == JsonValueKind.String ? Numeros.Ler(valor.GetString())
            : null;
}
