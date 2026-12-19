using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Um lote na conta do ajuste de lotação: cabeças, peso médio (nulo: sem peso, fica de fora com aviso), se está no curral
/// (come no cocho, fica de fora com aviso) e os animais que o produtor marcou para descarte.
/// </summary>
public sealed record LoteParaAjuste(Guid Id, string Nome, CategoriaLote Categoria, int Cabecas, decimal? PesoKg, bool NoCurral = false,
    int Improdutivos = 0, int NoPesoDeAbate = 0);

/// <summary>
/// Um pasto na conta: o tamanho em tarefas e o capim que o técnico mediu (kg de capim seco por tarefa; nulo: sem medida,
/// fica de fora com aviso — nunca vira zero em silêncio).
/// </summary>
public sealed record PastoParaAjuste(Guid Id, string Nome, TipoArea Tipo, decimal Tarefas, decimal? CapimSecoKgPorTarefa, DateOnly? MedidoEm = null);

/// <summary>Uma reserva de comida guardada (palma, silagem, feno), em peso natural, e a matéria seca dela (% do peso natural).</summary>
/// <param name="NoCampoKg">Quanto do total ainda está no campo (palma e capineira não cortadas).</param>
public sealed record ReservaParaAjuste(TipoSuplemento Tipo, string Nome, decimal KgNatural, decimal MateriaSecaPct, decimal NoCampoKg = 0)
{
    /// <summary>O peso sem a água (o que conta para a fome do gado).</summary>
    public decimal KgSeco => Math.Max(0, KgNatural) * MateriaSecaPct / 100m;
}

/// <summary>Uma reserva na conta: quanto ela dá de comida seca e quantos dias a mais ela segura o rebanho.</summary>
public sealed record ReservaNaConta(ReservaParaAjuste Reserva, decimal KgSeco, int DiasAMais);

/// <summary>Um intervalo de datas (a faixa da estimativa).</summary>
public sealed record FaixaDeDatas(DateOnly De, DateOnly Ate);

/// <summary>Quantos animais de um lote sobram e os que o produtor já marcou para descarte (eles vêm primeiro na lista).</summary>
public sealed record SobraDoLote(LoteParaAjuste Lote, int Sobram);

/// <summary>Por que a conta não sai inteira. Cada um vira um aviso na tela.</summary>
public enum ProblemaDoAjuste { DataNoPassado, SemAnimais, SemPeso, SemCapimMedido }

/// <summary>
/// O ajuste de lotação, como estimativa e em faixa (<see cref="ParametrosPasto.Margem"/>). Os números do centro da faixa
/// ficam nos campos sem "Faixa"; a tela mostra a faixa.
/// </summary>
public sealed record AjusteDeLotacao
{
    public DateOnly Hoje { get; init; }
    public DateOnly? Alvo { get; init; }
    /// <summary>Dias de hoje até a data-alvo (nulo: sem data ou data que já passou).</summary>
    public int? DiasAteAlvo { get; init; }
    public IReadOnlySet<ProblemaDoAjuste> Problemas { get; init; } = new HashSet<ProblemaDoAjuste>();

    /// <summary>Cabeças que entram na conta (com peso e fora do curral).</summary>
    public int Cabecas { get; init; }
    /// <summary>Quanto o rebanho da conta come por dia, em kg de comida seca.</summary>
    public decimal DemandaKgDia { get; init; }
    /// <summary>O capim que o gado pode comer (medido × tarefas × fator de uso), em kg de capim seco.</summary>
    public decimal CapimUtilKg { get; init; }
    public decimal ReservasKgSeco => Reservas.Sum(r => r.KgSeco);

    /// <summary>Dias de pasto (só o capim), em faixa. Nulo sem demanda ou sem capim medido.</summary>
    public Faixa? DiasDePasto { get; init; }
    public FaixaDeDatas? AcabaOPasto { get; init; }
    /// <summary>Dias com o capim e as reservas juntos, em faixa. Nulo sem demanda ou sem comida nenhuma.</summary>
    public Faixa? DiasComReservas { get; init; }
    public FaixaDeDatas? AcabaComReservas { get; init; }

