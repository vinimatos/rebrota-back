using System.Globalization;
using System.Text;
using System.Text.Json;
using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Chuva de um dia na fazenda.</summary>
public sealed record ChuvaDia(DateOnly Data, double Mm);

/// <summary>Chuva gravada no banco, com a fonte (<c>pluviometro</c>, <c>chirps_v3_sat</c>, <c>chirps_v3_rnl</c>).</summary>
public sealed record ChuvaGravada(DateOnly Data, double Mm, string Fonte);

/// <summary>De onde veio a chuva de uma janela: o pluviômetro do produtor, a estimativa por satélite, os dois ou nada.</summary>
public enum OrigemChuva { Pluviometro, Satelite, Ambos, SemDado }

/// <summary>A chuva que molhou o chão nos últimos <see cref="Dias"/> dias (até hoje) e de onde ela veio.</summary>
public sealed record ChuvaAcumulada(int Dias, double Mm, OrigemChuva Origem);

/// <summary>A chuva de um período separada em chuva que molhou o chão (dias de 5 mm ou mais) e garoa.</summary>
public sealed record ChuvaSeparada(double Molhou, double Garoa, int DiasQueMolharam, int DiasDeGaroa)
{
    public double Total => Molhou + Garoa;
}

/// <summary>Dias seguidos sem chuva que molhasse o chão (todos com dado e com menos de <see cref="ServicoChuva.ChuvaQueMolha"/> mm).</summary>
public sealed record Estiagem(DateOnly Inicio, DateOnly Fim)
{
    public int Dias => Fim.DayNumber - Inicio.DayNumber + 1;
}

/// <summary>
/// Os números da chuva de um período, para o histórico do clima: a chuva separada (com os dias que molharam e
/// os de garoa), quantos dias do período têm dado e o maior trecho sem chuva que molhasse o chão.
/// </summary>
public sealed record IndicadoresDeChuva(ChuvaSeparada Chuva, int DiasComDado, int DiasNoPeriodo, Estiagem? MaiorEstiagem)
{
    /// <summary>Todos os dias do período com dado: dá para comparar com outro período completo.</summary>
    public bool Completo => DiasComDado == DiasNoPeriodo;
}

/// <summary>Conferência de um mês na área técnica: o que o satélite e o pluviômetro dizem e o que o produtor vê.</summary>
public sealed record MesConferido(int Ano, int Mes, ChuvaSeparada? Satelite, int DiasDeSatelite, double? Pluviometro, int DiasLancados,
    bool UsaPluviometro, ChuvaSeparada NaTela);

/// <summary>Um dia da previsão: chuva prevista e chance (nula quando o modelo não informa).</summary>
/// <param name="Et0Mm">Evaporação de referência prevista no dia (mm), quando a Open-Meteo manda.</param>
public sealed record PrevisaoDia(DateOnly Data, double Mm, int? Chance, double? TemperaturaMax = null, int? UmidadeMin = null, double? Et0Mm = null);

/// <summary>A previsão mais recente da fazenda.</summary>
/// <param name="EmitidaEm">O dia da busca (com duas fontes, o da mais antiga das usadas).</param>
/// <param name="Fontes">De onde vieram os dias, a dos primeiros dias primeiro (nula: só a Open-Meteo, como antes).</param>
public sealed record Previsao(DateOnly EmitidaEm, IReadOnlyList<PrevisaoDia> Dias, IReadOnlyList<FontePrevisao>? Fontes = null);

/// <summary>
/// Como a área responde à chuva, aprendido com os dados dela: a chuva de um pulso (em <see cref="ServicoChuva.DiasDoPulso"/>
/// dias) a partir da qual ela costuma verdejar e em quantos dias isso aparece no satélite.
/// <see cref="LimiarMm"/> nulo: ainda não há eventos suficientes para dizer.
/// </summary>
public sealed record RespostaAChuva(double? LimiarMm, int? DiasAteVerdejar, int Pulsos, int Verdejaram)
{
    public bool Aprendida => LimiarMm is not null && DiasAteVerdejar is not null;
}

