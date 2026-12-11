using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

public enum TipoEventoFazenda { Gado, Pesagem, Racao, Chuva, Pasto, Area, Gestao }

/// <summary>
/// Onde a atividade aconteceu: no rebanho (lotes, pesagens, ração), nos pastos (cercas, nomes) ou na gestão (estoque,
/// custos, despesas, protocolos e as correções desses lançamentos).
/// </summary>
public enum CategoriaAtividade { Rebanho, Pastos, Gestao }

/// <summary>
/// O que o produtor registrou no aplicativo. A chuva forte e o pasto verdejando não são atividade: são o clima
/// e a resposta do pasto, e ficam no histórico do clima.
/// </summary>
public enum TipoAtividade
{
    LoteCadastrado, LoteMudouDePasto, LoteAlterado, LoteEncerrado, Pesagem, Racao,
    PastoDividido, DivisaoDesfeita, CercaTirada, CercaMudada, NomeTrocado,
    CompraDeRacao, SaidaDeRacao, ContagemDeRacao, CustoLancado, DespesaLancada, ProtocoloCadastrado, LancamentoCorrigido, LancamentoExcluido,
}

public static class TiposDeAtividade
{
    public static CategoriaAtividade Categoria(this TipoAtividade tipo) => tipo switch
    {
        TipoAtividade.PastoDividido or TipoAtividade.DivisaoDesfeita or TipoAtividade.CercaTirada or TipoAtividade.CercaMudada
            or TipoAtividade.NomeTrocado => CategoriaAtividade.Pastos,
        TipoAtividade.CompraDeRacao or TipoAtividade.SaidaDeRacao or TipoAtividade.ContagemDeRacao or TipoAtividade.CustoLancado
            or TipoAtividade.DespesaLancada or TipoAtividade.ProtocoloCadastrado or TipoAtividade.LancamentoCorrigido
            or TipoAtividade.LancamentoExcluido => CategoriaAtividade.Gestao,
        _ => CategoriaAtividade.Rebanho,
    };

    /// <summary>A atividade de um acontecimento do lote.</summary>
    public static TipoAtividade DoLote(TipoEventoLote tipo) => tipo switch
    {
        TipoEventoLote.LoteCriado => TipoAtividade.LoteCadastrado,
        TipoEventoLote.MudouDeArea => TipoAtividade.LoteMudouDePasto,
        TipoEventoLote.Pesagem => TipoAtividade.Pesagem,
        TipoEventoLote.MudouARacao => TipoAtividade.Racao,
        TipoEventoLote.Encerrado => TipoAtividade.LoteEncerrado,
        _ => TipoAtividade.LoteAlterado,
    };
}

/// <summary>Um acontecimento na fazenda, com a data e o texto da tela.</summary>
public sealed record EventoFazenda(DateOnly Data, TipoEventoFazenda Tipo, string Texto)
{
    /// <summary>A atividade registrada pelo produtor (nula na chuva forte e no pasto verdejando, que são do clima).</summary>
    public TipoAtividade? Atividade { get; init; }
    /// <summary>O lote do acontecimento (nulo fora do rebanho).</summary>
    public string? Lote { get; init; }
    /// <summary>Na gestão: o lançamento ("Compra de Engorda", "Custo: Vaqueiro"), mostrado como o lote.</summary>
    public string? Registro { get; init; }
    /// <summary>O texto sem o nome do lote na frente, para quando o nome vai à parte.</summary>
    public string? Descricao { get; init; }
    /// <summary>Numa alteração: como era e como ficou.</summary>
    public string? Antes { get; init; }
    public string? Depois { get; init; }
}

/// <summary>Um período entre duas pesagens de um lote, com a frase do ganho por dia.</summary>
public sealed record GanhoNaLinha(string Lote, DateOnly Inicio, DateOnly Fim, string Texto);

/// <summary>Tudo de um lote que vai para a linha do tempo.</summary>
public sealed record LoteNaLinha(string Nome, DateOnly CriadoEm, IReadOnlyList<LoteLocal> Locais, IReadOnlyList<Pesagem> Pesagens,
    IReadOnlyList<Suplemento> Suplementos)
{
    /// <summary>Edições do lote (nome, categoria, quantidade).</summary>
    public IReadOnlyList<AlteracaoLote> Alteracoes { get; init; } = [];
    /// <summary>O lote, para o encerramento (nulo se não importa).</summary>
    public Lote? Lote { get; init; }
}

