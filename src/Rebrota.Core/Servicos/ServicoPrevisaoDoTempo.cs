using System.Globalization;
using System.Text.Json;
using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>De onde vem a previsão do tempo (gravada em <c>previsao_chuva.fonte</c>).</summary>
public enum FontePrevisao
{
    /// <summary>Open-Meteo, modelo do centro europeu (ECMWF) a cerca de 25 km: 16 dias, uma busca por dia.</summary>
    OpenMeteoEcmwf,
    /// <summary>Instituto de Meteorologia da Noruega (a do Yr): o mesmo centro europeu a cerca de 9 km, 4 vezes por dia, uns 10 dias.</summary>
    MetNorway,
}

/// <summary>A previsão mais recente de uma fonte, como está gravada.</summary>
public sealed record PrevisaoDaFonte(FontePrevisao Fonte, DateOnly EmitidaEm, DateTimeOffset BuscadaEm, IReadOnlyList<PrevisaoDia> Dias);

/// <summary>O que uma fonte previu na véspera para um dia (<see cref="Previsto"/>) e o que choveu nele (<see cref="Chovido"/>).</summary>
public sealed record PrevistoEChovido(FontePrevisao Fonte, DateOnly Data, double Previsto, double Chovido);

/// <summary>Quanto uma fonte acertou na fazenda: em quantos dias disse certo se ia molhar o chão e o erro médio em mm.</summary>
public sealed record AcertoDaFonte(FontePrevisao Fonte, int Dias, int Acertos, double ErroMedioMm)
{
    public double Taxa => Dias == 0 ? 0 : (double)Acertos / Dias;
}

/// <summary>
/// A previsão que o app usa: os primeiros dias da fonte escolhida (<see cref="Perto"/>) e, depois do último dia dela, os da
/// outra. <see cref="Previsao"/> é o que as regras (calor, veranico, "o que pode vir", evaporação) recebem.
/// </summary>
/// <param name="PeloAcerto">A escolha veio da comparação com a chuva medida (falso: ainda não dá para comparar).</param>
public sealed record PrevisaoCombinada(Previsao Previsao, PrevisaoDaFonte Perto, PrevisaoDaFonte? Outra, bool PeloAcerto,
    IReadOnlyList<AcertoDaFonte> Acertos)
{
    /// <summary>O último dia da fonte dos primeiros dias, quando a outra continua depois dele (nulo: uma fonte só).</summary>
    public DateOnly? PertoAte => Outra is { } o && Perto.Dias.Count > 0 && o.Dias.Any(d => d.Data > Perto.Dias.Max(p => p.Data))
        ? Perto.Dias.Max(p => p.Data) : null;
}

/// <summary>Um dia da lista "Próximos dias" da aba Chuva, já em texto.</summary>
public sealed record DiaDaPrevisao(DateOnly Data, string Dia, string Chuva, bool Molha, string? Chance, string? Calor);

/// <summary>
/// A previsão do tempo com duas fontes: a do Instituto de Meteorologia da Noruega (a do Yr), mais detalhada e atualizada
/// 4 vezes por dia, e a da Open-Meteo, que vai até 16 dias. Lê a resposta do MET, compara o que cada uma previu na véspera
/// com a chuva medida na fazenda (pluviômetro ou satélite), escolhe para os primeiros dias a que mais acerta ali e completa
/// com a outra; quando as duas não batem na semana, diz isso em vez de esconder uma delas.
/// </summary>
public sealed class ServicoPrevisaoDoTempo(Frases frases)
{
    /// <summary>Dias comparados (nas duas fontes) a partir dos quais a escolha passa a ser pelo acerto.</summary>
    public const int DiasParaComparar = 20;
    /// <summary>Janela da comparação: os últimos 120 dias com previsão e chuva medida.</summary>
    public const int DiasDaComparacao = 120;
    /// <summary>Uma fonte com a busca mais de 2 dias mais velha que a outra fica de fora (parou de chegar).</summary>
    public const int DiasDeAtraso = 2;
    /// <summary>A semana olhada para dizer que as duas não batem.</summary>
    public const int DiasDaSemana = 7;
    /// <summary>Não batem: uma vê pelo menos 10 mm na semana e a outra no máximo um terço disso.</summary>
    public const double ChuvaQueDiverge = 10;
    /// <summary>Um dia conta inteiro na resposta do MET com pelo menos 20 das 24 horas cobertas (o último vem cortado).</summary>
    private const int HorasDoDia = 20;

