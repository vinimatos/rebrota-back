using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// A reprodução do gado de cria, sem banco e sem tela: a estação de monta, o diagnóstico de prenhez de cada lote de
/// vacas e novilhas, o que as vazias custam enquanto ficam na fazenda, os partos previstos e quanto vale emprenhar no
/// começo da estação (bezerro que nasce antes desmama mais pesado).
/// </summary>
public sealed class ServicoReproducao(Frases frases, ConfiguracaoGado configuracao)
{
    /// <summary>O exame mostra a prenhez uns 30 dias depois da cobertura: o lote todo, 30 dias depois do fim da estação.</summary>
    public const int DiasAteOExame = 30;

    /// <summary>Passados estes dias do fim da estação sem exame, o exame está atrasado (a vaca vazia já comeu meses à toa).</summary>
    public const int DiasDeAtraso = 90;

    /// <summary>
    /// A gestação da vaca: 288 dias, uns 9 meses e meio. É a média de 287,5 dias medida pela Embrapa Pecuária Sudeste em
    /// 5.510 gestações de vacas Nelore e cruzadas Tabapuã × Gir (Alencar et al., 1995), dentro dos 280 a 290 dias da
    /// Embrapa Gado de Leite, mais longa nas zebuínas (migration 0094; o técnico muda na área técnica).
    /// </summary>
    public const int Gestacao = 288;

    /// <summary>O ganho por dia do bezerro ao pé da vaca, até a desmama (a conta da concepção cedo).</summary>
    public const decimal GanhoBezerroKgDia = 0.7m;

    /// <summary>Depois do exame, as vazias seguem no "O que merece sua atenção?" por estes dias (tempo de decidir).</summary>
    public const int DiasDoAvisoDasVazias = 120;

    private FrasesReproducao Textos => frases.Reproducao;

    /// <summary>Só vaca e novilha de gado entram na reprodução.</summary>
    public static bool SaoMatrizes(CategoriaLote categoria) => categoria is CategoriaLote.Vaca or CategoriaLote.Novilha;

    /// <summary>
    /// A estação de agora (a última que já começou), a próxima (a primeira que ainda não começou) e cada lote de matrizes
    /// com o último exame dele nessa estação.
    /// </summary>
    /// <param name="lotes">Os lotes de matrizes ativos e os que têm exame na estação (mesmo que tenham mudado).</param>
    /// <param name="gestacao">Dias de gestação do gado (o parâmetro do pasto; sem ele, os 288 da Embrapa).</param>
    public static ReproducaoDaFazenda Montar(IReadOnlyList<EstacaoMonta> estacoes, IReadOnlyList<DiagnosticoPrenhez> diagnosticos,
        IReadOnlyList<LoteDeMatrizes> lotes, DateOnly hoje, int gestacao = Gestacao)
    {
        var atual = estacoes.Where(e => e.Inicio <= hoje).MaxBy(e => e.Inicio);
        var proxima = estacoes.Where(e => e.Inicio > hoje).MinBy(e => e.Inicio);
        if (atual is null) return new(null, proxima, [.. lotes.Where(l => l.Quantidade > 0).Select(l => new LoteNaEstacao(l, null, SituacaoNaEstacao.Cedo))]);

        var lista = new List<LoteNaEstacao>();
        foreach (var lote in lotes.OrderBy(l => l.Nome, StringComparer.CurrentCulture))
        {
            var exame = diagnosticos.Where(d => d.EstacaoId == atual.Id && d.LoteId == lote.Id).OrderBy(d => d.Data).ThenBy(d => d.Id).LastOrDefault();
            if (exame is null && lote.Quantidade <= 0) continue;
            var dias = hoje.DayNumber - atual.Fim.DayNumber;
            var situacao = exame is not null ? SituacaoNaEstacao.Examinado
                : dias < DiasAteOExame ? SituacaoNaEstacao.Cedo
                : dias < DiasDeAtraso ? SituacaoNaEstacao.HoraDoExame
                : hoje < atual.Inicio.AddDays(gestacao) ? SituacaoNaEstacao.Atrasado
                : SituacaoNaEstacao.Passou;
            lista.Add(new(lote, exame, situacao));
        }
        return new(atual, proxima, lista);
    }

