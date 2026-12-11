using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Ganho de peso entre duas pesagens. Dias e ganho sempre por animal (peso médio).</summary>
public sealed record GanhoNoPeriodo(DateOnly Inicio, DateOnly Fim, decimal PesoInicial, decimal PesoFinal)
{
    public int Dias => Fim.DayNumber - Inicio.DayNumber;
    public decimal GanhoKg => PesoFinal - PesoInicial;
    public decimal GanhoPorDia => Math.Round(GanhoKg / Dias, 3, MidpointRounding.AwayFromZero);
}

/// <summary>
/// O peso do lote numa data à frente, como faixa: <see cref="PesoDe"/> e <see cref="PesoAte"/> vão de nenhum
/// ganho até o ganho das últimas pesagens (na seca o ganho costuma cair). <see cref="ConsumoAMaisPct"/> é quanto
/// o animal come e bebe a mais do que na última pesagem, no ritmo de ganho de agora (0 quando não ganha).
/// </summary>
public sealed record ProjecaoDePeso(DateOnly Data, DateOnly DataPesagem, decimal PesoPesagem, decimal PesoDe, decimal PesoAte, int ConsumoAMaisPct)
{
    public bool Perdendo => PesoDe < PesoPesagem;
}

/// <summary>Pesagens e ração de outro lote parecido (mesma categoria, mesma fazenda), para comparar.</summary>
public sealed record OutroLote(string Nome, IReadOnlyList<Pesagem> Pesagens, IReadOnlyList<Suplemento> Suplementos);

/// <summary>
/// Ganho por dia, custo da arroba só com a ração e comparação entre rações, sem banco e sem tela.
/// Sempre com os números do próprio produtor; com dado insuficiente, "sem dado", nunca um número.
/// </summary>
public sealed class ServicoGanho(Frases frases, ConfiguracaoGado configuracao)
{
    private FrasesGanho Textos => frases.Gado.Ganho;

    /// <summary>
    /// Ganho mais recente: da última pesagem até a pesagem mais nova que tenha pelo menos o intervalo
    /// mínimo antes dela. Nulo (sem dado) com menos de duas pesagens ou intervalo curto.
    /// </summary>
    public GanhoNoPeriodo? GanhoRecente(IEnumerable<Pesagem> pesagens)
    {
        var ordem = pesagens.OrderBy(p => p.Data).ThenBy(p => p.Id).ToList();
        if (ordem.Count < 2) return null;
        var fim = ordem[^1];
        var inicio = ordem.LastOrDefault(p => fim.Data.DayNumber - p.Data.DayNumber >= configuracao.IntervaloMinimoPesagemDias);
        return inicio is null ? null : new GanhoNoPeriodo(inicio.Data, fim.Data, inicio.PesoMedioKg, fim.PesoMedioKg);
    }

    /// <summary>
    /// Os períodos com dado, um atrás do outro: cada um começa onde o anterior acabou e termina na
    /// primeira pesagem com o intervalo mínimo. Para o histórico e o resumo por ano.
    /// </summary>
    public IReadOnlyList<GanhoNoPeriodo> Periodos(IEnumerable<Pesagem> pesagens)
    {
        var ordem = pesagens.OrderBy(p => p.Data).ThenBy(p => p.Id).ToList();
        var periodos = new List<GanhoNoPeriodo>();
        if (ordem.Count == 0) return periodos;
        var inicio = ordem[0];
        foreach (var p in ordem.Skip(1))
        {
            if (p.Data.DayNumber - inicio.Data.DayNumber < configuracao.IntervaloMinimoPesagemDias) continue;
            periodos.Add(new GanhoNoPeriodo(inicio.Data, p.Data, inicio.PesoMedioKg, p.PesoMedioKg));
            inicio = p;
        }
        return periodos;
    }