    /// <summary>
    /// Que parte do rebanho a comida (capim e reservas) aguenta até a data-alvo (1 = todos; acima de 1 sobra comida), em
    /// faixa. Nulo sem data-alvo válida ou sem demanda.
    /// </summary>
    public Faixa? Fracao { get; init; }
    /// <summary>O mesmo, só com o capim (para ver o efeito das reservas).</summary>
    public Faixa? FracaoSoPasto { get; init; }
    /// <summary>Quantos animais da conta a comida aguenta até a data-alvo, em faixa (nunca mais que as cabeças).</summary>
    public Faixa? AnimaisQueAguenta { get; init; }
    /// <summary>Quanta comida seca falta para chegar à data-alvo com todos, em faixa (0 quando chega).</summary>
    public Faixa? FaltaKgSeco { get; init; }
    /// <summary>Quantos sobram em cada lote (pelo centro da faixa), os lotes com descarte marcado primeiro. Vazio quando a comida chega.</summary>
    public IReadOnlyList<SobraDoLote> Sobras { get; init; } = [];

    public IReadOnlyList<ReservaNaConta> Reservas { get; init; } = [];
    public IReadOnlyList<PastoParaAjuste> PastosSemMedida { get; init; } = [];
    public IReadOnlyList<PastoParaAjuste> PastosMedidos { get; init; } = [];
    public IReadOnlyList<LoteParaAjuste> LotesSemPeso { get; init; } = [];
    public IReadOnlyList<LoteParaAjuste> LotesNoCurral { get; init; } = [];

    /// <summary>A comida chega à data-alvo com todos os animais pela ponta de baixo da faixa.</summary>
    public bool Chega => Fracao is { De: >= 1m };
    /// <summary>Os animais marcados para descarte nos lotes que entram na conta.</summary>
    public int Improdutivos => Sobras.Sum(s => s.Lote.Improdutivos);
    public int NoPesoDeAbate => Sobras.Sum(s => s.Lote.NoPesoDeAbate);
}