    /// <summary>Ordem de preferência enquanto não dá para comparar: a mais detalhada primeiro.</summary>
    public static readonly FontePrevisao[] Preferencia = [FontePrevisao.MetNorway, FontePrevisao.OpenMeteoEcmwf];

    private FrasesPrevisaoDoTempo Textos => frases.PrevisaoDoTempo;

    // ------------------------------------------------------------------ leitura do MET

    /// <summary>
    /// A resposta do <c>locationforecast/2.0/complete</c> do MET em dias do fuso da fazenda: a chuva somada (de hora em hora
    /// no começo, depois em blocos de 6 horas, repartidos pelas horas), a temperatura máxima, a umidade mínima e, quando o MET
    /// manda, a maior chance de chuva do dia. O dia de hoje vem com o que falta dele; o último, cortado, fica de fora.
    /// </summary>
    public static IReadOnlyList<PrevisaoDia> LerMetNorway(string json, TimeZoneInfo fuso)
    {
        using var documento = JsonDocument.Parse(json);
        var serie = documento.RootElement.GetProperty("properties").GetProperty("timeseries");
        var chuva = new SortedDictionary<DateOnly, double>();
        var horas = new Dictionary<DateOnly, int>();
        var maxima = new Dictionary<DateOnly, double>();
        var umidade = new Dictionary<DateOnly, double>();
        var chance = new Dictionary<DateOnly, double>();
        DateOnly Dia(DateTimeOffset quando) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(quando, fuso).DateTime);
        static void Maior(Dictionary<DateOnly, double> d, DateOnly dia, double v) => d[dia] = d.TryGetValue(dia, out var a) ? Math.Max(a, v) : v;
        DateTimeOffset? contadoAte = null;
        DateOnly? primeiro = null;

        foreach (var passo in serie.EnumerateArray())
        {
            var hora = DateTimeOffset.Parse(passo.GetProperty("time").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            var dados = passo.GetProperty("data");
            var dia = Dia(hora);
            primeiro ??= dia;
            if (Detalhe(dados, "instant", "air_temperature") is >= -30 and <= 60 and var t) Maior(maxima, dia, t);
            if (Detalhe(dados, "instant", "relative_humidity") is { } u)
                umidade[dia] = umidade.TryGetValue(dia, out var a) ? Math.Min(a, u) : u;
            // A chuva: o bloco de 1 hora; sem ele, o de 6 horas, sem contar duas vezes a mesma hora
            if (contadoAte is { } ate && hora < ate) continue;
            var (bloco, duracao) = Detalhe(dados, "next_1_hours", "precipitation_amount") is not null ? ("next_1_hours", 1)
                : Detalhe(dados, "next_6_hours", "precipitation_amount") is not null ? ("next_6_hours", 6) : ((string?)null, 0);
            if (bloco is null) continue;
            var mm = Math.Max(0, Detalhe(dados, bloco, "precipitation_amount")!.Value);
            var probabilidade = Detalhe(dados, bloco, "probability_of_precipitation");
            for (var h = 0; h < duracao; h++)
            {
                var diaDaHora = Dia(hora.AddHours(h));
                chuva[diaDaHora] = chuva.GetValueOrDefault(diaDaHora) + mm / duracao;
                horas[diaDaHora] = horas.GetValueOrDefault(diaDaHora) + 1;
                if (probabilidade is { } p) Maior(chance, diaDaHora, p);
            }
            // A máxima do bloco de 6 horas vale para o dia do meio dele
            if (duracao == 6 && Detalhe(dados, "next_6_hours", "air_temperature_max") is >= -30 and <= 60 and var t6)
                Maior(maxima, Dia(hora.AddHours(3)), t6);
            contadoAte = hora.AddHours(duracao);
        }

        return [.. chuva.Where(c => c.Key == primeiro || horas[c.Key] >= HorasDoDia)
            .Select(c => new PrevisaoDia(c.Key, Math.Round(c.Value, 1),
                chance.TryGetValue(c.Key, out var p) ? (int)Math.Round(Math.Clamp(p, 0, 100)) : null,
                maxima.TryGetValue(c.Key, out var t) ? Math.Round(t, 1) : null,
                umidade.TryGetValue(c.Key, out var u) ? (int)Math.Round(Math.Clamp(u, 0, 100)) : null))];
    }