    /// <summary>
    /// Custo para ganhar uma arroba só com a ração, no período: custo por animal (kg/dia × preço × dias
    /// de cada registro dentro do período) ÷ (ganho do animal ÷ kg por arroba). Nulo quando o animal
    /// não ganhou peso, quando nada foi dado no período ou quando falta o preço de algum registro.
    /// </summary>
    public decimal? CustoPorArroba(GanhoNoPeriodo periodo, IEnumerable<Suplemento> suplementos)
    {
        if (periodo.GanhoKg <= 0 || periodo.Dias <= 0) return null;
        var noPeriodo = suplementos.Select(s => (Suplemento: s, Dias: DiasEmComum(s, periodo))).Where(x => x.Dias > 0).ToList();
        if (noPeriodo.Count == 0 || noPeriodo.Any(x => x.Suplemento.PrecoKg is null)) return null;

        var custoPorAnimal = noPeriodo.Sum(x => x.Suplemento.KgDiaPorAnimal * x.Suplemento.PrecoKg!.Value * x.Dias);
        var arrobas = periodo.GanhoKg / configuracao.KgPorArroba;
        return Math.Round(custoPorAnimal / arrobas, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Algum registro do período não tem preço (para a tela pedir o preço).</summary>
    public static bool FaltaPreco(GanhoNoPeriodo periodo, IEnumerable<Suplemento> suplementos) =>
        suplementos.Any(s => DiasEmComum(s, periodo) > 0 && s.PrecoKg is null);

    /// <summary>Dias de [desde, ate) dentro de [início, fim) do período; em uso vai até o fim do período.</summary>
    public static int DiasEmComum(Suplemento s, GanhoNoPeriodo periodo)
    {
        var de = Math.Max(s.Desde.DayNumber, periodo.Inicio.DayNumber);
        var ate = Math.Min((s.Ate ?? periodo.Fim).DayNumber, periodo.Fim.DayNumber);
        return Math.Max(0, ate - de);
    }

    /// <summary>
    /// Ganho por dia enquanto o lote comia um registro: primeira e última pesagem dentro do tempo em
    /// que ele estava em uso (de <c>desde</c> até <c>ate</c>, ou até hoje), com o intervalo mínimo.
    /// </summary>
    public GanhoNoPeriodo? GanhoComRacao(Suplemento s, IEnumerable<Pesagem> pesagens)
    {
        var dentro = pesagens.Where(p => p.Data >= s.Desde && (s.Ate is null || p.Data <= s.Ate)).OrderBy(p => p.Data).ThenBy(p => p.Id).ToList();
        if (dentro.Count < 2) return null;
        var (primeira, ultima) = (dentro[0], dentro[^1]);
        return ultima.Data.DayNumber - primeira.Data.DayNumber < configuracao.IntervaloMinimoPesagemDias
            ? null
            : new GanhoNoPeriodo(primeira.Data, ultima.Data, primeira.PesoMedioKg, ultima.PesoMedioKg);
    }

    /// <summary>
    /// "Com a ração X, o animal ganhou mais por dia do que com Y." Primeiro dentro do próprio lote: o
    /// registro mais recente com ganho contra outro, de outro nome, que não tenha sido dado ao mesmo
    /// tempo. Sem isso, contra lotes parecidos (mesma categoria) da mesma fazenda. Nulo sem dois
    /// períodos comparáveis ou com ganho igual.
    /// </summary>
    public string? Comparacao(IReadOnlyList<Pesagem> pesagens, IReadOnlyList<Suplemento> suplementos, IEnumerable<OutroLote> parecidos)
    {
        var meus = ComGanho(suplementos, pesagens);
        if (meus.Count == 0) return null;
        var atual = meus[0];

        var mesmoLote = meus.Skip(1).FirstOrDefault(o => !SeSobrepoem(o.Suplemento, atual.Suplemento) && MesmoNome(o.Suplemento, atual.Suplemento) is false);
        if (mesmoLote.Suplemento is not null)
            return Frase(atual, mesmoLote, lote: null);

        foreach (var outro in parecidos)
        {
            var dele = ComGanho(outro.Suplementos, outro.Pesagens).FirstOrDefault(o => MesmoNome(o.Suplemento, atual.Suplemento) is false);
            if (dele.Suplemento is not null)
                return Frase(atual, dele, outro.Nome);
        }
        return null;
    }

    private List<(Suplemento Suplemento, GanhoNoPeriodo Ganho)> ComGanho(IEnumerable<Suplemento> suplementos, IEnumerable<Pesagem> pesagens) =>
        [.. suplementos.OrderByDescending(s => s.Desde).ThenByDescending(s => s.Id)
            .Select(s => (Suplemento: s, Ganho: GanhoComRacao(s, pesagens)))
            .Where(x => x.Ganho is not null)
            .Select(x => (x.Suplemento, x.Ganho!))];

    private static bool SeSobrepoem(Suplemento a, Suplemento b) =>
        a.Desde < (b.Ate ?? DateOnly.MaxValue) && b.Desde < (a.Ate ?? DateOnly.MaxValue);

    private static bool MesmoNome(Suplemento a, Suplemento b) =>
        string.Equals(a.NomeNaTela, b.NomeNaTela, StringComparison.OrdinalIgnoreCase);

    private string? Frase((Suplemento Suplemento, GanhoNoPeriodo Ganho) a, (Suplemento Suplemento, GanhoNoPeriodo Ganho) b, string? lote)
    {
        var (ga, gb) = (Math.Round(a.Ganho.GanhoPorDia, 2), Math.Round(b.Ganho.GanhoPorDia, 2));
        if (ga == gb) return null;
        var (melhor, pior) = ga > gb ? (a.Suplemento, b.Suplemento) : (b.Suplemento, a.Suplemento);
        return lote is null
            ? Preencher(Textos.Comparacao, ("nome", melhor.NomeNaTela), ("outra", pior.NomeNaTela))
            : Preencher(Textos.ComparacaoOutroLote, ("nome", melhor.NomeNaTela), ("outra", pior.NomeNaTela), ("lote", lote));
    }

    /// <summary>Daqui a quantos dias o lote mostra o peso projetado.</summary>
    public const int DiasDaProjecao = 30;

    /// <summary>Com a última pesagem mais velha que isso, o ganho dela já não diz como o lote está: sem projeção.</summary>
    public const int DiasMaximosSemPesar = 120;

    /// <summary>
    /// O ganho por dia que serve para projetar: o das últimas pesagens, desde que a última não seja velha demais.
    /// Nulo é "sem dado". Usado no peso do lote e na água que ele bebe.
    /// </summary>
    public GanhoNoPeriodo? GanhoParaProjetar(IEnumerable<Pesagem> pesagens, DateOnly hoje) =>
        GanhoRecente(pesagens) is { } ganho && hoje.DayNumber - ganho.Fim.DayNumber <= DiasMaximosSemPesar ? ganho : null;

    /// <summary>
    /// O peso daqui a <see cref="DiasDaProjecao"/> dias, de nenhum ganho até o ganho das últimas pesagens (contado da
    /// data da última pesagem). Nulo sem duas pesagens com o intervalo mínimo, ou com a última velha demais.
    /// </summary>
    public ProjecaoDePeso? Projetar(IEnumerable<Pesagem> pesagens, DateOnly hoje)
    {
        if (GanhoParaProjetar(pesagens, hoje) is not { } ganho) return null;
        var data = hoje.AddDays(DiasDaProjecao);
        var peso = ganho.PesoFinal;
        var projetado = Math.Round(peso + ganho.GanhoPorDia * (data.DayNumber - ganho.Fim.DayNumber), 0, MidpointRounding.AwayFromZero);
        var aMais = projetado > peso ? (int)Math.Round((projetado / peso - 1) * 100, 0, MidpointRounding.AwayFromZero) : 0;
        return new ProjecaoDePeso(data, ganho.Fim, peso, Math.Min(peso, projetado), Math.Max(peso, projetado), aMais);
    }

    /// <summary>As frases do "daqui a 30 dias": a faixa, o consumo a mais e o aviso da seca; ou o "sem dado" com o motivo.</summary>
    public IReadOnlyList<string> FrasesProjecao(ProjecaoDePeso? projecao, IEnumerable<Pesagem> pesagens, DateOnly hoje)
    {
        if (projecao is null)
        {
            var ultima = pesagens.OrderBy(p => p.Data).LastOrDefault();
            return GanhoRecente(pesagens) is not null && ultima is not null
                ? [Preencher(Textos.ProjecaoPesagemAntiga, ("data", Datas.PorExtenso(ultima.Data, hoje)))]
                : [Preencher(Textos.ProjecaoSemDado, ("dias", configuracao.IntervaloMinimoPesagemDias))];
        }
        var (de, ate) = (Numeros.Kg(projecao.PesoDe), Numeros.Kg(projecao.PesoAte));
        if (projecao.Perdendo)
            return [Preencher(Textos.ProjecaoPerdendo, ("de", de), ("ate", ate))];
        if (projecao.PesoDe == projecao.PesoAte)
            return [Preencher(Textos.ProjecaoParado, ("peso", ate))];
        List<string> frases = [Preencher(Textos.Projecao, ("de", de), ("ate", ate))];
        if (projecao.ConsumoAMaisPct > 0) frases.Add(Preencher(Textos.ProjecaoConsumo, ("pct", projecao.ConsumoAMaisPct)));
        frases.Add(Textos.ProjecaoSeca);
        return frases;
    }

    /// <summary>"De 1 de setembro a 1 de outubro, cada animal deste lote ganhou 0,5 kg por dia." ou o pedido de pesar de novo.</summary>
    public string FraseGanho(GanhoNoPeriodo? ganho, DateOnly hoje)
    {
        if (ganho is null) return Textos.SemDado;
        var (inicio, fim) = (Datas.PorExtenso(ganho.Inicio, hoje), Datas.PorExtenso(ganho.Fim, hoje));
        var porDia = Math.Round(ganho.GanhoPorDia, 2, MidpointRounding.AwayFromZero);
        return porDia >= 0
            ? Preencher(Textos.Ganhou, ("inicio", inicio), ("fim", fim), ("ganho", Numeros.Kg(porDia)))
            : Preencher(Textos.Perdeu, ("inicio", inicio), ("fim", fim), ("perda", Numeros.Kg(-porDia)));
    }

    public string FraseCusto(decimal custo) => Preencher(Textos.CustoArroba, ("valor", Numeros.Reais(custo)));

    /// <summary>
    /// Referência de campo do tipo escolhido (do arquivo de frases), com os kg por animal quando o lote
    /// tem peso. Nula para tipo sem referência. Não é recomendação do app.
    /// </summary>
    public string? Referencia(TipoSuplemento tipo, decimal? pesoKg)
    {
        var r = frases.Gado.Referencia;
        var chave = char.ToLowerInvariant(tipo.ToString()[0]) + tipo.ToString()[1..];
        if (!r.Tipos.TryGetValue(chave, out var faixa)) return null;
        string Pct(decimal v) => $"{v.ToString("0.##", Numeros.PtBr)}%";
        var textoFaixa = faixa.De == faixa.Ate ? Pct(faixa.De) : $"{Pct(faixa.De)} a {Pct(faixa.Ate)}";
        if (pesoKg is not { } peso)
            return Preencher(r.Texto, ("tipo", tipo.Nome()), ("faixa", textoFaixa));
        string Kg(decimal pct) => Math.Round(peso * pct / 100, 2).ToString("0.##", Numeros.PtBr);
        var kg = faixa.De == faixa.Ate ? $"{Kg(faixa.De)} kg" : $"{Kg(faixa.De)} a {Kg(faixa.Ate)} kg";
        return Preencher(r.TextoComPeso, ("tipo", tipo.Nome()), ("faixa", textoFaixa), ("kg", kg), ("peso", Numeros.Kg(peso)));
    }

    /// <summary>Eventos de pesagem e de ração para o histórico do lote.</summary>
    public IReadOnlyList<EventoLote> Historico(IEnumerable<Pesagem> pesagens, IEnumerable<Suplemento> suplementos)
    {
        var h = frases.Gado.Historico;
        var eventos = pesagens.Select(p => new EventoLote(p.Data, TipoEventoLote.Pesagem,
            Preencher(h.Pesagem, ("peso", Numeros.Kg(p.PesoMedioKg)), ("animais", Numeros.Inteiro(p.QtdAnimais))))).ToList();
        foreach (var s in suplementos)
        {
            eventos.Add(new EventoLote(s.Desde, TipoEventoLote.MudouARacao,
                Preencher(h.Comecou, ("nome", s.NomeNaTela), ("kg", Numeros.Kg(s.KgDiaPorAnimal)))));
            if (s.Ate is { } ate)
                eventos.Add(new EventoLote(ate, TipoEventoLote.MudouARacao, Preencher(h.Parou, ("nome", s.NomeNaTela))));
        }
        return eventos;
    }
}