/// <summary>
/// Ajuste de lotação, sem banco e sem tela. A pergunta: "quanto gado eu aguento segurar até a chuva?".
/// <list type="bullet">
/// <item>demanda do dia = soma de (cabeças × peso médio × consumo da categoria, em % do peso vivo);</item>
/// <item>capim que dá para usar = soma de (capim seco medido por tarefa × tarefas × fator de uso do tipo de pasto);</item>
/// <item>dias de pasto = capim que dá para usar ÷ demanda; com as reservas, soma-se a comida seca delas
/// (kg × matéria seca);</item>
/// <item>fração que aguenta = comida ÷ (demanda × dias até a data-alvo); animais que aguenta = cabeças × fração;</item>
/// <item>tudo em faixa, a margem dos parâmetros para mais e para menos: é estimativa.</item>
/// </list>
/// Pasto sem medida, lote sem peso e lote no curral ficam de fora e viram aviso (nunca zero em silêncio). A conta é de
/// quantidade de comida, não de dieta. O app sugere; quem decide quem sai é o produtor.
/// </summary>
public static class ServicoAjusteLotacao
{
    public static AjusteDeLotacao Calcular(IReadOnlyList<LoteParaAjuste> lotes, IReadOnlyList<PastoParaAjuste> pastos,
        IReadOnlyList<ReservaParaAjuste> reservas, ParametrosPasto parametros, DateOnly hoje, DateOnly? alvo)
    {
        var problemas = new HashSet<ProblemaDoAjuste>();
        var ativos = lotes.Where(l => l.Cabecas > 0).ToList();
        var noCurral = ativos.Where(l => l.NoCurral).ToList();
        var noPasto = ativos.Where(l => !l.NoCurral).ToList();
        var semPeso = noPasto.Where(l => l.PesoKg is not > 0).ToList();
        var naConta = noPasto.Where(l => l.PesoKg is > 0).ToList();
        if (noPasto.Count == 0) problemas.Add(ProblemaDoAjuste.SemAnimais);
        else if (naConta.Count == 0) problemas.Add(ProblemaDoAjuste.SemPeso);

        var comCapim = pastos.Where(p => p.Tipo != TipoArea.Represa).ToList();
        var medidos = comCapim.Where(p => p.CapimSecoKgPorTarefa is >= 0).ToList();
        var semMedida = comCapim.Where(p => p.CapimSecoKgPorTarefa is not >= 0).ToList();
        if (medidos.Count == 0) problemas.Add(ProblemaDoAjuste.SemCapimMedido);

        int? diasAteAlvo = null;
        if (alvo is { } a)
        {
            if (a <= hoje) problemas.Add(ProblemaDoAjuste.DataNoPassado);
            else diasAteAlvo = a.DayNumber - hoje.DayNumber;
        }

        var demanda = Demanda(naConta, parametros);
        var capim = medidos.Sum(p => p.CapimSecoKgPorTarefa!.Value * p.Tarefas * parametros.FatorUso(p.Tipo));
        var margem = parametros.Margem;
        var naContaReservas = reservas.Where(r => r.KgNatural > 0 && r.MateriaSecaPct > 0)
            .Select(r => new ReservaNaConta(r, r.KgSeco, demanda > 0 ? (int)Math.Floor(r.KgSeco / demanda) : 0)).ToList();
        var comida = capim + naContaReservas.Sum(r => r.KgSeco);

        Faixa? Dias(decimal kg) => demanda > 0 && kg > 0 ? EmFaixa(kg / demanda, margem, inteiro: true) : null;
        FaixaDeDatas? Datas(Faixa? dias) => dias is { } d ? new(hoje.AddDays((int)d.De), hoje.AddDays((int)d.Ate)) : null;
        Faixa? FracaoDe(decimal kg) => diasAteAlvo is { } dias && demanda > 0 ? EmFaixa(kg / (demanda * dias), margem, inteiro: false) : null;

        var diasDePasto = medidos.Count > 0 ? Dias(capim) : null;
        var diasComReservas = Dias(comida);
        var fracao = FracaoDe(comida);
        var cabecas = naConta.Sum(l => l.Cabecas);

        Faixa? animais = null, falta = null;
        IReadOnlyList<SobraDoLote> sobras = [];
        if (fracao is { } f && diasAteAlvo is { } diasAlvo)
        {
            animais = new(Math.Min(cabecas, Math.Floor(cabecas * f.De)), Math.Min(cabecas, Math.Floor(cabecas * f.Ate)));
            var precisa = demanda * diasAlvo;
            falta = new(Math.Max(0, Math.Round(precisa - comida * (1 + margem), 0)), Math.Max(0, Math.Round(precisa - comida * (1 - margem), 0)));
            var centro = comida / precisa;
            if (centro < 1)
                sobras = [.. naConta
                    .Select(l => new SobraDoLote(l, (int)Math.Ceiling(l.Cabecas * (1 - centro))))
                    .Where(s => s.Sobram > 0)
                    // O app sugere: os lotes com animais marcados para descarte vêm primeiro
                    .OrderByDescending(s => s.Lote.Improdutivos + s.Lote.NoPesoDeAbate > 0)
                    .ThenByDescending(s => s.Sobram)
                    .ThenBy(s => s.Lote.Nome, StringComparer.CurrentCulture)];
        }

        return new AjusteDeLotacao
        {
            Hoje = hoje,
            Alvo = alvo,
            DiasAteAlvo = diasAteAlvo,
            Problemas = problemas,
            Cabecas = cabecas,
            DemandaKgDia = Math.Round(demanda, 1),
            CapimUtilKg = Math.Round(capim, 0),
            DiasDePasto = diasDePasto,
            AcabaOPasto = Datas(diasDePasto),
            DiasComReservas = diasComReservas,
            AcabaComReservas = Datas(diasComReservas),
            Fracao = fracao,
            FracaoSoPasto = medidos.Count > 0 ? FracaoDe(capim) : null,
            AnimaisQueAguenta = animais,
            FaltaKgSeco = falta,
            Sobras = sobras,
            Reservas = naContaReservas,
            PastosMedidos = medidos,
            PastosSemMedida = semMedida,
            LotesSemPeso = semPeso,
            LotesNoCurral = noCurral,
        };
    }