    private static double? Detalhe(JsonElement dados, string bloco, string nome) =>
        dados.TryGetProperty(bloco, out var b) && b.TryGetProperty("details", out var d) && d.TryGetProperty(nome, out var v)
            && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    // ------------------------------------------------------------------ quanto cada uma acerta

    /// <summary>
    /// Junta o que cada fonte previu na véspera com a chuva que o produtor vê (pluviômetro no mês em que lança, senão o
    /// satélite; <see cref="ServicoChuva.Combinar"/>), só dos dias antes de hoje que têm chuva medida.
    /// </summary>
    public static IReadOnlyList<PrevistoEChovido> Conferir(IEnumerable<(FontePrevisao Fonte, DateOnly Data, double Mm)> previstos,
        IEnumerable<ChuvaGravada> chuva, DateOnly hoje)
    {
        var medida = ServicoChuva.Combinar(chuva, hoje.AddDays(-1)).ToDictionary(c => c.Data, c => c.Mm);
        return [.. previstos.Where(p => p.Data < hoje && medida.ContainsKey(p.Data))
            .Select(p => new PrevistoEChovido(p.Fonte, p.Data, p.Mm, medida[p.Data]))];
    }

    /// <summary>
    /// Quanto cada fonte acertou, nos mesmos dias para todas (só os dias que todas previram; senão uma seria julgada na
    /// seca e a outra nas águas). Acertar é dizer certo se o dia ia molhar o chão (<see cref="ServicoChuva.ChuvaQueMolha"/> mm).
    /// </summary>
    public static IReadOnlyList<AcertoDaFonte> Acerto(IReadOnlyList<PrevistoEChovido> conferidos)
    {
        var fontes = conferidos.Select(c => c.Fonte).Distinct().ToList();
        var comuns = conferidos.GroupBy(c => c.Data).Where(g => g.Select(c => c.Fonte).Distinct().Count() == fontes.Count).Select(g => g.Key).ToHashSet();
        return [.. fontes.OrderBy(f => Array.IndexOf(Preferencia, f)).Select(f =>
        {
            var dias = conferidos.Where(c => c.Fonte == f && comuns.Contains(c.Data)).GroupBy(c => c.Data).Select(g => g.First()).ToList();
            return new AcertoDaFonte(f, dias.Count,
                dias.Count(d => d.Previsto >= ServicoChuva.ChuvaQueMolha == d.Chovido >= ServicoChuva.ChuvaQueMolha),
                dias.Count == 0 ? 0 : Math.Round(dias.Average(d => Math.Abs(d.Previsto - d.Chovido)), 1));
        })];
    }

    /// <summary>
    /// A fonte dos primeiros dias: com pelo menos <see cref="DiasParaComparar"/> dias comparados nas duas, a que acertou mais
    /// (empate até 5 pontos: a de menor erro em mm, e com diferença de menos de 1 mm, a preferida); antes disso, a mais
    /// detalhada (<see cref="Preferencia"/>).
    /// </summary>
    public static (FontePrevisao Fonte, bool PeloAcerto) Escolher(IReadOnlyCollection<FontePrevisao> disponiveis, IReadOnlyList<AcertoDaFonte> acertos)
    {
        var preferida = Preferencia.First(disponiveis.Contains);
        if (disponiveis.Count < 2) return (preferida, false);
        var comparadas = acertos.Where(a => disponiveis.Contains(a.Fonte) && a.Dias >= DiasParaComparar).ToList();
        if (comparadas.Count < 2) return (preferida, false);
        var melhor = comparadas.OrderByDescending(a => a.Taxa).ThenBy(a => a.ErroMedioMm).First();
        var segunda = comparadas.First(a => a != melhor);
        if (melhor.Taxa - segunda.Taxa < 0.05)
        {
            var menorErro = comparadas.MinBy(a => a.ErroMedioMm)!;
            var outra = comparadas.First(a => a != menorErro);
            return outra.ErroMedioMm - menorErro.ErroMedioMm < 1 ? (preferida, true) : (menorErro.Fonte, true);
        }
        return (melhor.Fonte, true);
    }

    // ------------------------------------------------------------------ a previsão que o app usa