/// <summary>Uma área com as leituras do satélite, para achar quando ela verdejou depois da chuva.</summary>
public sealed record AreaNaLinha(string Nome, IReadOnlyList<LeituraPonto> Leituras);

/// <summary>
/// A chuva de um mês, para o gráfico do histórico. <see cref="Mm"/> é a chuva que molhou o chão (dias de
/// <see cref="ServicoChuva.ChuvaQueMolha"/> mm ou mais) e <see cref="Garoa"/> o resto; nulos: nenhum dia com
/// dado no mês (ou mês que ainda não chegou). <see cref="Parcial"/>: faltam dias (mês em curso ou dado do
/// satélite ainda não chegou). <see cref="Media"/>: a média da chuva que molhou no mesmo mês dos anos
/// anteriores com o mês completo (nula sem nenhum).
/// </summary>
public sealed record ChuvaDoMes(int Mes, double? Mm, bool Parcial, double? Media, int AnosNaMedia)
{
    public double? Garoa { get; init; }
}

/// <summary>Um ano da linha do tempo: as frases do resumo e os acontecimentos, do mais novo para o mais antigo.</summary>
public sealed record AnoNaLinha(int Ano, IReadOnlyList<string> Resumo, IReadOnlyList<EventoFazenda> Eventos)
{
    /// <summary>A chuva de cada mês (sempre 12, de janeiro a dezembro), comparada com a média dos anos anteriores.</summary>
    public IReadOnlyList<ChuvaDoMes> Chuva { get; init; } = [];
    /// <summary>O resumo de cada mês do ano (1 a 12), para o filtro por mês.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>> ResumoDoMes { get; init; } = new Dictionary<int, IReadOnlyList<string>>();
    /// <summary>Só a parte do clima do resumo (chuva, garoa, média, pasto verdejando), sem o ganho de peso.</summary>
    public IReadOnlyList<string> ResumoClima { get; init; } = [];
    public IReadOnlyDictionary<int, IReadOnlyList<string>> ResumoClimaDoMes { get; init; } = new Dictionary<int, IReadOnlyList<string>>();
    /// <summary>Os períodos entre pesagens que terminaram no ano, com o ganho por dia.</summary>
    public IReadOnlyList<GanhoNaLinha> Ganhos { get; init; } = [];

    /// <summary>Os acontecimentos de um mês do ano (todos, sem mês).</summary>
    public IReadOnlyList<EventoFazenda> EventosDo(int? mes) => mes is { } m ? [.. Eventos.Where(e => e.Data.Month == m)] : Eventos;

    /// <summary>O resumo do ano inteiro ou de um mês.</summary>
    public IReadOnlyList<string> ResumoDo(int? mes) => mes is { } m ? ResumoDoMes.GetValueOrDefault(m) ?? [] : Resumo;

    /// <summary>A parte do clima do resumo do ano inteiro ou de um mês.</summary>
    public IReadOnlyList<string> ResumoClimaDo(int? mes) => mes is { } m ? ResumoClimaDoMes.GetValueOrDefault(m) ?? [] : ResumoClima;
}

/// <summary>
/// Linha do tempo da fazenda, sem banco e sem tela: o gado (lotes, mudanças de área, pesagens, ração),
/// as chuvas fortes e as vezes em que o pasto verdejou depois da chuva, agrupados por ano, com o resumo
/// do ano (chuva, ganho por dia dos períodos com dado). Mudança nunca apaga: tudo o que foi registrado aparece.
/// </summary>
public sealed class LinhaDoTempo(Frases frases, ServicoGado gado, ServicoGanho ganho)
{
    /// <summary>Dia de chuva que aparece sozinho na linha do tempo.</summary>
    public const double ChuvaForteMm = 20;
    /// <summary>Até quantos por cento acima ou abaixo da média o mês ainda conta como "perto da média".</summary>
    public const double MargemDaMedia = 0.20;

    private FrasesLinhaDoTempo Textos => frases.LinhaDoTempo;