/// <summary>A média de chuva por ano, com o primeiro e o último ano que entraram na conta.</summary>
public sealed record ChuvaMediaDoAno(double Mm, int De, int Ate);

/// <summary>
/// Chuva × pasto, sem banco e sem tela. O número sai dos dados da própria fazenda, nunca de uma tabela
/// genérica. A previsão é sempre chance, nunca certeza, e vai numa linha separada do selo (que continua
/// mostrando só o que o satélite viu).
/// </summary>
public sealed class ServicoChuva(Frases frases)
{
    /// <summary>Um pulso de chuva: a chuva somada nos 15 dias a partir do primeiro dia de chuva depois de uma estiagem.</summary>
    public const int DiasDoPulso = 15;
    /// <summary>Dias seguidos com menos de <see cref="ChuvaMinimaDoDia"/> mm que separam um pulso do outro.</summary>
    public const int DiasDeEstiagem = 10;
    public const double ChuvaMinimaDoDia = 2;
    /// <summary>Subida do verde que conta como "verdejou".</summary>
    public const double SubidaQueVerdeja = 0.05;
    /// <summary>Até quantos dias depois do começo do pulso se espera o verde aparecer.</summary>
    public const int JanelaDeResposta = 45;
    /// <summary>A leitura de antes do pulso precisa ser de no máximo tantos dias antes dele.</summary>
    public const int LeituraAntesMaxima = 20;
    /// <summary>Pulsos que verdejaram necessários para dizer que a resposta foi aprendida.</summary>
    public const int MinimoQueVerdejaram = 3;
    /// <summary>Dias somados na previsão para comparar com o pulso.</summary>
    public const int DiasDaPrevisao = 10;
    /// <summary>
    /// Dia com menos que isso é garoa: o satélite soma muita garoa que nem molha o chão e que o produtor não
    /// chama de chuva. Nas telas, a chuva que molhou o chão vem primeiro e a garoa à parte.
    /// </summary>
    public const double ChuvaQueMolha = 5;
    public const string FontePluviometro = "pluviometro";

    // ------------------------------------------------------------------ série combinada

    /// <summary>
    /// A série de chuva da fazenda, um valor por dia até <paramref name="ate"/>. Mês com algum lançamento do
    /// pluviômetro usa só o pluviômetro: dia sem lançamento conta como sem chuva (somar a garoa do satélite
    /// por cima do que o produtor mediu inflava o total). Mês sem lançamento usa o satélite; com duas versões
    /// do CHIRPS no mesmo dia, fica a de nome menor, como antes.
    /// </summary>
    public static IReadOnlyList<ChuvaDia> Combinar(IEnumerable<ChuvaGravada> gravadas, DateOnly ate)
    {
        var lista = gravadas.Where(g => g.Data <= ate).ToList();
        var mesesDoPluviometro = lista.Where(g => g.Fonte == FontePluviometro).Select(g => (g.Data.Year, g.Data.Month)).ToHashSet();
        var dias = new SortedDictionary<DateOnly, double>();
        foreach (var (ano, mes) in mesesDoPluviometro)
        {
            var fim = new DateOnly(ano, mes, DateTime.DaysInMonth(ano, mes));
            for (var d = new DateOnly(ano, mes, 1); d <= fim && d <= ate; d = d.AddDays(1)) dias[d] = 0;
        }
        foreach (var g in lista.Where(g => g.Fonte == FontePluviometro)) dias[g.Data] = g.Mm;
        foreach (var dia in lista.Where(g => g.Fonte != FontePluviometro && !mesesDoPluviometro.Contains((g.Data.Year, g.Data.Month)))
                     .GroupBy(g => g.Data).Select(g => g.OrderBy(x => x.Fonte, StringComparer.Ordinal).First()))
            dias[dia.Data] = dia.Mm;
        return [.. dias.Select(d => new ChuvaDia(d.Key, d.Value))];
    }

