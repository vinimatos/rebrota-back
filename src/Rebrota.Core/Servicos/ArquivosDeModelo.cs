using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rebrota.Core.Servicos;

/// <summary>O que o modelo prevê: o verde (NDVI) ou o capim seco em pé (NDTI) da área.</summary>
public enum AlvoModelo { Ndvi, Ndti }

/// <summary>Uma linha do <c>previsoes.csv</c>: a faixa do índice da zona em <see cref="DataBase"/> + <see cref="HorizonteDias"/>.</summary>
public sealed record LinhaPrevisao(int Linha, string Modelo, AlvoModelo Alvo, string Zona, DateOnly DataBase, int HorizonteDias,
    double P10, double P50, double P90)
{
    public DateOnly DataAlvo => DataBase.AddDays(HorizonteDias);
}

/// <summary>Uma linha do <c>avaliacao_modelo.csv</c>: o teste no passado de um modelo numa zona e num prazo.</summary>
/// <param name="ErroModelo">Erro médio absoluto do meio da faixa (p50) contra a foto que veio depois.</param>
/// <param name="ErroReferencia">O mesmo erro para a referência: a mediana da faixa normal do mês.</param>
/// <param name="Cobertura">Em quantas das vezes (0 a 1) o que aconteceu ficou dentro da faixa p10–p90.</param>
public sealed record LinhaAvaliacao(int Linha, string Modelo, AlvoModelo Alvo, string Zona, int HorizonteDias, int Testes,
    double ErroModelo, double ErroReferencia, double Cobertura, DateOnly Inicio, DateOnly Fim);

public sealed record PrevisaoParaGravar(Guid AreaId, LinhaPrevisao Linha);

public sealed record AvaliacaoParaGravar(Guid AreaId, LinhaAvaliacao Linha);

public sealed record PlanoModelo(IReadOnlyList<PrevisaoParaGravar> Previsoes, IReadOnlyList<AvaliacaoParaGravar> Avaliacoes,
    IReadOnlyDictionary<string, int> ZonasIgnoradas);

public enum ArquivoDeModelo { Nenhum, Previsoes, Avaliacao }

/// <summary>
/// Os arquivos dos modelos do pipeline Python (<c>previsoes.csv</c> e <c>avaliacao_modelo.csv</c>), enviados pela área
/// técnica em Resultado do script. Cada zona vai para a área ativa com o mesmo nome original, como as leituras do
/// pasto. Linha com problema derruba o arquivo inteiro, com a linha na mensagem: previsão errada não pode entrar
/// pela metade.
/// </summary>
public static partial class ArquivosDeModelo
{
    private static readonly string[] ColunasPrevisao = ["modelo", "alvo", "zona", "data_base", "horizonte_dias", "p10", "p50", "p90"];
    private static readonly string[] ColunasAvaliacao =
        ["modelo", "alvo", "zona", "horizonte_dias", "testes", "erro_modelo", "erro_referencia", "cobertura", "inicio", "fim"];

    public static ArquivoDeModelo Identificar(string? cabecalho)
    {
        var colunas = Colunas(cabecalho);
        if (ColunasAvaliacao.All(colunas.Contains)) return ArquivoDeModelo.Avaliacao;
        if (ColunasPrevisao.All(colunas.Contains)) return ArquivoDeModelo.Previsoes;
        return ArquivoDeModelo.Nenhum;
    }

    public static IReadOnlyList<LinhaPrevisao> LerPrevisoes(Stream arquivo) => Ler(arquivo, "previsoes.csv", ColunasPrevisao, (c, n) =>
    {
        var (p10, p50, p90) = (Indice(c, "p10", n), Indice(c, "p50", n), Indice(c, "p90", n));
        if (!(p10 <= p50 && p50 <= p90)) throw Erro("previsoes.csv", n, "a faixa precisa estar em ordem: p10 ≤ p50 ≤ p90.");
        return new LinhaPrevisao(n, Modelo(c, "previsoes.csv", n), Alvo(c, "previsoes.csv", n), Zona(c, "previsoes.csv", n),
            Data(c, "data_base", "previsoes.csv", n), Horizonte(c, "previsoes.csv", n), p10, p50, p90);
    });