    /// <summary>
    /// Os partos previstos: com o exame dividido pelos terços da estação, um período por terço; senão, um período só, do
    /// começo ao fim da estação mais a gestação.
    /// </summary>
    /// <param name="gestacao">Dias de gestação do gado (o parâmetro do pasto; sem ele, os 288 da Embrapa).</param>
    public static IReadOnlyList<PartosPrevistos> Partos(EstacaoMonta estacao, IEnumerable<DiagnosticoPrenhez> exames, int gestacao = Gestacao)
    {
        var lista = exames.Where(d => d.Prenhes > 0).ToList();
        if (lista.Count == 0) return [];
        if (lista.Any(d => !d.TemTercos))
            return [new(estacao.Inicio.AddDays(gestacao), estacao.Fim.AddDays(gestacao), lista.Sum(d => d.Prenhes))];
        var terco = estacao.Dias / 3;
        var quantos = new[] { lista.Sum(d => d.Cedo!.Value), lista.Sum(d => d.Meio!.Value), lista.Sum(d => d.Tarde!.Value) };
        return [.. Enumerable.Range(0, 3).Where(i => quantos[i] > 0).Select(i => new PartosPrevistos(
            estacao.Inicio.AddDays(gestacao + i * terco), i == 2 ? estacao.Fim.AddDays(gestacao) : estacao.Inicio.AddDays(gestacao + (i + 1) * terco - 1),
            quantos[i]))];
    }

    /// <summary>As fêmeas de cria de cada espécie: vaca e novilha, cabra e ovelha.</summary>
    public static bool EhFemeaDeCria(CategoriaLote categoria) =>
        categoria is CategoriaLote.Vaca or CategoriaLote.Novilha or CategoriaLote.Cabra or CategoriaLote.Ovelha;

    /// <summary>
    /// Quando as crias devem nascer se as fêmeas emprenharem na estação: do começo mais a gestação até o fim mais a
    /// gestação, para cada espécie com fêmeas de cria na fazenda (a gestação vem dos parâmetros do pasto). É a previsão
    /// pela estação; os partos pelo exame de prenhez continuam em <see cref="Partos"/>.
    /// </summary>
    public static IReadOnlyList<NascimentosEsperados> Nascimentos(EstacaoMonta estacao, IEnumerable<CategoriaLote> categoriasDasFemeas,
        ParametrosPasto parametros) =>
        [.. categoriasDasFemeas.Where(EhFemeaDeCria).Select(c => c.Especie()).Distinct()
            .OrderBy(e => e)
            .Select(e => new NascimentosEsperados(e, parametros.Gestacao(e), estacao.Inicio.AddDays(parametros.Gestacao(e)),
                estacao.Fim.AddDays(parametros.Gestacao(e))))];

    /// <summary>
    /// Quanto vale emprenhar no começo da estação: cada bezerro das que emprenharam no meio nasce cerca de um terço da
    /// estação depois, e das do fim, dois terços; na desmama, são esses dias a menos de ganho
    /// (<see cref="GanhoBezerroKgDia"/>). Nulo sem o exame dividido pelos terços ou sem nenhuma no meio e no fim.
    /// </summary>
    /// <param name="arroba">O preço da arroba de hoje (o quilo vale a arroba dividida pelos kg da arroba); nulo: sem valor.</param>
    public ConcepcaoCedo? Cedo(EstacaoMonta estacao, IEnumerable<DiagnosticoPrenhez> exames, decimal? arroba)
    {
        var lista = exames.Where(d => d.TemTercos).ToList();
        var (meio, tarde) = (lista.Sum(d => d.Meio!.Value), lista.Sum(d => d.Tarde!.Value));
        if (meio + tarde == 0) return null;
        var terco = estacao.Dias / 3;
        var kg = Math.Round((meio * terco + tarde * 2m * terco) * GanhoBezerroKgDia, 0, MidpointRounding.AwayFromZero);
        decimal? valor = arroba is { } a ? Math.Round(kg / configuracao.KgPorArroba * a, 2, MidpointRounding.AwayFromZero) : null;
        return new(meio + tarde, meio, tarde, terco, kg, Math.Round(kg / configuracao.KgPorArroba, 1, MidpointRounding.AwayFromZero), valor);
    }

