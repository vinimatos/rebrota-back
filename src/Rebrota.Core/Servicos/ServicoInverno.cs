using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Em que pé está o começo do inverno (a estação das chuvas) de um ano.</summary>
public enum EstadoInverno
{
    /// <summary>Ainda não houve chuva forte que pudesse ser o começo.</summary>
    AindaNao,
    /// <summary>Choveu forte; falta passar o mês seguinte sem estiagem longa para dizer que pegou.</summary>
    Esperando,
    /// <summary>A chuva pegou: choveu forte e o mês seguinte não teve estiagem longa.</summary>
    Pegou,
    /// <summary>A época acabou (fim de abril) sem a chuva pegar.</summary>
    NaoPegou,
    /// <summary>Faltam dias de chuva na série (satélite atrasado ou processamento incompleto): não dá para dizer. O próximo processamento refaz.</summary>
    FaltaDado,
}

/// <summary>
/// O começo do inverno de um ano (de outubro de <see cref="Ano"/> a abril do ano seguinte).
/// <see cref="Data"/>: o dia em que a chuva pegou, ou a chuva forte que espera confirmação.
/// <see cref="FalsoComeco"/>: a última chuva forte que foi seguida de estiagem longa.
/// </summary>
public sealed record InvernoDoAno(int Ano, EstadoInverno Estado, DateOnly? Data, double? Mm, DateOnly? ConfirmaEm,
    DateOnly? FalsoComeco, int? DiasSecosDoFalso, DateOnly UltimoDado);

/// <summary>A barra "até confirmar" de uma chuva forte que espera o mês seguinte: quanto já passou (0 a 1) e as datas.</summary>
public sealed record BarraDeConfirmacao(double Passou, string De, string Ate, string Faltam);

/// <summary>O cartão do inverno de hoje: selo, frase, falso começo, aviso de veranico (com o conselho), atraso do satélite e a barra.</summary>
/// <param name="NotaUreia">Na época, com a chuva que pegou ou espera confirmar: a nota discreta da ureia (uma linha, sem rótulo
/// nem cor). Vale para todos; o aviso direto fica com o lote em que o produtor informou ureia (<see cref="ServicoUreiaNaChuva"/>).</param>
public sealed record CartaoInverno(EstadoInverno Estado, string Selo, string Frase, string? FalsoComeco, string? Veranico, string? Conselho,
    string? DadosAte, BarraDeConfirmacao? Barra, string? NotaUreia = null);

/// <summary>Um inverno na linha do tempo: rótulo ("2024/25"), estado, posição do dia em que pegou (0 a 1) e o texto ao lado.</summary>
public sealed record InvernoNaLinha(string Rotulo, EstadoInverno Estado, double? Posicao, string Texto, string Acessivel);

/// <summary>Veranico na previsão: dias seguidos sem chuva a partir de <see cref="Inicio"/> (<see cref="AteOFim"/>: vai até o fim da previsão).</summary>
public sealed record VeranicoPrevisto(DateOnly Inicio, int Dias, bool AteOFim, DateOnly EmitidaEm);

/// <summary>
/// Começo do inverno e veranico, sem banco e sem tela (entrega 3 do plano de ML; é regra, não modelo).
/// <list type="bullet">
/// <item><b>A chuva pegou</b>: três dias seguidos somando <see cref="MmDoComeco"/> mm ou mais, começando num dia de chuva,
/// e nos <see cref="DiasDeConfirmacao"/> dias seguintes nenhuma estiagem de <see cref="ServicoChuva.DiasDeEstiagem"/>
/// dias (dias com menos de <see cref="ServicoChuva.ChuvaMinimaDoDia"/> mm). Chuva forte seguida de estiagem longa é
/// falso começo, e a busca continua depois dela. É o critério usado em estudos do semiárido, com os números
/// ajustáveis aqui; vale conferir as datas com o que o produtor lembra.</item>
/// <item>A época vai de 1º de outubro a 30 de abril. Dia sem dado (o satélite da chuva sai com semanas de atraso)
/// não conta como seco nem como chuvoso: a conta para no último dia com dado.</item>
/// <item><b>Veranico na previsão</b>: <see cref="ServicoChuva.DiasDeEstiagem"/> dias seguidos ou mais sem chuva na
/// previsão de 16 dias, de até 2 dias atrás.</item>
/// </list>
/// </summary>
public sealed class ServicoInverno(Frases frases)
{
    public const double MmDoComeco = 20;
    public const int DiasDoComeco = 3;
    public const int DiasDeConfirmacao = 30;
    public const int MesInicio = 10, MesFim = 4;
    /// <summary>A série precisa começar até tantos dias depois de 1º de outubro para o inverno ser analisado.</summary>
    public const int ToleranciaDoInicio = 15;
    /// <summary>Sem a chuva pegar, a época só é julgada com pelo menos 90% dos dias com dado; abaixo disso, falta dado.</summary>
    public const double CoberturaMinima = 0.9;