    /// <summary>Separa a chuva que molhou o chão (dias de <see cref="ChuvaQueMolha"/> mm ou mais) da garoa.</summary>
    public static ChuvaSeparada Separar(IEnumerable<ChuvaDia> dias)
    {
        double molhou = 0, garoa = 0;
        int diasMolhou = 0, diasGaroa = 0;
        foreach (var d in dias)
        {
            if (d.Mm >= ChuvaQueMolha) { molhou += d.Mm; diasMolhou++; }
            else if (d.Mm > 0) { garoa += d.Mm; diasGaroa++; }
        }
        return new ChuvaSeparada(Math.Round(molhou, 1), Math.Round(garoa, 1), diasMolhou, diasGaroa);
    }

    /// <summary>
    /// Quanto chove por ano na fazenda, com a garoa (é o total que as publicações usam). Só entra ano fechado e com dado em
    /// todos os dias. Nulo com menos de <see cref="ServicoInverno.AnosMinimosNoResumo"/> anos assim.
    /// </summary>
    public static ChuvaMediaDoAno? MediaDoAno(IEnumerable<ChuvaDia> chuva, DateOnly hoje)
    {
        var anos = chuva.Where(c => c.Data.Year < hoje.Year).GroupBy(c => c.Data.Year)
            .Where(g => g.Select(c => c.Data).Distinct().Count() == (DateTime.IsLeapYear(g.Key) ? 366 : 365))
            .Select(g => (Ano: g.Key, Mm: g.Sum(c => c.Mm))).ToList();
        return anos.Count < ServicoInverno.AnosMinimosNoResumo ? null
            : new(anos.Average(a => a.Mm), anos.Min(a => a.Ano), anos.Max(a => a.Ano));
    }

    /// <summary>
    /// Os números da chuva de <paramref name="inicio"/> a <paramref name="fim"/> (inclusive). A chuva sai de
    /// <see cref="Separar"/>, a mesma conta das outras telas. No maior trecho sem chuva, um dia sem dado
    /// interrompe a contagem: não se sabe se choveu nele. Nulo sem nenhum dia seco com dado.
    /// </summary>
    public static IndicadoresDeChuva Indicadores(IEnumerable<ChuvaDia> chuva, DateOnly inicio, DateOnly fim)
    {
        var dias = chuva.Where(c => c.Data >= inicio && c.Data <= fim).GroupBy(c => c.Data).Select(g => g.First()).OrderBy(c => c.Data).ToList();
        Estiagem? maior = null;
        DateOnly? comeco = null;
        DateOnly anterior = default;
        foreach (var dia in dias)
        {
            if (dia.Mm >= ChuvaQueMolha || (comeco is not null && dia.Data != anterior.AddDays(1))) comeco = null;
            if (dia.Mm < ChuvaQueMolha)
            {
                comeco ??= dia.Data;
                var trecho = new Estiagem(comeco.Value, dia.Data);
                if (maior is null || trecho.Dias >= maior.Dias) maior = trecho;
            }
            anterior = dia.Data;
        }
        return new IndicadoresDeChuva(Separar(dias), dias.Count, fim < inicio ? 0 : fim.DayNumber - inicio.DayNumber + 1, maior);
    }