    /// <summary>O que as vazias custam por mês na fazenda (nulo: sem o custo por cabeça).</summary>
    public static decimal? CustoDasVaziasMes(int vazias, decimal? custoMesCabeca) =>
        vazias > 0 && custoMesCabeca is > 0 ? Math.Round(vazias * custoMesCabeca.Value, 2, MidpointRounding.AwayFromZero) : null;

    // ---------------------------------------------------------------------------------------------------- frases

    /// <summary>"De 1 de novembro a 28 de fevereiro: em andamento, faltam 40 dias." (ou já acabou, ou ainda vai começar).</summary>
    public string Estacao(EstacaoMonta e, DateOnly hoje)
    {
        var periodo = Preencher(Textos.Periodo, ("inicio", Datas.PorExtenso(e.Inicio, hoje)), ("fim", Datas.PorExtenso(e.Fim, hoje)));
        return hoje < e.Inicio ? Preencher(Textos.EstacaoVaiComecar, ("periodo", periodo), ("dias", e.Inicio.DayNumber - hoje.DayNumber))
            : hoje <= e.Fim ? Preencher(Textos.EstacaoAndamento, ("periodo", periodo), ("dias", e.Fim.DayNumber - hoje.DayNumber))
            : Preencher(Textos.EstacaoAcabou, ("periodo", periodo));
    }

    /// <summary>A linha de cada lote: o resultado do exame, ou quando examinar.</summary>
    public string Lote(LoteNaEstacao l, EstacaoMonta estacao, DateOnly hoje) => l.Situacao switch
    {
        SituacaoNaEstacao.Examinado => Resultado(l.Diagnostico!, hoje),
        SituacaoNaEstacao.Cedo => Preencher(Textos.ExameAPartir, ("data", Datas.PorExtenso(estacao.Fim.AddDays(DiasAteOExame), hoje))),
        SituacaoNaEstacao.HoraDoExame => Textos.HoraDoExame,
        SituacaoNaEstacao.Atrasado => Preencher(Textos.ExameAtrasado, ("data", Datas.PorExtenso(estacao.Fim, hoje))),
        _ => Textos.SemExame,
    };

    /// <summary>"170 de 200 prenhes (85%) e 30 vazias, no exame de 10 de março."</summary>
    public string Resultado(DiagnosticoPrenhez d, DateOnly hoje) =>
        Preencher(d.Vazias == 0 ? Textos.ResultadoSemVazias : Textos.Resultado, ("prenhes", Numeros.Inteiro(d.Prenhes)),
            ("examinadas", Numeros.Inteiro(d.Examinadas)), ("taxa", d.Taxa), ("vazias", Numeros.Inteiro(d.Vazias)),
            ("data", Datas.PorExtenso(d.Data, hoje)));

    /// <summary>"Na fazenda: 170 de 200 prenhes (85%)." (nulo: nenhum exame).</summary>
    public string? Total(ReproducaoDaFazenda r) => r.Taxa is { } taxa
        ? Preencher(Textos.Total, ("prenhes", Numeros.Inteiro(r.Prenhes)), ("examinadas", Numeros.Inteiro(r.Examinadas)), ("taxa", taxa))
        : null;

    /// <summary>
    /// As vazias: "30 vacas vazias: vaca vazia come o mesmo e não dá bezerro. Na fazenda, custam cerca de R$ 1.800 por
    /// mês." Sem dinheiro (o vaqueiro) ou sem o custo por cabeça, sem o valor.
    /// </summary>
    public string? Vazias(int vazias, decimal? custoMesCabeca, bool comDinheiro)
    {
        if (vazias <= 0) return null;
        var quantas = vazias == 1 ? Textos.UmaVazia : Preencher(Textos.VaziasQuantas, ("vazias", Numeros.Inteiro(vazias)));
        return comDinheiro && CustoDasVaziasMes(vazias, custoMesCabeca) is { } custo
            ? Preencher(Textos.VaziasCusto, ("quantas", quantas), ("valor", ServicoResultadoDoLote.Cerca(custo)),
                ("cabeca", Numeros.Reais(custoMesCabeca!.Value)))
            : Preencher(Textos.VaziasSemCusto, ("quantas", quantas));
    }