    private FrasesInverno Textos => frases.Inverno;

    /// <summary>O ano do inverno de hoje: de outubro a abril é a época; de maio a setembro, o inverno que passou.</summary>
    public static int AnoDoInverno(DateOnly hoje) => hoje.Month >= MesInicio ? hoje.Year : hoje.Year - 1;

    /// <summary>Hoje está dentro da época das chuvas (outubro a abril)?</summary>
    public static bool NaEpoca(DateOnly hoje) => hoje.Month >= MesInicio || hoje.Month <= MesFim;

    /// <summary>O começo do inverno de <paramref name="ano"/>; nulo sem nenhum dado de chuva na época.</summary>
    public static InvernoDoAno? Analisar(IReadOnlyList<ChuvaDia> chuva, int ano)
    {
        var inicio = new DateOnly(ano, MesInicio, 1);
        var fim = new DateOnly(ano + 1, MesFim, 30);
        var dias = chuva.Where(c => c.Data >= inicio && c.Data <= fim.AddDays(DiasDeConfirmacao)).ToDictionary(c => c.Data, c => c.Mm);
        var naEpoca = dias.Keys.Where(d => d <= fim).ToList();
        // Sem dado desde o começo da época, não dá para saber se a chuva já tinha pegado antes
        if (naEpoca.Count == 0 || naEpoca.Min() > inicio.AddDays(ToleranciaDoInicio)) return null;
        var ultimo = dias.Keys.Max();
        DateOnly? falso = null;
        int? diasSecos = null;

        for (var d = inicio; d <= fim && d.AddDays(DiasDoComeco - 1) <= ultimo; d = d.AddDays(1))
        {
            if (!dias.TryGetValue(d, out var mm) || mm < ServicoChuva.ChuvaMinimaDoDia) continue;
            var tres = Enumerable.Range(0, DiasDoComeco).Select(i => d.AddDays(i)).ToList();
            if (!tres.All(dias.ContainsKey)) continue;
            var soma = tres.Sum(x => dias[x]);
            if (soma < MmDoComeco) continue;

            var confirma = d.AddDays(DiasDeConfirmacao);
            var (maior, fimDaMaior) = MaiorEstiagem(dias, d.AddDays(1), confirma < ultimo ? confirma : ultimo);
            if (maior >= ServicoChuva.DiasDeEstiagem)
            {
                // Falso começo: segue procurando depois da estiagem
                (falso, diasSecos) = (d, maior);
                d = fimDaMaior;
                continue;
            }
            if (confirma > ultimo)
                return new(ano, EstadoInverno.Esperando, d, soma, confirma, falso, diasSecos, ultimo);
            return new(ano, EstadoInverno.Pegou, d, soma, null, falso, diasSecos, ultimo);
        }
        // Sem a chuva pegar: com buraco na série, a resposta é "falta dado", não "não pegou"
        var ate = ultimo < fim ? ultimo : fim;
        var cobertura = (double)naEpoca.Count(d => d <= ate) / (ate.DayNumber - inicio.DayNumber + 1);
        var estado = cobertura < CoberturaMinima ? EstadoInverno.FaltaDado : ultimo >= fim ? EstadoInverno.NaoPegou : EstadoInverno.AindaNao;
        return new(ano, estado, null, null, null, falso, diasSecos, ultimo);
    }

    /// <summary>Onde a data cai na época do inverno <paramref name="ano"/>, de 0 (1º de outubro) a 1 (30 de abril).</summary>
    public static double Posicao(DateOnly data, int ano)
    {
        var inicio = new DateOnly(ano, MesInicio, 1).DayNumber;
        var fim = new DateOnly(ano + 1, MesFim, 30).DayNumber;
        return Math.Clamp((double)(data.DayNumber - inicio) / (fim - inicio), 0, 1);
    }

    /// <summary>Maior sequência de dias com dado e menos de 2 mm, e o dia em que ela termina. Dia sem dado quebra a sequência.</summary>
    private static (int Dias, DateOnly Fim) MaiorEstiagem(Dictionary<DateOnly, double> dias, DateOnly de, DateOnly ate)
    {
        var (maior, fimDaMaior, atual) = (0, de, 0);
        for (var d = de; d <= ate; d = d.AddDays(1))
        {
            atual = dias.TryGetValue(d, out var mm) && mm < ServicoChuva.ChuvaMinimaDoDia ? atual + 1 : 0;
            if (atual > maior) (maior, fimDaMaior) = (atual, d);
        }
        return (maior, fimDaMaior);
    }