    /// <summary>Mês a mês desde <paramref name="desde"/>, para a área técnica conferir de onde veio o número da tela.</summary>
    public static IReadOnlyList<MesConferido> Conferir(IReadOnlyList<ChuvaGravada> gravadas, DateOnly desde, DateOnly ate)
    {
        var naTela = Combinar(gravadas, ate);
        var lista = new List<MesConferido>();
        for (var m = new DateOnly(desde.Year, desde.Month, 1); m <= ate; m = m.AddMonths(1))
        {
            bool DoMes(DateOnly d) => d.Year == m.Year && d.Month == m.Month && d <= ate;
            var satelite = gravadas.Where(g => g.Fonte != FontePluviometro && DoMes(g.Data)).GroupBy(g => g.Data)
                .Select(g => g.OrderBy(x => x.Fonte, StringComparer.Ordinal).First()).Select(g => new ChuvaDia(g.Data, g.Mm)).ToList();
            var pluviometro = gravadas.Where(g => g.Fonte == FontePluviometro && DoMes(g.Data)).ToList();
            lista.Add(new MesConferido(m.Year, m.Month, satelite.Count == 0 ? null : Separar(satelite), satelite.Count,
                pluviometro.Count == 0 ? null : Math.Round(pluviometro.Sum(p => p.Mm), 1), pluviometro.Count, pluviometro.Count > 0,
                Separar(naTela.Where(d => DoMes(d.Data)))));
        }
        lista.Reverse();
        return lista;
    }

    private FrasesPrevisao Textos => frases.Previsao;

    // ------------------------------------------------------------------ arquivos e API