    /// <summary>"8 partos de 12 de agosto a 9 de setembro" por período.</summary>
    public IReadOnlyList<string> Partos(IReadOnlyList<PartosPrevistos> partos, DateOnly hoje) =>
        [.. partos.Select(p => Preencher(p.Vacas == 1 ? Textos.UmParto : Textos.PartosNoPeriodo, ("vacas", Numeros.Inteiro(p.Vacas)),
            ("de", Datas.PorExtenso(p.De, hoje)), ("ate", Datas.PorExtenso(p.Ate, hoje))))];

    /// <summary>A frase da concepção cedo, com o valor só para quem vê dinheiro.</summary>
    public string Cedo(ConcepcaoCedo c, bool comDinheiro) => comDinheiro && c.Valor is { } valor
        ? Preencher(Textos.CedoValor, ("vacas", Numeros.Inteiro(c.Vacas)), ("kg", Numeros.Kg(c.KgAMenos)), ("arrobas", Numeros.UmaCasa(c.Arrobas)),
            ("valor", ServicoResultadoDoLote.Cerca(valor)))
        : Preencher(Textos.CedoSemValor, ("vacas", Numeros.Inteiro(c.Vacas)), ("kg", Numeros.Kg(c.KgAMenos)), ("arrobas", Numeros.UmaCasa(c.Arrobas)));

    /// <summary>"Como funciona", com os números da conta.</summary>
    public string ComoFunciona => ComoFuncionaCom(Gestacao);

    /// <summary>"Como funciona" com a gestação do gado em uso (o parâmetro do pasto).</summary>
    public string ComoFuncionaCom(int gestacao) => Preencher(Textos.ComoFunciona, ("exame", DiasAteOExame), ("gestacao", gestacao),
        ("ganho", ServicoSuplementoQuePaga.Consumo(GanhoBezerroKgDia)), ("kg", Numeros.UmaCasa(configuracao.KgPorArroba)));

    /// <summary>
    /// Os pontos de "O que merece sua atenção?": os lotes na hora do exame (um ponto só, com os nomes; atrasado é mais
    /// urgente) e as vazias do exame recente (com o custo para quem vê dinheiro). O link leva à tela da reprodução.
    /// </summary>
    public IReadOnlyList<PontoDeAtencao> Pontos(ReproducaoDaFazenda r, decimal? custoMesCabeca, bool comDinheiro, DateOnly hoje)
    {
        if (r.Estacao is not { } estacao) return [];
        var pontos = new List<PontoDeAtencao>();
        if (r.Pendentes is { Count: > 0 } pendentes)
        {
            var atrasado = pendentes.Any(p => p.Situacao == SituacaoNaEstacao.Atrasado);
            var nomes = string.Join(", ", pendentes.Select(p => p.Lote.Nome));
            pontos.Add(new(RecursoAtencao.Reproducao, atrasado ? 3 : 2, Guid.Empty, nomes, atrasado ? Textos.ExameAtrasadoRotulo : Textos.HoraDoExame,
                Preencher(Textos.PontoExame, ("data", Datas.PorExtenso(estacao.Fim, hoje))), Textos.PontoExamePorQue, Textos.PontoExameConferir,
                estacao.Fim, OrigemDado.Produtor));
        }
        var recentes = r.Lotes.Where(l => l.Diagnostico is { Vazias: > 0 } d && hoje.DayNumber - d.Data.DayNumber <= DiasDoAvisoDasVazias).ToList();
        if (recentes.Count > 0)
        {
            var vazias = recentes.Sum(l => l.Diagnostico!.Vazias);
            pontos.Add(new(RecursoAtencao.Reproducao, 2, Guid.Empty, string.Join(", ", recentes.Select(l => l.Lote.Nome)), Textos.VaziasRotulo,
                Vazias(vazias, custoMesCabeca, comDinheiro)!, Textos.VaziasPorQue, Textos.VaziasConferir, recentes.Max(l => l.Diagnostico!.Data),
                OrigemDado.Produtor));
        }
        return pontos;
    }