    /// <summary>
    /// Quanto os lotes no pasto comem por dia, pesado seco: cabeças × peso × consumo da categoria (% do peso vivo). Lote no
    /// curral (come o trato) e lote sem peso ficam de fora. Zero: nenhum lote na conta.
    /// </summary>
    public static decimal Demanda(IEnumerable<LoteParaAjuste> lotes, ParametrosPasto parametros) =>
        lotes.Where(l => l.Cabecas > 0 && !l.NoCurral && l.PesoKg is > 0).Sum(l => l.Cabecas * l.PesoKg!.Value * parametros.Consumo(l.Categoria));

    /// <summary>Os tipos do estoque que contam como reserva de comida (palma, silagem e feno).</summary>
    public static IReadOnlyList<TipoSuplemento> TiposDeReserva { get; } = [TipoSuplemento.Palma, TipoSuplemento.Silagem, TipoSuplemento.Feno];

    /// <summary>
    /// De qual alimento do catálogo vem a matéria seca de cada tipo de reserva: palma, silagem de sorgo e feno de capim
    /// buffel (os números que a área técnica mantém no catálogo dos alimentos).
    /// </summary>
    public static string? CodigoDaMateriaSeca(TipoSuplemento tipo) => tipo switch
    {
        TipoSuplemento.Palma => CodigosIngrediente.Palma,
        TipoSuplemento.Silagem => CodigosIngrediente.SilagemSorgo,
        TipoSuplemento.Feno => CodigosIngrediente.FenoBuffel,
        _ => null,
    };

    /// <summary>
    /// As reservas guardadas, pelo saldo do estoque de palma, silagem e feno (peso natural), cada uma com a matéria seca do
    /// catálogo. Produto sem saldo, ou sem a matéria seca no catálogo, fica de fora.
    /// </summary>
    /// <param name="noCampo">O que resta das reservas no campo (palma e capineira não cortadas), já somado ao saldo do
    /// estoque: só para a linha dizer quanto é do campo.</param>
    public static IReadOnlyList<ReservaParaAjuste> Reservas(IEnumerable<SituacaoEstoque> estoque, IReadOnlyDictionary<string, decimal> materiaSecaPorCodigo,
        IEnumerable<ReservaNoCampo>? noCampo = null)
    {
        var doCampo = (noCampo ?? []).GroupBy(r => r.Produto.Chave).ToDictionary(g => g.Key, g => g.Sum(r => r.RestaKg));
        return [.. estoque.Where(e => e.SaldoKg > 0 && CodigoDaMateriaSeca(e.Produto.Tipo) is { } codigo && materiaSecaPorCodigo.ContainsKey(codigo))
            .Select(e => new ReservaParaAjuste(e.Produto.Tipo, e.Produto.NomeNaTela, e.SaldoKg, materiaSecaPorCodigo[CodigoDaMateriaSeca(e.Produto.Tipo)!],
                Math.Min(e.SaldoKg, doCampo.GetValueOrDefault(e.Produto.Chave))))
            .OrderBy(r => r.Tipo).ThenBy(r => r.Nome, StringComparer.CurrentCulture)];
    }

    /// <summary>
    /// Quantos dias a mais uma quantidade de comida guardada segura o rebanho: kg × matéria seca ÷ demanda do dia (para
    /// baixo). Zero sem demanda.
    /// </summary>
    public static int DiasAMais(decimal kgNatural, decimal materiaSecaPct, decimal demandaKgDia) =>
        demandaKgDia > 0 && kgNatural > 0 ? (int)Math.Floor(kgNatural * materiaSecaPct / 100m / demandaKgDia) : 0;

    /// <summary>Um número de centro como faixa: a margem para mais e para menos (dias: para baixo, inteiros).</summary>
    public static Faixa EmFaixa(decimal centro, decimal margem, bool inteiro)
    {
        var de = centro * (1 - margem);
        var ate = centro * (1 + margem);
        return inteiro ? new(Math.Floor(de), Math.Floor(ate)) : new(Math.Round(de, 3), Math.Round(ate, 3));
    }
}