    /// <summary>O <c>serie_chuva.csv</c> do script: data, mm, fonte. Linha com erro derruba o arquivo inteiro, com a linha na mensagem.</summary>
    public static (IReadOnlyList<ChuvaDia> Dias, string Fonte) LerSerieChuva(Stream arquivo)
    {
        using var leitor = new StreamReader(arquivo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var cabecalho = leitor.ReadLine();
        if (!EhSerieChuva(cabecalho)) throw new ArquivoInvalidoException("O arquivo de chuva precisa das colunas data, mm e fonte.");
        var colunas = Colunas(cabecalho);
        int iData = colunas.IndexOf("data"), iMm = colunas.IndexOf("mm"), iFonte = colunas.IndexOf("fonte");

        var dias = new Dictionary<DateOnly, double>();
        string? fonte = null;
        var numero = 1;
        while (leitor.ReadLine() is { } linha)
        {
            numero++;
            if (string.IsNullOrWhiteSpace(linha)) continue;
            var partes = linha.Split(',');
            if (partes.Length <= Math.Max(iData, Math.Max(iMm, iFonte))
                || !DateOnly.TryParseExact(partes[iData].Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
                || !double.TryParse(partes[iMm].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var mm)
                || mm is < 0 or > 1000)
                throw new ArquivoInvalidoException($"Linha {numero} do arquivo de chuva com data ou mm inválido: \"{linha}\".");
            var f = partes[iFonte].Trim();
            if (f is not ("chirps_v3_sat" or "chirps_v3_rnl"))
                throw new ArquivoInvalidoException($"Linha {numero}: fonte \"{f}\" desconhecida (esperado chirps_v3_sat ou chirps_v3_rnl).");
            if (fonte is not null && fonte != f)
                throw new ArquivoInvalidoException("O arquivo mistura fontes de chuva diferentes; rode o script com uma versão só.");
            fonte = f;
            dias[data] = Math.Round(mm, 1);
        }
        if (fonte is null) throw new ArquivoInvalidoException("O arquivo de chuva está vazio.");
        return ([.. dias.OrderBy(d => d.Key).Select(d => new ChuvaDia(d.Key, d.Value))], fonte);
    }

    public static bool EhSerieChuva(string? cabecalho) => Colunas(cabecalho) is var c && c.Contains("data") && c.Contains("mm") && c.Contains("fonte");

    private static List<string> Colunas(string? cabecalho) =>
        [.. (cabecalho ?? "").Split(',').Select(c => c.Trim().TrimStart('﻿').ToLowerInvariant())];

    /// <summary>
    /// Resposta da Open-Meteo (<c>daily.time</c>, <c>daily.precipitation_sum</c> e, se houver,
    /// <c>daily.precipitation_probability_max</c>, <c>daily.temperature_2m_max</c> e <c>daily.relative_humidity_2m_min</c>).
    /// Dia sem chuva prevista fica de fora; sem temperatura ou umidade, fica sem elas (e sem aviso de calor).
    /// </summary>
    public static IReadOnlyList<PrevisaoDia> LerOpenMeteo(string json)
    {
        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        if (raiz.TryGetProperty("error", out var erro) && erro.ValueKind == JsonValueKind.True)
            throw new InvalidOperationException("Open-Meteo recusou o pedido: " + (raiz.TryGetProperty("reason", out var r) ? r.GetString() : "sem motivo"));
        var diario = raiz.GetProperty("daily");
        var datas = diario.GetProperty("time").EnumerateArray().Select(d => DateOnly.ParseExact(d.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();
        var mm = diario.GetProperty("precipitation_sum").EnumerateArray().Select(Numero).ToList();
        List<double?> Opcional(string nome) => diario.TryGetProperty(nome, out var v)
            ? v.EnumerateArray().Select(Numero).ToList()
            : [.. datas.Select(_ => (double?)null)];
        var chance = Opcional("precipitation_probability_max");
        var temperatura = Opcional("temperature_2m_max");
        var umidade = Opcional("relative_humidity_2m_min");
        var et0 = Opcional("et0_fao_evapotranspiration");
        return [.. datas.Select((d, i) => (Data: d, Mm: mm.ElementAtOrDefault(i), Chance: chance.ElementAtOrDefault(i),
                Temperatura: temperatura.ElementAtOrDefault(i), Umidade: umidade.ElementAtOrDefault(i), Et0: et0.ElementAtOrDefault(i)))
            .Where(x => x.Mm is >= 0)
            .Select(x => new PrevisaoDia(x.Data, Math.Round(x.Mm!.Value, 1), x.Chance is { } p ? (int)Math.Round(Math.Clamp(p, 0, 100)) : null,
                x.Temperatura is >= -30 and <= 60 ? Math.Round(x.Temperatura.Value, 1) : null,
                x.Umidade is { } u ? (int)Math.Round(Math.Clamp(u, 0, 100)) : null,
                x.Et0 is >= 0 and <= 30 ? Math.Round(x.Et0.Value, 1) : null))];
    }

    private static double? Numero(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : null;

    // ------------------------------------------------------------------ resposta da área

    /// <summary>
    /// Aprende como a área responde à chuva. Cada pulso de chuva (estiagem, depois chuva) é conferido
    /// no satélite: o verde subiu pelo menos <see cref="SubidaQueVerdeja"/> até <see cref="JanelaDeResposta"/>
    /// dias depois, comparado com a última leitura antes do pulso? O limiar é a menor chuva de pulso a
    /// partir da qual a área verdejou em pelo menos 70% das vezes; os dias são a mediana do tempo até
    /// o verde aparecer nesses pulsos.
    /// </summary>
    public static RespostaAChuva Aprender(IReadOnlyList<ChuvaDia> chuva, IReadOnlyList<LeituraPonto> leituras)
    {
        var avaliados = PulsosAvaliados(chuva, leituras).Select(p => (p.Mm, Dias: p.Verdejou is { } v ? v.DayNumber - p.Inicio.DayNumber : (int?)null)).ToList();

        var verdejaram = avaliados.Where(a => a.Dias is not null).ToList();
        if (verdejaram.Count < MinimoQueVerdejaram) return new RespostaAChuva(null, null, avaliados.Count, verdejaram.Count);

        double? limiar = null;
        foreach (var candidato in verdejaram.Select(v => v.Mm).Distinct().Order())
        {
            var acima = avaliados.Where(a => a.Mm >= candidato).ToList();
            if (acima.Count(a => a.Dias is not null) >= 0.7 * acima.Count) { limiar = Math.Round(candidato, 0); break; }
        }
        var dias = verdejaram.Where(v => limiar is null || v.Mm >= limiar).Select(v => v.Dias!.Value).Order().ToList();
        int? mediana = dias.Count == 0 ? null : dias[dias.Count / 2];
        return new RespostaAChuva(limiar, mediana, avaliados.Count, verdejaram.Count);
    }

    /// <summary>
    /// Cada pulso de chuva que dá para conferir no satélite (com leitura antes e depois): começo, chuva
    /// somada e o dia em que o verde apareceu (nulo se não verdejou na janela).
    /// </summary>
    public static IReadOnlyList<(DateOnly Inicio, double Mm, DateOnly? Verdejou)> PulsosAvaliados(IReadOnlyList<ChuvaDia> chuva, IReadOnlyList<LeituraPonto> leituras)
    {
        var validas = leituras.Where(l => l.Valida).OrderBy(l => l.Data).ToList();
        var lista = new List<(DateOnly, double, DateOnly?)>();
        foreach (var (inicio, mm) in Pulsos(chuva))
        {
            var antes = validas.LastOrDefault(l => l.Data < inicio);
            if (antes is null || inicio.DayNumber - antes.Data.DayNumber > LeituraAntesMaxima) continue;
            var depois = validas.Where(l => l.Data > inicio && l.Data.DayNumber - inicio.DayNumber <= JanelaDeResposta).ToList();
            if (depois.Count == 0) continue;
            lista.Add((inicio, mm, depois.FirstOrDefault(l => l.Ndvi - antes.Ndvi >= SubidaQueVerdeja)?.Data));
        }
        return lista;
    }

    /// <summary>Pulsos de chuva: começo e chuva somada em <see cref="DiasDoPulso"/> dias. Dias sem dado contam como sem chuva.</summary>
    public static IReadOnlyList<(DateOnly Inicio, double Mm)> Pulsos(IReadOnlyList<ChuvaDia> chuva)
    {
        var porDia = chuva.ToDictionary(c => c.Data, c => c.Mm);
        var pulsos = new List<(DateOnly, double)>();
        var secos = DiasDeEstiagem; // o começo da série conta como depois de uma estiagem
        foreach (var dia in chuva.OrderBy(c => c.Data))
        {
            if (dia.Mm < ChuvaMinimaDoDia) { secos++; continue; }
            if (secos >= DiasDeEstiagem)
            {
                var soma = Enumerable.Range(0, DiasDoPulso).Sum(i => porDia.GetValueOrDefault(dia.Data.AddDays(i)));
                pulsos.Add((dia.Data, Math.Round(soma, 1)));
            }
            secos = 0;
        }
        return pulsos;
    }

    // ------------------------------------------------------------------ cruzamento com a previsão

    /// <summary>
    /// "O que pode vir": a chuva prevista nos próximos <see cref="DiasDaPrevisao"/> dias contra o que
    /// costuma fazer a área verdejar, e a linha da fonte. Nulo sem previsão recente (de até 2 dias).
    /// </summary>
    public (string Frase, string Fonte)? OQuePodeVir(Previsao? previsao, RespostaAChuva resposta, TipoArea tipo, DateOnly hoje)
    {
        if (previsao is null || hoje.DayNumber - previsao.EmitidaEm.DayNumber > 2) return null;
        var futuro = previsao.Dias.Where(d => d.Data >= hoje).OrderBy(d => d.Data).ToList();
        if (futuro.Count == 0) return null;
        var proximos = futuro.Where(d => d.Data.DayNumber - hoje.DayNumber < DiasDaPrevisao).ToList();
        var mm = proximos.Sum(d => d.Mm);
        var total15 = futuro.Sum(d => d.Mm);
        var chance = proximos.Select(d => d.Chance).OfType<int>().DefaultIfEmpty(-1).Max();
        var sujeito = tipo == TipoArea.Caatinga ? Textos.SujeitoCaatinga : Textos.SujeitoPasto;
        var fonte = Preencher(Textos.Fonte, ("data", Datas.PorExtenso(previsao.EmitidaEm, hoje)),
            ("quem", ServicoPrevisaoDoTempo.Quem(frases.PrevisaoDoTempo, previsao)));

        string frase;
        if (total15 < 1)
            frase = Preencher(Textos.SemChuva, ("dias", futuro.Count), ("sujeito", sujeito));
        else if (!resposta.Aprendida)
            frase = Preencher(Textos.Aprendendo, ("mm", Numeros.UmaCasa((decimal)Math.Round(mm, 0))), ("dias", DiasDaPrevisao));
        else if (mm >= resposta.LimiarMm)
        {
            var abertura = chance >= 60 ? Textos.BoaChance : chance >= 0 ? Textos.PodeVir : Textos.PrevisaoMostra;
            frase = Preencher(abertura, ("chance", chance), ("mm", Numeros.UmaCasa((decimal)Math.Round(mm, 0))), ("dias", DiasDaPrevisao))
                + " " + Preencher(Textos.SeVier, ("sujeito", sujeito), ("n", resposta.DiasAteVerdejar!.Value));
        }
        else
            frase = Preencher(Textos.Fraca, ("sujeito", sujeito));
        return (Datas.Maiuscula(frase), fonte);
    }

    // ------------------------------------------------------------------ pluviômetro e resumo

    /// <summary>Chuva do pluviômetro: de 0 a 500 mm, de até um ano atrás até hoje. Devolve o erro do campo (mm ou data), ou nulo.</summary>
    public static (string? ErroMm, string? ErroData) ValidarPluviometro(double? mm, DateOnly? data, DateOnly hoje) =>
        (mm is null or < 0 or > 500 ? "Informe quantos milímetros choveu, de 0 a 500, ex.: 12,5." : null,
         data is null ? "Informe o dia da chuva."
            : data > hoje ? "A chuva não pode ser depois de hoje."
            : data < hoje.AddYears(-1) ? "Lance chuvas de até um ano atrás." : null);

    /// <summary>
    /// Números da aba Chuva: a chuva que molhou o chão no mês até hoje e nos últimos 30 dias, e a última chuva
    /// que molhou (dia de <see cref="ChuvaQueMolha"/> mm ou mais).
    /// </summary>
    public static (double Mes, double Ultimos30, ChuvaDia? Ultima) Resumo(IReadOnlyList<ChuvaDia> chuva, DateOnly hoje)
    {
        var mes = Separar(chuva.Where(c => c.Data.Year == hoje.Year && c.Data.Month == hoje.Month && c.Data <= hoje)).Molhou;
        var ultimos = Separar(chuva.Where(c => c.Data <= hoje && hoje.DayNumber - c.Data.DayNumber < 30)).Molhou;
        var ultima = chuva.Where(c => c.Data <= hoje && c.Mm >= ChuvaQueMolha).MaxBy(c => c.Data);
        return (mes, ultimos, ultima);
    }

    /// <summary>Se a série tem algum dia com dado nos últimos <paramref name="dias"/> dias até hoje.</summary>
    public static bool TemDado(IReadOnlyList<ChuvaDia> chuva, DateOnly hoje, int dias) =>
        chuva.Any(c => c.Data <= hoje && hoje.DayNumber - c.Data.DayNumber < dias);

    /// <summary>Se a série tem algum dia com dado no mês de hoje.</summary>
    public static bool TemDadoNoMes(IReadOnlyList<ChuvaDia> chuva, DateOnly hoje) =>
        chuva.Any(c => c.Data.Year == hoje.Year && c.Data.Month == hoje.Month && c.Data <= hoje);

    /// <summary>Dias da previsão usados na média da evaporação.</summary>
    public const int DiasDaEvaporacao = 7;

    /// <summary>
    /// A evaporação prevista para os próximos dias (média da ET0 dos dias de hoje em diante que têm o valor, até
    /// <see cref="DiasDaEvaporacao"/>), com a frase. Nula sem previsão ou sem o valor.
    /// </summary>
    public string? FraseEvaporacao(Previsao? previsao, DateOnly hoje)
    {
        var dias = (previsao?.Dias ?? []).Where(d => d.Data >= hoje && d.Et0Mm is not null).Take(DiasDaEvaporacao).ToList();
        if (dias.Count == 0) return null;
        var media = Math.Round(dias.Average(d => d.Et0Mm!.Value), 1);
        return Preencher(frases.Chuva.Evaporacao, ("dias", dias.Count), ("mm", Numeros.UmaCasa((decimal)media)));
    }

    /// <summary>As janelas da aba Chuva: 7, 30 e 90 dias.</summary>
    public static readonly int[] Janelas = [7, 30, 90];

    /// <summary>
    /// A chuva que molhou o chão em cada janela (a mesma regra da tela: mês com pluviômetro usa só o pluviômetro) e de
    /// onde ela veio: pelos dias da janela, quantos estão em mês com pluviômetro e quantos têm só satélite.
    /// </summary>
    public static IReadOnlyList<ChuvaAcumulada> Acumulados(IReadOnlyList<ChuvaGravada> gravadas, DateOnly hoje)
    {
        var naTela = Combinar(gravadas, hoje);
        var mesesDoPluviometro = gravadas.Where(g => g.Fonte == FontePluviometro).Select(g => (g.Data.Year, g.Data.Month)).ToHashSet();
        var diasComSatelite = gravadas.Where(g => g.Fonte != FontePluviometro).Select(g => g.Data).ToHashSet();
        return [.. Janelas.Select(dias =>
        {
            var desde = hoje.AddDays(-(dias - 1));
            var mm = Separar(naTela.Where(c => c.Data >= desde && c.Data <= hoje)).Molhou;
            bool pluviometro = false, satelite = false;
            for (var d = desde; d <= hoje; d = d.AddDays(1))
            {
                if (mesesDoPluviometro.Contains((d.Year, d.Month))) pluviometro = true;
                else if (diasComSatelite.Contains(d)) satelite = true;
            }
            var origem = (pluviometro, satelite) switch
            {
                (true, true) => OrigemChuva.Ambos,
                (true, false) => OrigemChuva.Pluviometro,
                (false, true) => OrigemChuva.Satelite,
                _ => OrigemChuva.SemDado,
            };
            return new ChuvaAcumulada(dias, mm, origem);
        })];
    }

    /// <summary>Frases da aba Chuva: a chuva que molhou no mês, a garoa à parte e a última chuva.</summary>
    public IReadOnlyList<string> FrasesResumo(IReadOnlyList<ChuvaDia> chuva, DateOnly hoje)
    {
        var t = frases.Chuva;
        var (_, ultimos30, ultima) = Resumo(chuva, hoje);
        var diasDoMes = chuva.Where(c => c.Data.Year == hoje.Year && c.Data.Month == hoje.Month && c.Data <= hoje).ToList();
        var doMes = Separar(diasDoMes);
        var nomeMes = Datas.NomeDoMes(hoje.Month);
        // Sem nenhum dia com dado no mês (o satélite chega com semanas de atraso), não dá para dizer que não choveu
        var lista = new List<string>
        {
            diasDoMes.Count == 0 ? Preencher(t.MesSemDado, ("mes", nomeMes))
            : doMes.Molhou > 0 ? Preencher(t.Mes, ("mes", nomeMes), ("mm", Numeros.UmaCasa((decimal)doMes.Molhou)))
            : Preencher(t.MesSemChuva, ("mes", nomeMes)),
        };
        if (doMes.Garoa >= 1)
            lista.Add(Preencher(t.Garoa, ("mm", Numeros.UmaCasa((decimal)Math.Round(doMes.Garoa, 0))), ("dias", doMes.DiasDeGaroa), ("limite", ChuvaQueMolha)));
        if (ultimos30 < 1 && TemDado(chuva, hoje, 30)) lista.Add(t.SemChuva30);
        if (ultima is not null)
            lista.Add(Preencher(t.Ultima, ("mm", Numeros.UmaCasa((decimal)ultima.Mm)), ("data", Datas.PorExtenso(ultima.Data, hoje))));
        return lista;
    }
}