    // ---------------------------------------------------------------------------------------------------- validação

    /// <summary>A estação de monta: as datas, de 21 dias (um cio) a 7 meses, sem cruzar com outra estação da fazenda.</summary>
    public Dictionary<string, string> ValidarEstacao(DateOnly? inicio, DateOnly? fim, IEnumerable<EstacaoMonta> outras, long? corrigindo, DateOnly hoje)
    {
        var t = Textos;
        var erros = new Dictionary<string, string>();
        if (inicio is null) erros["Inicio"] = t.ErroInicio;
        else if (inicio > hoje.AddYears(1)) erros["Inicio"] = t.ErroInicioLonge;
        if (fim is null) erros["Fim"] = t.ErroFim;
        else if (inicio is { } i && fim is { } f)
        {
            var dias = f.DayNumber - i.DayNumber;
            if (dias < 21) erros["Fim"] = t.ErroCurta;
            else if (dias > 210) erros["Fim"] = t.ErroLonga;
            else if (outras.FirstOrDefault(o => o.Id != corrigindo && o.Inicio <= f && i <= o.Fim) is { } cruza)
                erros["Inicio"] = Preencher(t.ErroCruza, ("inicio", Datas.PorExtenso(cruza.Inicio, hoje)), ("fim", Datas.PorExtenso(cruza.Fim, hoje)));
        }
        return erros;
    }

    /// <summary>
    /// O exame: o dia (não no futuro, pelo menos <see cref="DiasAteOExame"/> dias depois do começo da estação), quantas
    /// examinou (até as do lote) e quantas prenhes; os terços, as três ou nenhuma, somando as prenhes.
    /// </summary>
    /// <param name="estacao">A estação do exame (a última que começou até o dia dele); nula: falta marcar.</param>
    public Dictionary<string, string> ValidarExame(DateOnly? data, EstacaoMonta? estacao, decimal? examinadas, decimal? prenhes, decimal? cedo,
        decimal? meio, decimal? tarde, bool algumTercoPreenchido, int noLote, DateOnly hoje)
    {
        var t = Textos;
        var erros = new Dictionary<string, string>();
        if (data is null) erros["Data"] = t.ErroData;
        else if (data > hoje) erros["Data"] = t.ErroDataFutura;
        else if (estacao is null) erros["Data"] = t.ErroSemEstacao;
        else if (data < estacao.Inicio.AddDays(DiasAteOExame))
            erros["Data"] = Preencher(t.ErroCedoDemais, ("data", Datas.PorExtenso(estacao.Inicio.AddDays(DiasAteOExame), hoje)));
        static bool Inteiro(decimal? v) => v is { } x && x == Math.Floor(x);
        if (!Inteiro(examinadas) || examinadas < 1) erros["Examinadas"] = t.ErroExaminadas;
        else if (noLote > 0 && examinadas > noLote) erros["Examinadas"] = Preencher(t.ErroMaisQueOLote, ("lote", Numeros.Inteiro(noLote)));
        if (!Inteiro(prenhes) || prenhes < 0) erros["Prenhes"] = t.ErroPrenhes;
        else if (!erros.ContainsKey("Examinadas") && prenhes > examinadas) erros["Prenhes"] = t.ErroPrenhesMais;
        if (algumTercoPreenchido)
        {
            if (!Inteiro(cedo) || !Inteiro(meio) || !Inteiro(tarde) || cedo < 0 || meio < 0 || tarde < 0) erros["Tercos"] = t.ErroTercos;
            else if (!erros.ContainsKey("Prenhes") && cedo + meio + tarde != prenhes) erros["Tercos"] = t.ErroTercosSoma;
        }
        return erros;
    }
}
