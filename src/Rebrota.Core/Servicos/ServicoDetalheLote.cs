using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Os detalhes do lote (raça, fase das fêmeas, descarte) e a cor do olho (Famacha) das cabras e ovelhas: a conferência do
/// que o produtor digitou. Raça e fase não mudam nenhuma conta; o descarte só ordena a lista do ajuste de lotação.
/// </summary>
public sealed class ServicoDetalheLote(Frases frases)
{
    private FrasesDetalheLote T => frases.DetalheLote;

    /// <summary>As fases (prenhes, paridas, vazias) só fazem sentido para lote de fêmeas (ou misto).</summary>
    public static bool TemFemeas(CategoriaLote categoria) =>
        categoria is CategoriaLote.Vaca or CategoriaLote.Novilha or CategoriaLote.Cabra or CategoriaLote.Ovelha or CategoriaLote.Misto
            or CategoriaLote.Outro;

    /// <summary>A cor do olho é das cabras e das ovelhas (o banco também confere).</summary>
    public static bool TemFamacha(CategoriaLote categoria) => categoria.Especie() is Especie.Caprino or Especie.Ovino;

    /// <summary>A raça do lote tem até tantas letras (o banco também confere).</summary>
    public const int TamanhoRaca = 60;

    /// <summary>
    /// As raças sugeridas para a espécie do lote, as mais comuns no Nordeste primeiro (sem espécie: todas, sem repetir).
    /// São só sugestões: o produtor pode escrever outra.
    /// </summary>
    public IReadOnlyList<string> Sugestoes(Especie especie) => especie switch
    {
        Especie.Bovino => T.RacasBovino,
        Especie.Ovino => T.RacasOvino,
        Especie.Caprino => T.RacasCaprino,
        _ => [.. T.RacasBovino.Concat(T.RacasOvino).Concat(T.RacasCaprino).Distinct()],
    };

    /// <summary>
    /// A raça como fica gravada: sem espaços sobrando; em branco, nula. Igual a uma sugestão sem contar maiúsculas,
    /// acentos e hífens ("nelore", "GUZERA", "pardo suico"): a grafia da sugestão, para o mesmo nome não aparecer de
    /// dois jeitos.
    /// </summary>
    public string? Raca(string? digitada, Especie especie)
    {
        if (string.IsNullOrWhiteSpace(digitada)) return null;
        var limpa = string.Join(' ', digitada.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var chave = ServicoCotacao.ChavePraca(limpa);
        return Sugestoes(especie).FirstOrDefault(s => ServicoCotacao.ChavePraca(s) == chave) ?? limpa;
    }

    /// <summary>
    /// Confere os detalhes. A raça já vem de <see cref="Raca"/>. Os números vêm do teclado (nulo: em branco);
    /// <paramref name="invalidos"/> diz quais campos vieram com letra. Erros por campo: "Raca", "Prenhes", "Paridas",
    /// "Vazias", "Improdutivos", "PesoAbate".
    /// </summary>
    public Dictionary<string, string> Validar(int quantidade, string? raca, IReadOnlyDictionary<string, decimal?> numeros,
        IReadOnlySet<string> invalidos)
    {
        var erros = new Dictionary<string, string>();
        if (raca is { Length: > TamanhoRaca }) erros["Raca"] = T.ErroRaca;
        foreach (var (campo, valor) in numeros)
            if (invalidos.Contains(campo) || valor is { } v && (v < 0 || v != Math.Floor(v) || v > 100000)) erros[campo] = T.ErroNumero;
        int Soma(params string[] campos) => campos.Sum(c => (int)(numeros.GetValueOrDefault(c) ?? 0));
        var qtd = Numeros.Inteiro(quantidade);
        if (!erros.Keys.Intersect(["Prenhes", "Paridas", "Vazias"]).Any() && Soma("Prenhes", "Paridas", "Vazias") > quantidade)
            erros["Prenhes"] = Preencher(T.ErroFases, ("qtd", qtd));
        if (!erros.Keys.Intersect(["Improdutivos", "PesoAbate"]).Any() && Soma("Improdutivos", "PesoAbate") > quantidade)
            erros["Improdutivos"] = Preencher(T.ErroDescarte, ("qtd", qtd));
        return erros;
    }

    /// <summary>
    /// Confere a conferência da cor do olho: ao menos um animal, a soma não passa do lote, a data até hoje. Erros: "Notas",
    /// "Data".
    /// </summary>
    public Dictionary<string, string> ValidarFamacha(IReadOnlyList<decimal?> notas, bool algumInvalido, DateOnly? data, int quantidade, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (algumInvalido || notas.Any(n => n is { } v && (v < 0 || v != Math.Floor(v))))
            erros["Notas"] = T.ErroNumero;
        else if (notas.Sum(n => n ?? 0) <= 0) erros["Notas"] = T.FamachaErroNotas;
        else if (notas.Sum(n => n ?? 0) > quantidade) erros["Notas"] = Preencher(T.FamachaErroMais, ("qtd", Numeros.Inteiro(quantidade)));
        if (data is null || data > hoje) erros["Data"] = T.FamachaErroData;
        return erros;
    }

    /// <summary>Uma linha do histórico: "8 de novembro: nota 1: 3 · nota 2: 5 …" e, com nota 4 ou 5, quantos.</summary>
    public string Linha(ConferenciaFamacha f, DateOnly hoje)
    {
        var notas = string.Join(" · ", f.Notas.Select((n, i) => (n, i)).Where(x => x.n > 0)
            .Select(x => $"{Preencher(T.FamachaNota, ("n", x.i + 1)).ToLowerInvariant()}: {Numeros.Inteiro(x.n)}"));
        var linha = Preencher(T.FamachaLinha, ("data", Datas.PorExtenso(f.Data, hoje)), ("notas", notas));
        return f.Claros > 0 ? $"{linha} ({Preencher(T.FamachaClaros, ("claros", Numeros.Inteiro(f.Claros)))})" : linha;
    }

    /// <summary>Aviso quando o lote encolheu (venda, morte) e os números gravados passaram da quantidade de agora.</summary>
    public string? PassouDaQuantidade(DetalheLote d, int quantidade) =>
        d.Fases > quantidade || d.Descarte > quantidade ? Preencher(T.PassouDaQuantidade, ("qtd", Numeros.Inteiro(quantidade))) : null;
}