    /// <summary>Todos os invernos com dado, do mais novo para o mais velho, para conferir com o que o produtor lembra.</summary>
    public static IReadOnlyList<InvernoDoAno> AnoAAno(IReadOnlyList<ChuvaDia> chuva, DateOnly hoje)
    {
        if (chuva.Count == 0) return [];
        var primeiro = AnoDoInverno(chuva.Min(c => c.Data));
        return [.. Enumerable.Range(primeiro, AnoDoInverno(hoje) - primeiro + 1).Reverse()
            .Select(ano => Analisar(chuva, ano)).OfType<InvernoDoAno>()];
    }

    /// <summary>A maior sequência de dias sem chuva na previsão de 16 dias, a partir de hoje; nulo se for menor que a estiagem.</summary>
    public static VeranicoPrevisto? Veranico(Previsao? previsao, DateOnly hoje)
    {
        if (previsao is null || hoje.DayNumber - previsao.EmitidaEm.DayNumber > 2) return null;
        var futuro = previsao.Dias.Where(d => d.Data >= hoje).OrderBy(d => d.Data).ToList();
        VeranicoPrevisto? melhor = null;
        var (inicio, dias) = (default(DateOnly), 0);
        for (var i = 0; i < futuro.Count; i++)
        {
            if (futuro[i].Mm < ServicoChuva.ChuvaMinimaDoDia) (inicio, dias) = dias == 0 ? (futuro[i].Data, 1) : (inicio, dias + 1);
            else dias = 0;
            if (dias >= ServicoChuva.DiasDeEstiagem && (melhor is null || dias > melhor.Dias))
                melhor = new(inicio, dias, i == futuro.Count - 1, previsao.EmitidaEm);
        }
        return melhor;
    }

    // ------------------------------------------------------------------ frases

    /// <summary>As frases do bloco "Começo do inverno" da tela Chuva.</summary>
    public IReadOnlyList<string> FrasesDoInverno(InvernoDoAno? inverno, VeranicoPrevisto? veranico, DateOnly hoje)
    {
        if (inverno is null) return [Textos.SemDado];
        var lista = new List<string>();
        var passou = !NaEpoca(hoje) && inverno.Ano == AnoDoInverno(hoje);
        lista.Add(inverno.Estado switch
        {
            EstadoInverno.Pegou => Preencher(passou ? Textos.PegouPassado : Textos.Pegou, ("data", Datas.PorExtenso(inverno.Data!.Value, hoje)),
                ("mm", Mm(inverno.Mm!.Value))),
            EstadoInverno.Esperando => Preencher(Textos.Esperando, ("data", Datas.PorExtenso(inverno.Data!.Value, hoje)), ("mm", Mm(inverno.Mm!.Value)),
                ("dias", ServicoChuva.DiasDeEstiagem), ("confirma", Datas.PorExtenso(inverno.ConfirmaEm!.Value, hoje))),
            EstadoInverno.NaoPegou => Textos.NaoPegou,
            EstadoInverno.FaltaDado => Textos.FaltaDado,
            _ => Textos.AindaNao,
        });
        if (inverno.FalsoComeco is { } falso && inverno.Estado != EstadoInverno.Pegou)
            lista.Add(Preencher(Textos.FalsoComeco, ("data", Datas.PorExtenso(falso, hoje)), ("dias", inverno.DiasSecosDoFalso!.Value)));
        if (NaEpoca(hoje) && inverno.Estado is EstadoInverno.AindaNao or EstadoInverno.Esperando)
        {
            if (veranico is not null) lista.Add(FraseVeranico(veranico, hoje) + " " + Textos.Plantar);
            if (hoje.DayNumber - inverno.UltimoDado.DayNumber > 3)
                lista.Add(Preencher(Textos.DadosAte, ("data", Datas.PorExtenso(inverno.UltimoDado, hoje))));
        }
        return lista;
    }