    /// <param name="divisoes">Áreas que o produtor dividiu no mapa ("Área aberta dividida em Manga 1 e Manga 2").</param>
    /// <param name="juncoes">Cercas tiradas ("Cerca tirada: Manga 1 e Manga 2 viraram Manga grande").</param>
    /// <param name="nomes">Trocas de nome ("Área aberta 1 passou a se chamar Manga do riacho").</param>
    /// <param name="cercasMudadas">Cercas mudadas de lugar ("Cerca entre Manga 1 e Manga 2 mudou de lugar").</param>
    public IReadOnlyList<AnoNaLinha> Montar(IReadOnlyList<LoteNaLinha> lotes, IReadOnlyList<ChuvaDia> chuva, IReadOnlyList<AreaNaLinha> areas, DateOnly hoje,
        IReadOnlyList<DivisaoArea>? divisoes = null, IReadOnlyList<JuncaoArea>? juncoes = null, IReadOnlyList<TrocaDeNome>? nomes = null,
        IReadOnlyList<CercaMudada>? cercasMudadas = null)
    {
        var eventos = new List<EventoFazenda>();
        EventoFazenda DoPasto(DateOnly data, TipoAtividade atividade, string texto, string? antes, string? depois) =>
            new(data, TipoEventoFazenda.Area, texto) { Atividade = atividade, Descricao = texto, Antes = antes, Depois = depois };
        string Dois(string a, string b) => Preencher(Textos.DoisPastos, ("a", a), ("b", b));
        foreach (var troca in nomes ?? [])
            eventos.Add(DoPasto(troca.Data, TipoAtividade.NomeTrocado,
                Preencher(Textos.NomeTrocado, ("antigo", troca.NomeAntigo), ("novo", troca.NomeNovo)), troca.NomeAntigo, troca.NomeNovo));
        foreach (var mudada in cercasMudadas ?? [])
            eventos.Add(DoPasto(mudada.Data, TipoAtividade.CercaMudada,
                Preencher(Textos.CercaMudada, ("a", mudada.NomeA), ("b", mudada.NomeB)), null, null));
        foreach (var juncao in juncoes ?? [])
            eventos.Add(DoPasto(juncao.Data, TipoAtividade.CercaTirada,
                Preencher(Textos.PastosJuntados, ("a", juncao.NomeA), ("b", juncao.NomeB), ("nova", juncao.NomeNova)), Dois(juncao.NomeA, juncao.NomeB), juncao.NomeNova));
        foreach (var divisao in divisoes ?? [])
        {
            eventos.Add(DoPasto(divisao.Data, TipoAtividade.PastoDividido,
                Preencher(Textos.AreaDividida, ("area", divisao.OriginalNome), ("a", divisao.NomeA), ("b", divisao.NomeB)),
                divisao.OriginalNome, Dois(divisao.NomeA, divisao.NomeB)));
            if (divisao.DesfeitaData is { } desfeita)
                eventos.Add(DoPasto(desfeita, TipoAtividade.DivisaoDesfeita,
                    Preencher(Textos.DivisaoDesfeita, ("area", divisao.OriginalNome), ("a", divisao.NomeA), ("b", divisao.NomeB)),
                    Dois(divisao.NomeA, divisao.NomeB), divisao.OriginalNome));
        }
        foreach (var lote in lotes)
        {
            EventoFazenda DoLote(EventoLote e, TipoEventoFazenda tipo) =>
                new(e.Data, tipo, Preencher(Textos.DoLote, ("lote", lote.Nome), ("texto", e.Texto)))
                {
                    Atividade = TiposDeAtividade.DoLote(e.Tipo), Lote = lote.Nome, Descricao = e.Campo ?? e.Texto, Antes = e.Antes, Depois = e.Depois,
                };
            foreach (var e in gado.Historico(lote.CriadoEm, lote.Locais))
                eventos.Add(DoLote(e, TipoEventoFazenda.Gado));
            if (lote.Lote is { } dados)
                foreach (var e in gado.HistoricoDeEdicoes(lote.Alteracoes, dados))
                    eventos.Add(DoLote(e, TipoEventoFazenda.Gado));
            foreach (var e in ganho.Historico(lote.Pesagens, lote.Suplementos))
                eventos.Add(DoLote(e, e.Tipo == TipoEventoLote.Pesagem ? TipoEventoFazenda.Pesagem : TipoEventoFazenda.Racao));
        }
        foreach (var dia in chuva.Where(c => c.Mm >= ChuvaForteMm && c.Data <= hoje))
            eventos.Add(new EventoFazenda(dia.Data, TipoEventoFazenda.Chuva, Preencher(Textos.ChuvaForte, ("mm", Mm(dia.Mm)))));

        var verdejos = new Dictionary<(int Ano, int Mes), int>();
        foreach (var area in areas)
        {
            foreach (var (inicio, mm, verdejou) in ServicoChuva.PulsosAvaliados(chuva, area.Leituras))
            {
                if (verdejou is { } dia)
                {
                    eventos.Add(new EventoFazenda(dia, TipoEventoFazenda.Pasto,
                        Preencher(Textos.Verdejou, ("area", area.Nome), ("dias", dia.DayNumber - inicio.DayNumber), ("mm", Mm(mm)))));
                    verdejos[(dia.Year, dia.Month)] = verdejos.GetValueOrDefault((dia.Year, dia.Month)) + 1;
                }
                else if (mm >= ChuvaForteMm)
                    eventos.Add(new EventoFazenda(inicio.AddDays(ServicoChuva.JanelaDeResposta), TipoEventoFazenda.Pasto,
                        Preencher(Textos.NaoVerdejou, ("area", area.Nome), ("mm", Mm(mm)))));
            }
        }

        var periodos = lotes.SelectMany(l => ganho.Periodos(l.Pesagens).Select(p => (l.Nome, Periodo: p))).ToList();
        var anos = eventos.Select(e => e.Data.Year).Concat(chuva.Select(c => c.Data.Year)).Concat(periodos.Select(p => p.Periodo.Fim.Year))
            .Where(a => a <= hoje.Year).Distinct().OrderDescending();

        var meses = ChuvaPorMes(chuva, hoje);
        return [.. anos.Select(ano =>
        {
            var doAno = Enumerable.Range(1, 12).Select(m => DoMes(meses, ano, m, hoje)).ToList();
            var (clima, ganhos) = Resumo(ano, chuva, periodos, verdejos.Where(v => v.Key.Ano == ano).Sum(v => v.Value), hoje);
            var porMes = Enumerable.Range(1, 12).ToDictionary(m => m, m => ResumoDoMesDoAno(ano, doAno[m - 1], periodos, verdejos.GetValueOrDefault((ano, m)), hoje));
            return new AnoNaLinha(ano, [.. clima, .. ganhos],
                [.. eventos.Where(e => e.Data.Year == ano && e.Data <= hoje).OrderByDescending(e => e.Data).ThenBy(e => e.Tipo)])
            {
                Chuva = doAno,
                ResumoDoMes = porMes.ToDictionary(m => m.Key, m => (IReadOnlyList<string>)[.. m.Value.Clima, .. m.Value.Ganhos]),
                ResumoClima = clima,
                ResumoClimaDoMes = porMes.ToDictionary(m => m.Key, m => (IReadOnlyList<string>)m.Value.Clima),
                Ganhos = [.. periodos.Where(p => p.Periodo.Fim.Year == ano).OrderBy(p => p.Periodo.Inicio)
                    .Select(p => new GanhoNaLinha(p.Nome, p.Periodo.Inicio, p.Periodo.Fim, FraseGanho(p.Nome, p.Periodo, hoje)))],
            };
        })];
    }