    /// <summary>
    /// Junta as fontes: os dias da escolhida e, depois do último dela, os da outra. Num dia da escolhida, o que ela não manda
    /// (a evaporação, que o MET não tem; a temperatura ou a umidade que faltar) vem da outra, no mesmo dia; a chance de
    /// chuva não se mistura. Uma fonte que parou de chegar (busca mais de <see cref="DiasDeAtraso"/> dias mais velha que a
    /// outra) fica de fora. Nula sem nenhuma previsão.
    /// </summary>
    public static PrevisaoCombinada? Combinar(IReadOnlyList<PrevisaoDaFonte> fontes, IReadOnlyList<AcertoDaFonte> acertos)
    {
        var comDias = fontes.Where(f => f.Dias.Count > 0).ToList();
        if (comDias.Count == 0) return null;
        var recente = comDias.Max(f => f.EmitidaEm);
        var validas = comDias.Where(f => f.EmitidaEm >= recente.AddDays(-DiasDeAtraso)).ToList();
        var (escolhida, peloAcerto) = Escolher([.. validas.Select(f => f.Fonte)], acertos);
        var perto = validas.First(f => f.Fonte == escolhida);
        var outra = validas.FirstOrDefault(f => f != perto);
        var daOutra = outra?.Dias.ToDictionary(d => d.Data) ?? [];
        var ultimo = perto.Dias.Max(d => d.Data);
        var completou = false;
        var dias = perto.Dias.OrderBy(d => d.Data).Select(d =>
        {
            if (daOutra.GetValueOrDefault(d.Data) is not { } o) return d;
            var junto = d with { TemperaturaMax = d.TemperaturaMax ?? o.TemperaturaMax, UmidadeMin = d.UmidadeMin ?? o.UmidadeMin, Et0Mm = d.Et0Mm ?? o.Et0Mm };
            completou |= junto != d;
            return junto;
        }).ToList();
        var depois = outra?.Dias.Where(d => d.Data > ultimo).OrderBy(d => d.Data).ToList() ?? [];
        dias.AddRange(depois);
        PrevisaoDaFonte[] usadas = depois.Count > 0 || completou ? [perto, outra!] : [perto];
        var previsao = new Previsao(usadas.Min(f => f.EmitidaEm), dias, [.. usadas.Select(f => f.Fonte)]);
        return new PrevisaoCombinada(previsao, perto, outra, peloAcerto, acertos);
    }

    /// <summary>
    /// A chuva da semana (a partir de hoje) em cada fonte, quando as duas não batem: uma vê pelo menos
    /// <see cref="ChuvaQueDiverge"/> mm e a outra no máximo um terço disso. Nula quando batem ou com uma fonte só.
    /// </summary>
    public static (double Perto, double Outra)? NaoBatem(PrevisaoCombinada c, DateOnly hoje)
    {
        if (c.Outra is not { } outra) return null;
        var fim = hoje.AddDays(DiasDaSemana);
        var datas = c.Perto.Dias.Select(d => d.Data).Intersect(outra.Dias.Select(d => d.Data)).Where(d => d >= hoje && d < fim).ToHashSet();
        if (datas.Count < 3) return null;
        double Soma(PrevisaoDaFonte f) => Math.Round(f.Dias.Where(d => datas.Contains(d.Data)).Sum(d => d.Mm), 0);
        var (a, b) = (Soma(c.Perto), Soma(outra));
        var (maior, menor) = (Math.Max(a, b), Math.Min(a, b));
        return maior >= ChuvaQueDiverge && menor <= maior / 3 ? (a, b) : null;
    }

    // ------------------------------------------------------------------ frases

