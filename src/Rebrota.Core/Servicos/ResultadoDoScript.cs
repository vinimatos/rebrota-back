using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Uma linha do <c>serie_cenas.csv</c>: uma cena (imagem) numa zona.</summary>
public sealed record LinhaCena(
    int Linha, DateOnly Data, string Cena, double? NuvemCena, string Zona, double PctLimpa,
    double? Ndvi, double? Ndti, double? NdviP25, double? NdviP75);

public sealed class ArquivoInvalidoException(string mensagem) : Exception(mensagem);

public enum ArquivoDoScript { Desconhecido, SerieCenas, SerieMensal }

/// <summary>Uma linha do <c>serie_mensal.csv</c>: mediana do mês numa zona.</summary>
public sealed record LinhaMensal(string Zona, int Ano, int Mes, double? Ndvi, double? Ndti, int? Cenas);

/// <param name="MesesComEmpate">Meses que só batem com outra escolha entre cenas empatadas no mesmo dia.</param>
public sealed record ConferenciaMensal(int MesesConferidos, IReadOnlyList<string> Divergencias, int MesesComEmpate = 0)
{
    public bool Confere => Divergencias.Count == 0;
}

public sealed record ImagemParaGravar(string Cena, DateOnly Data, string Satelite, double? NuvemCena);

public sealed record LeituraParaGravar(Guid AreaId, string Cena, double Ndvi, double Ndti, double? NdviP25, double? NdviP75, double PctLimpa, bool Valida);

/// <summary>O que vai para o banco e o que fica de fora, com o motivo.</summary>
public sealed record PlanoImportacao(
    IReadOnlyList<ImagemParaGravar> Imagens,
    IReadOnlyList<LeituraParaGravar> Leituras,
    IReadOnlyDictionary<string, int> ZonasIgnoradas,
    IReadOnlyList<string> CenasRecusadas,
    int LinhasSemPixelLimpo);

/// <summary>
/// Enquanto o job Python roda na máquina do responsável, o resultado dele (<c>serie_cenas.csv</c>) é
/// enviado pela área técnica. Aqui ficam as regras de leitura do arquivo, as mesmas que o job usaria
/// ao gravar direto no banco:
/// <list type="bullet">
/// <item>cada zona do script vai para a área ativa de mesmo nome ("area_aberta" → "Área aberta"); a zona
/// "fazenda" (fazenda inteira) e zonas sem área ficam de fora;</item>
/// <item>leitura válida com 80% ou mais da área sem nuvem; as outras são gravadas para auditoria;</item>
/// <item>trava de sanidade: se aparecer índice fora de −1 a 1, nada daquela imagem é gravado;</item>
/// <item>mesma cena repetida para a mesma área: fica a de mais área limpa.</item>
/// </list>
/// </summary>
public static partial class ResultadoDoScript
{
    public const double MinimoAreaLimpa = 80;

    private static readonly string[] Obrigatorias = ["data", "item", "zona", "pixels_validos_pct", "ndvi", "ndti"];