    public static IReadOnlyList<LinhaAvaliacao> LerAvaliacoes(Stream arquivo) => Ler(arquivo, "avaliacao_modelo.csv", ColunasAvaliacao, (c, n) =>
    {
        const string nome = "avaliacao_modelo.csv";
        if (!int.TryParse(c["testes"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var testes) || testes < 1)
            throw Erro(nome, n, "testes precisa ser um número inteiro maior que zero.");
        var erroModelo = Numero(c, "erro_modelo", nome, n);
        var erroReferencia = Numero(c, "erro_referencia", nome, n);
        var cobertura = Numero(c, "cobertura", nome, n);
        if (erroModelo < 0 || erroReferencia < 0) throw Erro(nome, n, "o erro não pode ser negativo.");
        if (cobertura is < 0 or > 1) throw Erro(nome, n, "a cobertura vai de 0 a 1.");
        var (inicio, fim) = (Data(c, "inicio", nome, n), Data(c, "fim", nome, n));
        if (inicio > fim) throw Erro(nome, n, "o início do teste é depois do fim.");
        return new LinhaAvaliacao(n, Modelo(c, nome, n), Alvo(c, nome, n), Zona(c, nome, n), Horizonte(c, nome, n), testes,
            erroModelo, erroReferencia, cobertura, inicio, fim);
    });

    /// <summary>Liga cada zona à área ativa de mesmo nome original ("area_aberta" → Área aberta); as outras ficam de fora, contadas.</summary>
    public static PlanoModelo Planejar(IReadOnlyList<LinhaPrevisao> previsoes, IReadOnlyList<LinhaAvaliacao> avaliacoes,
        IEnumerable<(Guid Id, string NomeOriginal)> areasAtivas)
    {
        var areaPorZona = areasAtivas.GroupBy(a => ResultadoDoScript.NomeDeZona(a.NomeOriginal)).ToDictionary(g => g.Key, g => g.First().Id);
        var ignoradas = new Dictionary<string, int>(StringComparer.Ordinal);
        bool Achar(string zona, out Guid areaId)
        {
            if (areaPorZona.TryGetValue(ResultadoDoScript.NomeDeZona(zona), out areaId)) return true;
            ignoradas[zona] = ignoradas.GetValueOrDefault(zona) + 1;
            return false;
        }
        // A mesma chave duas vezes no arquivo: vale a última linha
        var listaPrevisoes = previsoes
            .Select(p => (Ok: Achar(p.Zona, out var a), Area: a, Linha: p)).Where(x => x.Ok)
            .GroupBy(x => (x.Area, x.Linha.Modelo, x.Linha.Alvo, x.Linha.DataBase, x.Linha.HorizonteDias))
            .Select(g => new PrevisaoParaGravar(g.Key.Area, g.Last().Linha)).ToList();
        var listaAvaliacoes = avaliacoes
            .Select(p => (Ok: Achar(p.Zona, out var a), Area: a, Linha: p)).Where(x => x.Ok)
            .GroupBy(x => (x.Area, x.Linha.Modelo, x.Linha.Alvo, x.Linha.HorizonteDias))
            .Select(g => new AvaliacaoParaGravar(g.Key.Area, g.Last().Linha)).ToList();
        return new PlanoModelo(listaPrevisoes, listaAvaliacoes, ignoradas);
    }

    private static List<T> Ler<T>(Stream arquivo, string nome, string[] obrigatorias, Func<Dictionary<string, string>, int, T> linha)
    {
        using var leitor = new StreamReader(arquivo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var cabecalho = leitor.ReadLine()?.Split(',').Select(c => c.Trim().TrimStart('﻿').ToLowerInvariant()).ToArray() ?? [];
        var faltando = obrigatorias.Where(o => !cabecalho.Contains(o)).ToList();
        if (faltando.Count > 0) throw new ArquivoInvalidoException($"{nome}: faltam as colunas {string.Join(", ", faltando)}.");
        List<T> linhas = [];
        var numero = 1;
        while (leitor.ReadLine() is { } texto)
        {
            numero++;
            if (string.IsNullOrWhiteSpace(texto)) continue;
            var partes = texto.Split(',');
            if (partes.Length != cabecalho.Length) throw Erro(nome, numero, $"esperava {cabecalho.Length} colunas, veio {partes.Length}.");
            linhas.Add(linha(cabecalho.Zip(partes).ToDictionary(p => p.First, p => p.Second.Trim()), numero));
        }
        if (linhas.Count == 0) throw new ArquivoInvalidoException($"{nome}: o arquivo não tem nenhuma linha.");
        return linhas;
    }

    private static ArquivoInvalidoException Erro(string nome, int linha, string problema) => new($"{nome}, linha {linha}: {problema}");

    private static HashSet<string> Colunas(string? cabecalho) =>
        (cabecalho ?? "").Split(',').Select(c => c.Trim().TrimStart('﻿').ToLowerInvariant()).ToHashSet();

    private static string Modelo(Dictionary<string, string> c, string nome, int n) =>
        NomeDeModelo().IsMatch(c["modelo"]) ? c["modelo"] : throw Erro(nome, n, "o nome do modelo usa só letras minúsculas, números, _, . e - (até 60).");

    private static AlvoModelo Alvo(Dictionary<string, string> c, string nome, int n) => c["alvo"].ToLowerInvariant() switch
    {
        "ndvi" => AlvoModelo.Ndvi,
        "ndti" => AlvoModelo.Ndti,
        _ => throw Erro(nome, n, "o alvo precisa ser ndvi ou ndti."),
    };

    private static string Zona(Dictionary<string, string> c, string nome, int n) =>
        c["zona"].Length > 0 ? c["zona"] : throw Erro(nome, n, "falta a zona.");

    private static int Horizonte(Dictionary<string, string> c, string nome, int n) =>
        int.TryParse(c["horizonte_dias"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var h) && h is >= 1 and <= 365
            ? h : throw Erro(nome, n, "o horizonte vai de 1 a 365 dias.");

    private static DateOnly Data(Dictionary<string, string> c, string coluna, string nome, int n) =>
        DateOnly.TryParseExact(c[coluna], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d : throw Erro(nome, n, $"{coluna} precisa ser uma data AAAA-MM-DD.");

    private static double Numero(Dictionary<string, string> c, string coluna, string nome, int n) =>
        double.TryParse(c[coluna], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)
            ? v : throw Erro(nome, n, $"{coluna} precisa ser um número.");

    private static double Indice(Dictionary<string, string> c, string coluna, int n)
    {
        var v = Numero(c, coluna, "previsoes.csv", n);
        return v is >= -1 and <= 1 ? v : throw Erro("previsoes.csv", n, $"{coluna} fora de −1 a 1: não é um índice.");
    }

    [GeneratedRegex("^[a-z0-9_.-]{1,60}$")]
    private static partial Regex NomeDeModelo();
}