    /// <summary>Os dias de hoje em diante, em texto: "Hoje", "Amanhã", "Quinta, 10 de dezembro"; a chuva, a chance e o calor.</summary>
    public IReadOnlyList<DiaDaPrevisao> ProximosDias(Previsao previsao, DateOnly hoje)
    {
        var t = Textos;
        return [.. previsao.Dias.Where(d => d.Data >= hoje).OrderBy(d => d.Data).Select(d =>
        {
            var dia = d.Data == hoje ? t.Hoje : d.Data == hoje.AddDays(1) ? t.Amanha
                : Preencher(t.Dia, ("semana", Semana(d.Data)), ("data", Datas.PorExtenso(d.Data, hoje)));
            var mm = Numeros.UmaCasa((decimal)Math.Round(d.Mm, d.Mm < 1 ? 1 : 0));
            var chuva = d.Mm < 0.5 ? t.SemChuva : d.Mm < ServicoChuva.ChuvaQueMolha ? Preencher(t.Garoa, ("mm", mm)) : Preencher(t.Chuva, ("mm", mm));
            var chance = d.Chance is { } c && d.Mm >= 0.5 ? Preencher(t.Chance, ("chance", c)) : null;
            var calor = d.TemperaturaMax is { } graus ? Preencher(t.Calor, ("graus", Numeros.Inteiro((int)Math.Round(graus, MidpointRounding.AwayFromZero)))) : null;
            return new DiaDaPrevisao(d.Data, dia, chuva, d.Mm >= ServicoChuva.ChuvaQueMolha, chance, calor);
        })];
    }

    /// <summary>"Quinta" (o dia da semana, sem o "-feira").</summary>
    public string Semana(DateOnly data) => Textos.Semana[(int)data.DayOfWeek];

    /// <summary>"previsão da Noruega (Yr)", "previsão do centro europeu".</summary>
    public string Nome(FontePrevisao fonte) => fonte == FontePrevisao.MetNorway ? Textos.NomeMetNorway : Textos.NomeOpenMeteo;

    /// <summary>De onde vem cada parte: "Até 17 de dezembro, previsão da Noruega (Yr); depois, do centro europeu."</summary>
    public string Fontes(PrevisaoCombinada c, DateOnly hoje) => c.PertoAte is { } ate
        ? Preencher(Textos.FonteDuas, ("data", Datas.PorExtenso(ate, hoje)), ("perto", Nome(c.Perto.Fonte)), ("longe", Nome(c.Outra!.Fonte)))
        : Preencher(Textos.FonteUma, ("fonte", Nome(c.Perto.Fonte)));

    /// <summary>"Nesta semana as duas previsões não batem: ..." (nula: batem, ou uma fonte só).</summary>
    public string? FraseNaoBatem(PrevisaoCombinada c, DateOnly hoje) => NaoBatem(c, hoje) is { } mm
        ? Preencher(Textos.NaoBatem, ("uma", Nome(c.Perto.Fonte)), ("mmUma", Numeros.Inteiro((int)mm.Perto)),
            ("outra", Nome(c.Outra!.Fonte)), ("mmOutra", Numeros.Inteiro((int)mm.Outra)))
        : null;

    /// <summary>Como o app escolhe a previsão dos primeiros dias (nula: uma fonte só).</summary>
    public string? ComoEscolhe(PrevisaoCombinada c)
    {
        if (c.Outra is null) return null;
        if (c.PeloAcerto && c.Acertos.FirstOrDefault(a => a.Fonte == c.Perto.Fonte) is { } acerto)
            return Preencher(Textos.PeloAcerto, ("fonte", Nome(c.Perto.Fonte)), ("dias", acerto.Dias),
                ("acertos", Numeros.Inteiro((int)Math.Round(acerto.Taxa * 10, MidpointRounding.AwayFromZero))));
        var comparados = c.Acertos.Select(a => a.Dias).DefaultIfEmpty(0).Min();
        return Preencher(Textos.AindaComparando, ("fonte", Nome(c.Perto.Fonte)), ("dias", comparados), ("minimo", DiasParaComparar));
    }

    /// <summary>O crédito das fontes usadas (o do MET é exigido pela licença dele).</summary>
    public string Creditos(PrevisaoCombinada c) => string.Join(" ",
        (c.Previsao.Fontes ?? [c.Perto.Fonte]).Distinct().OrderBy(f => Array.IndexOf(Preferencia, f))
            .Select(f => f == FontePrevisao.MetNorway ? Textos.CreditoMetNorway : Textos.CreditoOpenMeteo));

    /// <summary>"do centro europeu de meteorologia" ou "da Noruega (Yr) e do centro europeu", para a linha da fonte nas áreas.</summary>
    public static string Quem(FrasesPrevisaoDoTempo t, Previsao previsao) => (previsao.Fontes ?? [FontePrevisao.OpenMeteoEcmwf]) switch
    {
        [FontePrevisao.MetNorway] => t.QuemMetNorway,
        [FontePrevisao.OpenMeteoEcmwf] => t.QuemOpenMeteo,
        _ => t.QuemDuas,
    };
}