    public static IReadOnlyList<LinhaCena> Ler(Stream arquivo)
    {
        using var leitor = new StreamReader(arquivo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var cabecalho = leitor.ReadLine()?.Split(',').Select(c => c.Trim().ToLowerInvariant()).ToList()
            ?? throw new ArquivoInvalidoException("O arquivo está vazio.");
        var faltando = Obrigatorias.Where(c => !cabecalho.Contains(c)).ToList();
        if (faltando.Count > 0)
            throw new ArquivoInvalidoException(
                $"Não parece o serie_cenas.csv do script: faltam as colunas {string.Join(", ", faltando)}.");
        int Coluna(string nome) => cabecalho.IndexOf(nome);

        List<LinhaCena> linhas = [];
        var numero = 1;
        while (leitor.ReadLine() is { } texto)
        {
            numero++;
            if (string.IsNullOrWhiteSpace(texto)) continue;
            var campos = texto.Split(',');
            if (campos.Length < cabecalho.Count)
                throw new ArquivoInvalidoException($"Linha {numero}: esperava {cabecalho.Count} colunas e veio {campos.Length}.");
            string Campo(string nome) => Coluna(nome) is var i and >= 0 ? campos[i].Trim() : "";

            if (!DateOnly.TryParseExact(Campo("data")[..Math.Min(10, Campo("data").Length)], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
                throw new ArquivoInvalidoException($"Linha {numero}: data inválida \"{Campo("data")}\" (esperado AAAA-MM-DD).");
            var cena = Campo("item");
            if (cena.Length == 0) throw new ArquivoInvalidoException($"Linha {numero}: sem o id da cena (coluna item).");
            var pct = Numero(Campo("pixels_validos_pct"), numero, "pixels_validos_pct")
                ?? throw new ArquivoInvalidoException($"Linha {numero}: sem o % da zona sem nuvem.");

            linhas.Add(new LinhaCena(numero, data, cena, Numero(Campo("nuvem_cena_pct"), numero, "nuvem_cena_pct"), Campo("zona"), pct,
                Numero(Campo("ndvi"), numero, "ndvi"), Numero(Campo("ndti"), numero, "ndti"),
                Numero(Campo("ndvi_p25"), numero, "ndvi_p25"), Numero(Campo("ndvi_p75"), numero, "ndvi_p75")));
        }
        if (linhas.Count == 0) throw new ArquivoInvalidoException("O arquivo não tem nenhuma linha de dados.");
        return linhas;
    }

    // O pandas grava NaN como campo vazio
    private static double? Numero(string texto, int linha, string coluna)
    {
        if (texto.Length == 0 || texto.Equals("nan", StringComparison.OrdinalIgnoreCase)) return null;
        return double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var valor) && double.IsFinite(valor)
            ? valor
            : throw new ArquivoInvalidoException($"Linha {linha}: valor inválido \"{texto}\" na coluna {coluna}.");
    }

    public static PlanoImportacao Planejar(IReadOnlyList<LinhaCena> linhas, IEnumerable<(Guid Id, string Nome)> areasAtivas)
    {
        var areaPorZona = areasAtivas.GroupBy(a => NomeDeZona(a.Nome)).ToDictionary(g => g.Key, g => g.First().Id);

        // Trava de sanidade: uma linha com índice fora de [-1, 1] derruba a imagem inteira
        var recusadas = linhas
            .Where(l => Fora(l.Ndvi) || Fora(l.Ndti) || Fora(l.NdviP25) || Fora(l.NdviP75))
            .Select(l => l.Cena).ToHashSet(StringComparer.Ordinal);

        var ignoradas = new Dictionary<string, int>(StringComparer.Ordinal);
        var semPixel = 0;
        var leituras = new Dictionary<(Guid, string), LeituraParaGravar>();
        foreach (var l in linhas.Where(l => !recusadas.Contains(l.Cena)))
        {
            if (!areaPorZona.TryGetValue(NomeDeZona(l.Zona), out var areaId))
            {
                ignoradas[l.Zona] = ignoradas.GetValueOrDefault(l.Zona) + 1;
                continue;
            }
            if (l.Ndvi is not { } ndvi || l.Ndti is not { } ndti)
            {
                semPixel++;
                continue;
            }
            var leitura = new LeituraParaGravar(areaId, l.Cena, ndvi, ndti, l.NdviP25, l.NdviP75, Math.Clamp(l.PctLimpa, 0, 100), l.PctLimpa >= MinimoAreaLimpa);
            if (!leituras.TryGetValue((areaId, l.Cena), out var anterior) || leitura.PctLimpa > anterior.PctLimpa)
                leituras[(areaId, l.Cena)] = leitura;
        }

        var cenasUsadas = leituras.Values.Select(l => l.Cena).ToHashSet(StringComparer.Ordinal);
        var imagens = linhas
            .Where(l => cenasUsadas.Contains(l.Cena))
            .GroupBy(l => l.Cena, StringComparer.Ordinal)
            .Select(g => new ImagemParaGravar(g.Key, g.First().Data, Satelite(g.Key), g.First().NuvemCena is { } n ? Math.Clamp(n, 0, 100) : null))
            .ToList();

        return new PlanoImportacao(imagens, [.. leituras.Values], ignoradas, [.. recusadas.Order(StringComparer.Ordinal)], semPixel);
    }

    private static bool Fora(double? valor) => valor is < -1 or > 1;

    /// <summary>
    /// O <c>cenas_brutas.csv</c> que o script deixa na pasta resultado/ para reaproveitar na próxima rodada: tem o mesmo
    /// cabeçalho do <c>serie_cenas.csv</c>, mas com o Landsat antes do ajuste entre satélites. Só o nome o separa.
    /// </summary>
    public static bool EhCenasBrutas(string? nomeArquivo) =>
        (nomeArquivo ?? "").Split('/', '\\')[^1].StartsWith("cenas_brutas", StringComparison.OrdinalIgnoreCase);

    /// <summary>Qual arquivo do script é este, pela primeira linha (cabeçalho).</summary>
    public static ArquivoDoScript Identificar(string? cabecalho)
    {
        var colunas = (cabecalho ?? "").Split(',').Select(c => c.Trim().TrimStart('﻿').ToLowerInvariant()).ToHashSet();
        if (colunas.IsSupersetOf(Obrigatorias)) return ArquivoDoScript.SerieCenas;
        if (colunas.IsSupersetOf(["zona", "ano", "mes", "ndvi", "ndti"])) return ArquivoDoScript.SerieMensal;
        return ArquivoDoScript.Desconhecido;
    }

    /// <summary>Lê o <c>serie_mensal.csv</c> (mediana mensal por zona, calculada pelo script).</summary>
    public static IReadOnlyList<LinhaMensal> LerMensal(Stream arquivo)
    {
        using var leitor = new StreamReader(arquivo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var cabecalho = leitor.ReadLine()?.Split(',').Select(c => c.Trim().ToLowerInvariant()).ToList()
            ?? throw new ArquivoInvalidoException("O arquivo serie_mensal.csv está vazio.");
        int Coluna(string nome) => cabecalho.IndexOf(nome) is var i and >= 0
            ? i
            : throw new ArquivoInvalidoException($"Não parece o serie_mensal.csv do script: falta a coluna {nome}.");
        var (zona, ano, mes, ndvi, ndti) = (Coluna("zona"), Coluna("ano"), Coluna("mes"), Coluna("ndvi"), Coluna("ndti"));
        var cenas = cabecalho.IndexOf("cenas");

        List<LinhaMensal> linhas = [];
        var numero = 1;
        while (leitor.ReadLine() is { } texto)
        {
            numero++;
            if (string.IsNullOrWhiteSpace(texto)) continue;
            var c = texto.Split(',');
            if (c.Length < cabecalho.Count)
                throw new ArquivoInvalidoException($"serie_mensal.csv, linha {numero}: esperava {cabecalho.Count} colunas e veio {c.Length}.");
            if (!int.TryParse(c[ano], CultureInfo.InvariantCulture, out var a) || !int.TryParse(c[mes], CultureInfo.InvariantCulture, out var m) || m is < 1 or > 12)
                throw new ArquivoInvalidoException($"serie_mensal.csv, linha {numero}: ano ou mês inválido.");
            linhas.Add(new LinhaMensal(c[zona].Trim(), a, m,
                Numero(c[ndvi].Trim(), numero, "ndvi"), Numero(c[ndti].Trim(), numero, "ndti"),
                cenas >= 0 && int.TryParse(c[cenas], CultureInfo.InvariantCulture, out var n) ? n : null));
        }
        return linhas;
    }

    /// <summary>
    /// Confere a mediana mensal que o sistema calcula das cenas com a que o script gravou no serie_mensal.csv.
    /// No mesmo dia vale uma foto: o Sentinel-2 antes do Landsat e, entre as do mesmo satélite, a de mais área
    /// limpa. Pode haver duas versões da mesma cena (processamentos _0 e _1 da ESA) com a mesma área
    /// limpa; o script antigo escolhia entre elas ao acaso. Por isso um mês só diverge se nenhuma escolha
    /// entre as cenas empatadas chega ao valor do script. Divergência de verdade indica arquivos de rodadas
    /// diferentes ou mudança na regra de um dos lados.
    /// </summary>
    public static ConferenciaMensal Conferir(IEnumerable<LinhaCena> cenas, IEnumerable<LinhaMensal> mensal)
    {
        const double Tolerancia = 1e-6;
        // Por zona e mês: para cada dia, os valores possíveis (todas as cenas com a maior área limpa do dia)
        var candidatos = cenas
            .Where(l => l.PctLimpa >= MinimoAreaLimpa && l.Ndvi is not null && l.Ndti is not null)
            .GroupBy(l => (l.Zona, l.Data))
            .Select(g => g.Any(l => !EhLandsat(l.Cena)) ? g.Where(l => !EhLandsat(l.Cena)).ToList() : g.ToList())
            .Select(dia => (dia[0].Zona, dia[0].Data, Opcoes: dia.Where(l => l.PctLimpa == dia.Max(x => x.PctLimpa)).ToList()))
            .GroupBy(d => (d.Zona, d.Data.Year, d.Data.Month))
            .ToDictionary(g => g.Key, g => g.Select(d => d.Opcoes).ToList());
        var doScript = mensal.ToDictionary(l => (l.Zona, l.Ano, l.Mes));

        List<string> divergencias = [];
        var empates = 0;
        foreach (var (chave, s) in doScript.OrderBy(p => p.Key))
        {
            var mes = $"{chave.Zona} {chave.Mes:00}/{chave.Ano}";
            if (!candidatos.TryGetValue(chave, out var dias))
            {
                divergencias.Add($"{mes}: está no serie_mensal.csv e não nas cenas");
                continue;
            }
            bool Bate(LinhaCena[] escolha) =>
                Math.Abs(LeituraDoPastoService.Mediana([.. escolha.Select(l => l.Ndvi!.Value)]) - (s.Ndvi ?? double.NaN)) <= Tolerancia &&
                Math.Abs(LeituraDoPastoService.Mediana([.. escolha.Select(l => l.Ndti!.Value)]) - (s.Ndti ?? double.NaN)) <= Tolerancia;

            var padrao = dias.Select(d => d.OrderBy(l => l.Cena, StringComparer.Ordinal).First()).ToArray();
            if (Bate(padrao)) continue;
            if (Combinacoes(dias).Any(Bate)) { empates++; continue; }
            divergencias.Add($"{mes}: NDVI {LeituraDoPastoService.Mediana([.. padrao.Select(l => l.Ndvi!.Value)]):0.0000} nas cenas e {s.Ndvi:0.0000} no mensal");
        }
        divergencias.AddRange(candidatos.Keys.Where(k => !doScript.ContainsKey(k)).Order()
            .Select(k => $"{k.Zona} {k.Month:00}/{k.Year}: está nas cenas e não no serie_mensal.csv"));
        return new ConferenciaMensal(doScript.Count, divergencias, empates);
    }

    // Todas as escolhas de uma cena por dia (no máximo 2^10, mais que suficiente para um mês)
    private static IEnumerable<LinhaCena[]> Combinacoes(List<List<LinhaCena>> dias)
    {
        IEnumerable<LinhaCena[]> resultado = [[]];
        foreach (var opcoes in dias)
            resultado = resultado.SelectMany(parcial => opcoes.Select(o => (LinhaCena[])[.. parcial, o]));
        return resultado.Take(1024);
    }

    /// <summary>"Área aberta" → "area_aberta", como o script nomeia as zonas.</summary>
    public static string NomeDeZona(string nome)
    {
        var semAcento = new StringBuilder();
        foreach (var c in nome.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) semAcento.Append(c);
        return NaoAlfanumerico().Replace(semAcento.ToString(), "_").Trim('_');
    }

    /// <summary>"S2B_24LUM_20240105_0_L2A" → "sentinel-2b"; "LC08_L2SP_216068_20240910_02_T1" → "landsat-8".</summary>
    public static string Satelite(string cena) =>
        PrefixoLandsat().Match(cena) is { Success: true } l ? $"landsat-{l.Groups[1].Value}"
        : PrefixoSentinel().Match(cena) is { Success: true } m ? $"sentinel-2{m.Groups[1].Value.ToLowerInvariant()}" : "sentinel-2";

    /// <summary>
    /// Cena do Landsat (5, 7, 8 ou 9). O script já manda o Landsat na escala do Sentinel-2 (ajuste medido na própria
    /// fazenda); no mesmo dia, o Sentinel-2 vem antes, por ter o pixel menor (10 m contra 30 m).
    /// </summary>
    public static bool EhLandsat(string cena) => PrefixoLandsat().IsMatch(cena);

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NaoAlfanumerico();

    [GeneratedRegex("^S2([A-Z])_", RegexOptions.IgnoreCase)]
    private static partial Regex PrefixoSentinel();

    // LC08/LC09 (OLI), LE07 (ETM+), LT05 (TM), LO08 (só OLI)
    [GeneratedRegex("^L[CTEO]0([0-9])_", RegexOptions.IgnoreCase)]
    private static partial Regex PrefixoLandsat();
}

/// <summary>Leitura válida de um dia, para o cálculo da faixa normal.</summary>
public sealed record LeituraDoDia(DateOnly Data, double Ndvi, double Ndti);

/// <summary>
/// Faixa normal como o script calcula: mediana mensal de cada ano anterior ao atual e, sobre essas
/// medianas, p25, mediana, p75 (interpolação linear, igual ao pandas), menor e maior.
/// </summary>
public static class CalculoFaixaNormal
{
    public static IReadOnlyList<FaixaMes> Calcular(IEnumerable<LeituraDoDia> validas, int anoAtual)
    {
        var anteriores = validas.Where(l => l.Data.Year < anoAtual).ToList();
        List<FaixaMes> faixas = [];
        foreach (var indice in new[] { Indice.Ndvi, Indice.Ndti })
        {
            for (var mes = 1; mes <= 12; mes++)
            {
                var porAno = anteriores
                    .Where(l => l.Data.Month == mes)
                    .GroupBy(l => l.Data.Year)
                    .ToDictionary(g => g.Key, g => Math.Round(LeituraDoPastoService.Mediana([.. g.Select(l => indice == Indice.Ndvi ? l.Ndvi : l.Ndti)]), 6));
                if (porAno.Count == 0) continue;
                var valores = porAno.Values.Order().ToList();
                faixas.Add(new FaixaMes(indice, mes, Quantil(valores, 0.25), Quantil(valores, 0.5), Quantil(valores, 0.75),
                    valores[0], valores[^1], porAno));
            }
        }
        return faixas;
    }

    internal static double Quantil(IReadOnlyList<double> ordenados, double q)
    {
        var posicao = (ordenados.Count - 1) * q;
        var baixo = (int)Math.Floor(posicao);
        var alto = (int)Math.Ceiling(posicao);
        return Math.Round(ordenados[baixo] + (ordenados[alto] - ordenados[baixo]) * (posicao - baixo), 6);
    }
}