    /// <summary>
    /// O cartão do inverno de hoje, em partes (selo, frase, avisos e a barra até confirmar), no lugar dos parágrafos
    /// empilhados. Nulo sem dado de chuva.
    /// </summary>
    public CartaoInverno? Cartao(InvernoDoAno? inverno, VeranicoPrevisto? veranico, DateOnly hoje)
    {
        if (inverno is null) return null;
        var passou = !NaEpoca(hoje) && inverno.Ano == AnoDoInverno(hoje);
        var frase = inverno.Estado switch
        {
            EstadoInverno.Pegou => Preencher(passou ? Textos.PegouPassado : Textos.Pegou, ("data", Datas.PorExtenso(inverno.Data!.Value, hoje)),
                ("mm", Mm(inverno.Mm!.Value))),
            EstadoInverno.Esperando => Preencher(Textos.EsperandoCurto, ("data", Datas.PorExtenso(inverno.Data!.Value, hoje)), ("mm", Mm(inverno.Mm!.Value))),
            EstadoInverno.NaoPegou => Textos.NaoPegou,
            EstadoInverno.FaltaDado => Textos.FaltaDado,
            _ => Textos.AindaNao,
        };
        string? falso = inverno.FalsoComeco is { } f && inverno.Estado != EstadoInverno.Pegou
            ? Preencher(Textos.FalsoComeco, ("data", Datas.PorExtenso(f, hoje)), ("dias", inverno.DiasSecosDoFalso!.Value)) : null;
        var aberto = NaEpoca(hoje) && inverno.Estado is EstadoInverno.AindaNao or EstadoInverno.Esperando;
        string? aviso = aberto && veranico is not null ? FraseVeranico(veranico, hoje) : null;
        string? atraso = aberto && hoje.DayNumber - inverno.UltimoDado.DayNumber > 3
            ? Preencher(Textos.DadosAte, ("data", Datas.PorExtenso(inverno.UltimoDado, hoje))) : null;
        BarraDeConfirmacao? barra = null;
        if (inverno.Estado == EstadoInverno.Esperando)
        {
            var (de, ate) = (inverno.Data!.Value, inverno.ConfirmaEm!.Value);
            var passados = Math.Clamp(hoje.DayNumber - de.DayNumber, 0, DiasDeConfirmacao);
            barra = new((double)passados / DiasDeConfirmacao, Curta(de), Curta(ate),
                Preencher(Textos.FaltamDias, ("dias", DiasDeConfirmacao - passados)));
        }
        var notaUreia = NaEpoca(hoje) && inverno.Estado is EstadoInverno.Pegou or EstadoInverno.Esperando ? Textos.NotaUreia : null;
        return new(inverno.Estado, SeloDo(inverno.Estado), frase, falso, aviso, aviso is null ? null : Textos.Plantar, atraso, barra, notaUreia);
    }

    /// <summary>Os invernos na linha do tempo (do mais novo ao mais velho): posição do dia em que pegou e o selo de cada ano.</summary>
    public IReadOnlyList<InvernoNaLinha> LinhaDoTempo(IReadOnlyList<InvernoDoAno> anos, DateOnly hoje) =>
        [.. anos.Select(a => new InvernoNaLinha($"{a.Ano}/{(a.Ano + 1) % 100:00}", a.Estado,
            a.Data is { } d && a.Estado is EstadoInverno.Pegou or EstadoInverno.Esperando ? Posicao(d, a.Ano) : null,
            a.Data is { } dd && a.Estado is EstadoInverno.Pegou or EstadoInverno.Esperando
                ? Datas.PorExtenso(dd, new DateOnly(dd.Year, 1, 1)) : SeloDo(a.Estado).ToLowerInvariant(),
            LinhaDoAno(a, hoje)))];

    /// <summary>Os meses da linha do tempo (out a abr), com a posição do dia 1 de cada um.</summary>
    public static IReadOnlyList<(string Mes, double Posicao)> MesesDaEpoca(int ano) =>
        [.. Enumerable.Range(0, 7).Select(i => new DateOnly(ano, MesInicio, 1).AddMonths(i))
            .Select(d => (Datas.MesesCurtos[d.Month - 1], Posicao(d, ano)))];

    public string SeloDo(EstadoInverno estado) => estado switch
    {
        EstadoInverno.Pegou => Textos.SeloPegou,
        EstadoInverno.Esperando => Textos.SeloEsperando,
        EstadoInverno.NaoPegou => Textos.SeloNaoPegou,
        EstadoInverno.FaltaDado => Textos.SeloFaltaDado,
        _ => Textos.SeloAindaNao,
    };

    public string ComoDecide => Textos.ComoDecide;