    /// <summary>Chuva de cada mês com dado (a que molhou e a garoa) e se o mês está completo (todos os dias com dado).</summary>
    private static Dictionary<(int Ano, int Mes), (ChuvaSeparada Chuva, bool Completo)> ChuvaPorMes(IReadOnlyList<ChuvaDia> chuva, DateOnly hoje) =>
        chuva.Where(c => c.Data <= hoje).GroupBy(c => (c.Data.Year, c.Data.Month)).ToDictionary(g => g.Key,
            g => (ServicoChuva.Separar(g), g.Select(c => c.Data).Distinct().Count() == DateTime.DaysInMonth(g.Key.Year, g.Key.Month)));

    /// <summary>
    /// A chuva de um mês e a média do mesmo mês nos anos anteriores. Só entra na média o mês completo, para um
    /// mês com dias faltando (só o pluviômetro, por exemplo) não puxar a média para baixo.
    /// </summary>
    private static ChuvaDoMes DoMes(Dictionary<(int Ano, int Mes), (ChuvaSeparada Chuva, bool Completo)> meses, int ano, int mes, DateOnly hoje)
    {
        var anteriores = meses.Where(m => m.Key.Mes == mes && m.Key.Ano < ano && m.Value.Completo).Select(m => m.Value.Chuva.Molhou).ToList();
        double? media = anteriores.Count == 0 ? null : anteriores.Average();
        return meses.TryGetValue((ano, mes), out var este) && new DateOnly(ano, mes, 1) <= hoje
            ? new ChuvaDoMes(mes, este.Chuva.Molhou, !este.Completo, media, anteriores.Count) { Garoa = este.Chuva.Garoa }
            : new ChuvaDoMes(mes, null, false, media, anteriores.Count);
    }

    /// <summary>O resumo de um mês: a parte do clima e, à parte, o ganho de peso dos períodos que passam pelo mês.</summary>
    private (List<string> Clima, List<string> Ganhos) ResumoDoMesDoAno(int ano, ChuvaDoMes chuva, List<(string Nome, GanhoNoPeriodo Periodo)> periodos, int verdejos, DateOnly hoje)
    {
        var nomeMes = Datas.NomeDoMes(chuva.Mes);
        var lista = new List<string>();
        var emCurso = ano == hoje.Year && chuva.Mes == hoje.Month;
        lista.Add(chuva.Mm is not { } mm
            ? Preencher(Textos.ResumoMesSemChuva, ("mes", nomeMes), ("ano", ano))
            : Preencher(emCurso || chuva.Parcial ? Textos.ResumoMesChuvaParcial : Textos.ResumoMesChuva, ("mm", Mm(mm)), ("mes", nomeMes), ("ano", ano)));
        if (chuva.Garoa is >= 1 and var garoaDoMes)
            lista.Add(Preencher(Textos.ResumoGaroa, ("mm", Mm(garoaDoMes)), ("limite", ServicoChuva.ChuvaQueMolha)));
        if (chuva.Media is { } media)
        {
            // Mês incompleto não se compara: só mostra a média, para o produtor ter a referência
            var modelo = chuva.Mm is not { } total || chuva.Parcial || emCurso ? Textos.ResumoMesMedia
                : total < media * (1 - MargemDaMedia) ? Textos.ResumoMesAbaixoDaMedia
                : total > media * (1 + MargemDaMedia) ? Textos.ResumoMesAcimaDaMedia
                : Textos.ResumoMesPertoDaMedia;
            lista.Add(Preencher(modelo, ("media", Mm(media)), ("mes", nomeMes)));
        }
        if (verdejos > 0) lista.Add(verdejos == 1 ? Textos.ResumoUmVerdejo : Preencher(Textos.ResumoVerdejos, ("n", verdejos)));
        var inicioMes = new DateOnly(ano, chuva.Mes, 1);
        var fimMes = inicioMes.AddMonths(1).AddDays(-1);
        var ganhos = periodos.Where(p => p.Periodo.Inicio <= fimMes && p.Periodo.Fim >= inicioMes).OrderBy(p => p.Periodo.Inicio)
            .Select(p => FraseGanho(p.Nome, p.Periodo, hoje)).ToList();
        return (lista, ganhos);
    }

    /// <summary>O resumo do ano: a parte do clima e, à parte, o ganho de peso dos períodos que terminaram no ano.</summary>
    private (List<string> Clima, List<string> Ganhos) Resumo(int ano, IReadOnlyList<ChuvaDia> chuva, List<(string Nome, GanhoNoPeriodo Periodo)> periodos, int verdejos, DateOnly hoje)
    {
        var lista = new List<string>();
        var doAno = chuva.Where(c => c.Data.Year == ano && c.Data <= hoje).ToList();
        var separada = ServicoChuva.Separar(doAno);
        lista.Add(doAno.Count == 0
            ? Preencher(Textos.ResumoSemChuva, ("ano", ano))
            : Preencher(ano == hoje.Year ? Textos.ResumoChuvaParcial : Textos.ResumoChuva, ("mm", Mm(separada.Molhou)), ("ano", ano)));
        if (separada.Garoa >= 1)
            lista.Add(Preencher(Textos.ResumoGaroa, ("mm", Mm(separada.Garoa)), ("limite", ServicoChuva.ChuvaQueMolha)));
        if (verdejos > 0) lista.Add(verdejos == 1 ? Textos.ResumoUmVerdejo : Preencher(Textos.ResumoVerdejos, ("n", verdejos)));
        var ganhos = periodos.Where(p => p.Periodo.Fim.Year == ano).OrderBy(p => p.Periodo.Inicio).Select(p => FraseGanho(p.Nome, p.Periodo, hoje)).ToList();
        return (lista, ganhos);
    }

    private string FraseGanho(string lote, GanhoNoPeriodo p, DateOnly hoje) =>
        Preencher(Textos.ResumoGanho, ("lote", lote), ("inicio", Datas.PorExtenso(p.Inicio, hoje)), ("fim", Datas.PorExtenso(p.Fim, hoje)),
            ("ganho", Numeros.Kg(Math.Round(p.GanhoPorDia, 2, MidpointRounding.AwayFromZero))));

    private static string Mm(double mm) => Numeros.UmaCasa((decimal)Math.Round(mm, 0));
}