    /// <summary>
    /// Os anos anteriores numa frase: em quantos a chuva pegou e o mês em que mais pegou (no empate, o mais cedo na época).
    /// Só épocas completas (pegou ou não pegou), sem a de hoje; nulo com menos de 3.
    /// </summary>
    public string? ResumoDosAnos(IReadOnlyList<InvernoDoAno> anos, DateOnly hoje)
    {
        var completos = Completos(anos, hoje);
        if (completos.Count < AnosMinimosNoResumo) return null;
        var pegou = completos.Where(a => a.Estado == EstadoInverno.Pegou).ToList();
        if (MesMaisComum(anos, hoje) is not { } mes) return Preencher(Textos.ResumoAnosNenhum, ("total", completos.Count));
        return Preencher(Textos.ResumoAnos, ("pegou", pegou.Count), ("total", completos.Count), ("mes", Datas.NomeDoMes(mes)));
    }

    /// <summary>Anos completos (antes do inverno de hoje) necessários para dizer o mês em que a chuva costuma pegar.</summary>
    public const int AnosMinimosNoResumo = 3;

    private static List<InvernoDoAno> Completos(IReadOnlyList<InvernoDoAno> anos, DateOnly hoje) =>
        [.. anos.Where(a => a.Ano < AnoDoInverno(hoje) && a.Estado is EstadoInverno.Pegou or EstadoInverno.NaoPegou)];

    /// <summary>
    /// O mês em que a chuva mais vezes pegou nos anos completos (no empate, o mais cedo na época); nulo com menos de
    /// <see cref="AnosMinimosNoResumo"/> anos completos ou se ela nunca pegou.
    /// </summary>
    public static int? MesMaisComum(IReadOnlyList<InvernoDoAno> anos, DateOnly hoje)
    {
        var completos = Completos(anos, hoje);
        if (completos.Count < AnosMinimosNoResumo) return null;
        var pegou = completos.Where(a => a.Estado == EstadoInverno.Pegou).ToList();
        if (pegou.Count == 0) return null;
        return pegou.GroupBy(a => a.Data!.Value.Month)
            .OrderByDescending(g => g.Count()).ThenBy(g => (g.Key - MesInicio + 12) % 12).First().Key;
    }

    public string LegendaPegou => Textos.LegendaPegou;
    public string LegendaEsperando => Textos.LegendaEsperando;

    /// <summary>"2025/2026: a chuva pegou em 3 de dezembro" (ou "não pegou", "ainda não pegou", "esperando").</summary>
    public string LinhaDoAno(InvernoDoAno inverno, DateOnly hoje)
    {
        var ano = $"{inverno.Ano}/{inverno.Ano + 1}";
        return inverno.Estado switch
        {
            EstadoInverno.Pegou => Preencher(Textos.AnoPegou, ("ano", ano), ("data", Datas.PorExtenso(inverno.Data!.Value, new DateOnly(inverno.Data!.Value.Year, 1, 1)))),
            EstadoInverno.Esperando => Preencher(Textos.AnoEsperando, ("ano", ano)),
            EstadoInverno.NaoPegou => Preencher(Textos.AnoNaoPegou, ("ano", ano)),
            EstadoInverno.FaltaDado => Preencher(Textos.AnoFaltaDado, ("ano", ano)),
            _ => Preencher(Textos.AnoAindaNao, ("ano", ano)),
        };
    }

    public string Regra => Preencher(Textos.Regra, ("mm", Mm(MmDoComeco)), ("dias", ServicoChuva.DiasDeEstiagem), ("mes", DiasDeConfirmacao));

    /// <summary>Ponto de atenção: veranico na previsão enquanto a chuva ainda não pegou (só na época das chuvas).</summary>
    public IReadOnlyList<PontoDeAtencao> Pontos(InvernoDoAno? inverno, VeranicoPrevisto? veranico, DateOnly hoje)
    {
        if (veranico is null || !NaEpoca(hoje) || inverno is not { Estado: EstadoInverno.AindaNao or EstadoInverno.Esperando }) return [];
        return [new(RecursoAtencao.Clima, 2, Guid.Empty, Textos.Onde, Textos.VeranicoRotulo, FraseVeranico(veranico, hoje),
            Textos.VeranicoPorQue, Textos.Plantar, veranico.EmitidaEm, OrigemDado.Previsao, Textos.MaisCertezaPluviometro)];
    }

    private string FraseVeranico(VeranicoPrevisto v, DateOnly hoje) =>
        Preencher(v.AteOFim ? Textos.VeranicoAteOFim : Textos.Veranico, ("dias", v.Dias), ("data", Datas.PorExtenso(v.Inicio, hoje)));

    /// <summary>"10 nov": cabe nas pontas da barra no celular.</summary>
    private static string Curta(DateOnly d) => $"{d.Day} {Datas.MesesCurtos[d.Month - 1]}";

    private static string Mm(double mm) => Numeros.UmaCasa((decimal)Math.Round(mm, 0));
}
