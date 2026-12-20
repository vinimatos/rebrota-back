using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// "O que mudou": compara uma foto do satélite com outra, pasto a pasto, com a chuva entre as duas e o gado em cada
/// pasto no período. Regra pura: recebe as leituras, a chuva, onde os lotes estiveram, as duas datas e o "hoje".
/// </summary>
/// <remarks>
/// Os limiares saíram da série real da Campo Formoso (2018 a 8/11/2026, só fotos 80% limpas): entre duas fotos
/// seguidas na seca, sem chuva, o verde da área aberta varia 0,05 ou mais em 36% das vezes (nuvem fina, ângulo do sol),
/// mas passa de 0,08 bem menos; a resposta de verdade à chuva sobe de 0,17 a 0,45. Por isso "mais verde" pede 0,08
/// (não os 0,05 do <see cref="ServicoChuva.SubidaQueVerdeja"/>, que olha 45 dias depois de um pulso de chuva) e
/// "bem mais verde", 0,15. A caatinga varia mais e responde diferente: fica fora do ranking dos pastos.
/// </remarks>
public sealed class ServicoMudancaDoPasto(Frases frases)
{
    public const double Mudou = 0.08;
    public const double MudouMuito = 0.15;
    /// <summary>Diferença mínima entre as médias para dizer que o pasto descansado respondeu diferente do com gado.</summary>
    public const double DiferencaEntreGrupos = 0.08;
    /// <summary>Pastos necessários em cada grupo para comparar descansado × com gado.</summary>
    public const int MinimoPorGrupo = 2;
    /// <summary>"Ano passado nesta época": a foto mais perto de um ano antes, até tantos dias de distância.</summary>
    public const int ToleranciaAnoPassado = 20;

    private FrasesMudou Textos => frases.Mudou;

    public ServicoMudancaDoPasto() : this(Padrao) { }

    public static Mudanca Classificar(double diferenca) => diferenca switch
    {
        >= MudouMuito => Mudanca.BemMaisVerde,
        >= Mudou => Mudanca.MaisVerde,
        <= -MudouMuito => Mudanca.BemMaisSeco,
        <= -Mudou => Mudanca.MaisSeco,
        _ => Mudanca.Parecido,
    };

    /// <summary>O grupo da lista em que a mudança entra.</summary>
    public static GrupoDaMudanca Grupo(Mudanca mudanca) => mudanca switch
    {
        Mudanca.MaisSeco or Mudanca.BemMaisSeco => GrupoDaMudanca.MaisSecos,
        Mudanca.MaisVerde or Mudanca.BemMaisVerde => GrupoDaMudanca.MaisVerdes,
        Mudanca.Parecido => GrupoDaMudanca.Parecidos,
        _ => GrupoDaMudanca.SemFoto,
    };

    /// <summary>
    /// A lista em grupos, na ordem de atenção: os que ficaram mais secos primeiro (do que mais perdeu verde), depois os
    /// mais verdes (do que mais ganhou), os parecidos (do que mais perdeu, mesmo pouco) e os sem foto (na ordem
    /// recebida). Grupo vazio não entra. A classificação é a de <see cref="Classificar"/>: nada novo é decidido aqui.
    /// </summary>
    public static IReadOnlyList<GrupoDeMudanca> Agrupar(IReadOnlyList<MudancaDaArea> pastos) =>
        [.. pastos.GroupBy(p => Grupo(p.Mudanca))
            .OrderBy(g => g.Key)
            .Select(g => new GrupoDeMudanca(g.Key, g.Key switch
            {
                GrupoDaMudanca.MaisVerdes => [.. g.OrderByDescending(p => p.Diferenca ?? 0)],
                GrupoDaMudanca.SemFoto => [.. g],
                _ => [.. g.OrderBy(p => p.Diferenca ?? 0)],
            }))];

    /// <summary>O resultado do pasto numa frase, para o cartão (a mesma classificação do selo).</summary>
    public string Resultado(Mudanca mudanca) => mudanca switch
    {
        Mudanca.BemMaisVerde => Textos.ResultadoBemMaisVerde,
        Mudanca.MaisVerde => Textos.ResultadoMaisVerde,
        Mudanca.Parecido => Textos.ResultadoParecido,
        Mudanca.MaisSeco => Textos.ResultadoMaisSeco,
        Mudanca.BemMaisSeco => Textos.ResultadoBemMaisSeco,
        _ => Textos.ResultadoSemFoto,
    };

    /// <summary>A lista em grupos (<see cref="Agrupar"/>), cada um com o título pronto para a tela.</summary>
    public IReadOnlyList<GrupoDeMudanca> AgruparComTitulos(IReadOnlyList<MudancaDaArea> pastos) =>
        [.. Agrupar(pastos).Select(g => g with { Titulo = Titulo(g.Grupo) })];

    /// <summary>O título do grupo na lista.</summary>
    public string Titulo(GrupoDaMudanca grupo) => grupo switch
    {
        GrupoDaMudanca.MaisSecos => Textos.GrupoMaisSecos,
        GrupoDaMudanca.MaisVerdes => Textos.GrupoMaisVerdes,
        GrupoDaMudanca.Parecidos => Textos.GrupoParecidos,
        _ => Textos.GrupoSemFoto,
    };

    /// <summary>O que é o número do verde, com o limite de "parecido" da regra (<see cref="Mudou"/>).</summary>
    public string ExplicaVerde() => Preencher(Textos.VerdeExplica, ("limite", Numeros.Verde(Mudou)));

    /// <summary>As datas com foto boa em alguma área, da mais nova para a mais velha.</summary>
    public static IReadOnlyList<FotoDaFazenda> Fotos(IReadOnlyList<AreaParaComparar> areas) =>
        [.. areas.SelectMany(a => a.Leituras.Where(l => l.Valida).Select(l => l.Data).Distinct())
            .GroupBy(d => d)
            .Select(g => new FotoDaFazenda(g.Key, g.Count(), areas.Count))
            .OrderByDescending(f => f.Data)];

    /// <summary>
    /// As duas datas da comparação. Sem nada pedido, a última foto e a anterior. Data pedida que não tem foto vai para
    /// a foto mais perto; com as duas trocadas, desvira. Nulo com menos de duas fotos.
    /// </summary>
    public static (DateOnly De, DateOnly Ate)? Escolher(IReadOnlyList<FotoDaFazenda> fotos, DateOnly? de, DateOnly? ate, AtalhoComparacao? atalho)
    {
        if (fotos.Count < 2) return null;
        var datas = fotos.Select(f => f.Data).OrderBy(d => d).ToList();
        var fim = ate is { } a ? MaisPerto(datas, a) : datas[^1];
        DateOnly inicio;
        if (de is { } d && atalho is null) inicio = MaisPerto(datas, d);
        else
        {
            var antes = datas.Where(x => x < fim).ToList();
            if (antes.Count == 0) return (datas[0], datas[1]);
            inicio = atalho switch
            {
                AtalhoComparacao.UmMes => antes.LastOrDefault(x => x <= fim.AddDays(-30), antes[0]),
                AtalhoComparacao.AnoPassado => MaisPerto(antes, fim.AddYears(-1)) is var ano && Math.Abs(ano.DayNumber - fim.AddYears(-1).DayNumber) <= ToleranciaAnoPassado
                    ? ano : antes[^1],
                _ => antes[^1],
            };
        }
        if (inicio == fim) inicio = datas.LastOrDefault(x => x < fim, datas.First(x => x > fim));
        return inicio < fim ? (inicio, fim) : (fim, inicio);
    }

    /// <summary>Tem foto da fazenda um ano antes (para mostrar o atalho "Ano passado nesta época").</summary>
    public static bool TemAnoPassado(IReadOnlyList<FotoDaFazenda> fotos, DateOnly ate) =>
        fotos.Any(f => Math.Abs(f.Data.DayNumber - ate.AddYears(-1).DayNumber) <= ToleranciaAnoPassado);

    private static DateOnly MaisPerto(IReadOnlyList<DateOnly> datas, DateOnly alvo) =>
        datas.OrderBy(x => Math.Abs(x.DayNumber - alvo.DayNumber)).ThenBy(x => x).First();

    /// <param name="ocupacoes">Onde os lotes estiveram; nulo quando quem vê não vê o rebanho.</param>
    /// <param name="chuva">A chuva da fazenda, um valor por dia (<see cref="ServicoChuva.Combinar"/>).</param>
    public ComparacaoDeFotos Comparar(IReadOnlyList<AreaParaComparar> areas, IReadOnlyList<ChuvaDia> chuva,
        IReadOnlyList<OcupacaoDaArea>? ocupacoes, DateOnly de, DateOnly ate, DateOnly hoje)
    {
        var mudancas = areas.Where(a => a.Tipo != TipoArea.Represa)
            .Select(a => DaArea(a, ocupacoes, de, ate, hoje))
            .OrderBy(m => m.Mudanca == Mudanca.SemFoto)
            .ThenByDescending(m => m.Diferenca ?? 0)
            .ThenBy(m => m.Nome, StringComparer.CurrentCulture)
            .ToList();
        var pastos = mudancas.Where(m => m.Tipo != TipoArea.Caatinga).ToList();
        var caatinga = mudancas.Where(m => m.Tipo == TipoArea.Caatinga).ToList();

        // A chuva depois da primeira foto, até o dia da segunda
        var entre = chuva.Where(c => c.Data > de && c.Data <= ate).ToList();
        var separada = ServicoChuva.Separar(entre);
        var incompleta = entre.Select(c => c.Data).Distinct().Count() < ate.DayNumber - de.DayNumber;

        var parcial = new ComparacaoDeFotos(de, ate, "", "", pastos, caatinga) { Chuva = separada, ChuvaIncompleta = incompleta };
        return parcial with
        {
            Resumo = Resumo(parcial),
            FraseChuva = FraseChuva(entre, separada, incompleta, hoje),
            DescansoXGado = ocupacoes is null ? null : DescansoXGado(pastos),
        };
    }

    private MudancaDaArea DaArea(AreaParaComparar area, IReadOnlyList<OcupacaoDaArea>? ocupacoes, DateOnly de, DateOnly ate, DateOnly hoje)
    {
        var antes = area.Leituras.FirstOrDefault(l => l.Valida && l.Data == de);
        var depois = area.Leituras.FirstOrDefault(l => l.Valida && l.Data == ate);
        var epocaAntes = antes is null ? null : Epoca(area, antes);
        var epocaDepois = depois is null ? null : Epoca(area, depois);
        (GadoNoPeriodo? gado, string? fraseGado) = (null, null);
        if (ocupacoes is not null) (gado, fraseGado) = Gado([.. ocupacoes.Where(o => o.AreaId == area.Id)], de, ate, hoje);
        var diferenca = antes is null || depois is null ? (double?)null : Math.Round(depois.Ndvi - antes.Ndvi, 4);
        var mudanca = diferenca is { } d ? Classificar(d) : Mudanca.SemFoto;
        return new MudancaDaArea(area.Id, area.Nome, area.Tipo, mudanca)
        {
            Resultado = Resultado(mudanca),
            Diferenca = diferenca,
            VerdeAntes = antes?.Ndvi,
            VerdeDepois = depois?.Ndvi,
            EpocaAntes = epocaAntes,
            EpocaDepois = epocaDepois,
            Gado = gado,
            FraseGado = fraseGado,
            FraseEpoca = (epocaAntes, epocaDepois) switch
            {
                ({ } a, { } b) when a == b => Preencher(Textos.EpocaIgual, ("situacao", Minuscula(b.Nome()))),
                ({ } a, { } b) => Preencher(Textos.EpocaMudou, ("antes", Minuscula(a.Nome())), ("depois", Minuscula(b.Nome()))),
                _ => null,
            },
        };
    }

    /// <summary>Situação para a época numa foto, pela faixa normal do mês dela (nula sem faixa).</summary>
    private static Selo? Epoca(AreaParaComparar area, LeituraPonto leitura) =>
        area.Faixas.FirstOrDefault(f => f.Indice == Indice.Ndvi && f.Mes == leitura.Data.Month) is { } faixa
            ? LeituraDoPastoService.SeloDe(LeituraDoPastoService.Classificar(leitura.Ndvi, faixa))
            : null;

    /// <summary>O gado no pasto entre as duas fotos: [desde, ate) de cada lote cruzado com [de, ate].</summary>
    public (GadoNoPeriodo, string) Gado(IReadOnlyList<OcupacaoDaArea> doPasto, DateOnly de, DateOnly ate, DateOnly hoje)
    {
        var noPeriodo = doPasto.Where(o => o.Desde <= ate && (o.Ate is null || o.Ate > de)).ToList();
        if (noPeriodo.Count == 0)
        {
            var saida = doPasto.Where(o => o.Ate is { } fim && fim <= de).Select(o => o.Ate!.Value).DefaultIfEmpty().Max();
            return (GadoNoPeriodo.Descansando, saida == default
                ? Textos.SemGadoRegistrado
                : Preencher(Textos.Descansando, ("dias", ate.DayNumber - saida.DayNumber)));
        }
        var lotes = string.Join(", ", noPeriodo.GroupBy(o => o.Lote).Select(g => Lote(g.First())));
        var entrou = noPeriodo.Where(o => o.Desde > de).Select(o => o.Desde).DefaultIfEmpty().Min();
        var saiu = noPeriodo.Where(o => o.Ate is { } fim && fim < ate).Select(o => o.Ate!.Value).DefaultIfEmpty().Max();
        // Algum lote ficou o período todo: o pasto teve gado do começo ao fim
        if (noPeriodo.Any(o => o.Desde <= de && (o.Ate is null || o.Ate >= ate)))
            return (GadoNoPeriodo.ComGado, Preencher(Textos.ComGado, ("lotes", lotes)));
        return (entrou, saiu) switch
        {
            ({ } e, { } s) when e != default && s != default => (GadoNoPeriodo.EntrouESaiu, Preencher(Textos.EntrouESaiu, ("lotes", lotes))),
            ({ } e, _) when e != default => (GadoNoPeriodo.Entrou, Preencher(Textos.Entrou, ("data", Datas.PorExtenso(e, hoje)), ("lotes", lotes))),
            _ => (GadoNoPeriodo.Saiu, Preencher(Textos.Saiu, ("data", Datas.PorExtenso(saiu, hoje)), ("lotes", lotes))),
        };
    }

    private string Lote(OcupacaoDaArea o) =>
        Preencher(o.Quantidade == 1 ? Textos.LoteUmaCabeca : Textos.Lote, ("lote", o.Lote), ("n", o.Quantidade));

    private string Resumo(ComparacaoDeFotos c)
    {
        var total = c.ComFoto;
        if (total == 0) return Textos.NenhumComFoto;
        var chuva = c.Chuva.Molhou > 0 ? Preencher(Textos.ComChuva, ("mm", Mm(c.Chuva.Molhou))) : Textos.SemChuva;
        var dias = c.Dias == 1 ? Textos.UmDia : Preencher(Textos.Dias, ("dias", c.Dias));
        var verdes = c.MaisVerdes;
        var modelo = verdes == 0 ? Textos.ResumoNenhum
            : verdes == total && total > 1 ? Textos.ResumoTodos
            : verdes == 1 ? Textos.ResumoUm
            : Textos.Resumo;
        var frase = Preencher(modelo, ("periodo", dias), ("chuva", chuva), ("verdes", verdes), ("total", total));

        var resto = new List<string>();
        if (verdes != total)
        {
            if (c.Parecidos > 0) resto.Add(c.Parecidos == 1 ? Textos.UmParecido : Preencher(Textos.Parecidos, ("n", c.Parecidos)));
            if (c.MaisSecos > 0) resto.Add(c.MaisSecos == 1 ? Textos.UmMaisSeco : Preencher(Textos.MaisSecos, ("n", c.MaisSecos)));
        }
        if (resto.Count > 0) frase += " " + Datas.Maiuscula(string.Join(" e ", resto)) + ".";
        var semFoto = c.Pastos.Count - total;
        if (semFoto > 0) frase += " " + (semFoto == 1 ? Textos.UmSemFoto : Preencher(Textos.SemFoto, ("n", semFoto)));
        return frase;
    }

    private string FraseChuva(IReadOnlyList<ChuvaDia> entre, ChuvaSeparada separada, bool incompleta, DateOnly hoje)
    {
        var frase = separada.DiasQueMolharam switch
        {
            0 => Textos.SemChuvaEntre,
            1 => Preencher(Textos.ChuvaUmDia, ("mm", Mm(separada.Molhou)), ("data", Datas.PorExtenso(entre.First(c => c.Mm >= ServicoChuva.ChuvaQueMolha).Data, hoje))),
            var n => Preencher(Textos.ChuvaEntre, ("mm", Mm(separada.Molhou)), ("dias", n),
                ("maior", Mm(entre.Max(c => c.Mm))), ("data", Datas.PorExtenso(entre.OrderByDescending(c => c.Mm).ThenBy(c => c.Data).First().Data, hoje))),
        };
        return incompleta ? frase + " " + Textos.ChuvaIncompleta : frase;
    }

    /// <summary>Média da mudança dos pastos sem gado no período × a dos com gado o tempo todo.</summary>
    private string? DescansoXGado(IReadOnlyList<MudancaDaArea> pastos)
    {
        var descansando = pastos.Where(p => p.Gado == GadoNoPeriodo.Descansando && p.Diferenca is not null).ToList();
        var comGado = pastos.Where(p => p.Gado == GadoNoPeriodo.ComGado && p.Diferenca is not null).ToList();
        if (descansando.Count < MinimoPorGrupo || comGado.Count < MinimoPorGrupo) return null;
        var diferenca = descansando.Average(p => p.Diferenca!.Value) - comGado.Average(p => p.Diferenca!.Value);
        var modelo = diferenca >= DiferencaEntreGrupos ? Textos.DescansoMaisVerde
            : diferenca <= -DiferencaEntreGrupos ? Textos.GadoMaisVerde
            : Textos.DescansoIgual;
        return Preencher(modelo, ("n", descansando.Count), ("m", comGado.Count));
    }

    // ------------------------------------------------------------------ notificações

    /// <summary>
    /// As notificações de uma comparação (a da última foto com a anterior): a foto nova, os pastos descansados que
    /// ficaram mais verdes e os que não responderam a uma chuva boa. Cada uma tem uma chave: a mesma foto não avisa
    /// duas vezes. Foto de mais de <see cref="DiasParaAvisarFoto"/> dias não avisa (importação de histórico antigo).
    /// </summary>
    public IReadOnlyList<NovaNotificacao> Notificacoes(Guid fazendaId, ComparacaoDeFotos c, DateOnly hoje)
    {
        var lista = new List<NovaNotificacao>();
        if (hoje.DayNumber - c.Ate.DayNumber > DiasParaAvisarFoto || c.ComFoto == 0) return lista;
        var link = $"/fazenda/{fazendaId}/pastos/mudou?de={c.De:yyyy-MM-dd}&ate={c.Ate:yyyy-MM-dd}";
        (string, object) de = ("de", Datas.PorExtenso(c.De, hoje)), ate = ("ate", Datas.PorExtenso(c.Ate, hoje));
        var chave = $"{c.Ate:yyyy-MM-dd}";

        lista.Add(new NovaNotificacao(TipoNotificacao.FotoNova, $"foto:{chave}", c.Ate,
            Preencher(Textos.NotificacaoFotoTitulo, ("data", Datas.PorExtenso(c.Ate, hoje))), c.Resumo, link));

        var descansados = c.Pastos.Where(p => p.Gado == GadoNoPeriodo.Descansando && p.Mudanca is Mudanca.MaisVerde or Mudanca.BemMaisVerde)
            .Select(p => p.Nome).ToList();
        if (descansados.Count > 0)
            lista.Add(new NovaNotificacao(TipoNotificacao.DescansoRespondeu, $"descanso:{chave}", c.Ate,
                descansados.Count == 1 ? Textos.NotificacaoDescansoTitulo : Textos.NotificacaoDescansosTitulo,
                Preencher(descansados.Count == 1 ? Textos.NotificacaoDescanso : Textos.NotificacaoDescansos,
                    ("pastos", Lista(descansados)), de, ate), link));

        if (c.Chuva.Molhou >= LinhaDoTempo.ChuvaForteMm)
        {
            var parados = c.Pastos.Where(p => p.Mudanca is Mudanca.Parecido or Mudanca.MaisSeco or Mudanca.BemMaisSeco).Select(p => p.Nome).ToList();
            // Nenhum pasto respondeu: é cedo para a chuva aparecer, não é um pasto com problema
            if (parados.Count > 0 && parados.Count < c.ComFoto)
                lista.Add(new NovaNotificacao(TipoNotificacao.NaoRespondeu, $"nao-respondeu:{chave}", c.Ate,
                    parados.Count == 1 ? Textos.NotificacaoNaoRespondeuTitulo : Textos.NotificacaoNaoResponderamTitulo,
                    Preencher(parados.Count == 1 ? Textos.NotificacaoNaoRespondeu : Textos.NotificacaoNaoResponderam,
                        ("pastos", Lista(parados)), ("mm", Mm(c.Chuva.Molhou)), de, ate), link));
        }
        return lista;
    }

    public const int DiasParaAvisarFoto = 15;
    /// <summary>Chuva forte só avisa se for destes últimos dias (a do satélite chega atrasada; a antiga já não ajuda).</summary>
    public const int DiasParaAvisarChuva = 10;

    /// <summary>Um aviso por dia de chuva forte (<see cref="LinhaDoTempo.ChuvaForteMm"/> mm ou mais) dos últimos dias.</summary>
    public IReadOnlyList<NovaNotificacao> NotificacoesDeChuva(Guid fazendaId, IReadOnlyList<ChuvaDia> chuva, DateOnly hoje) =>
        [.. chuva.Where(c => c.Mm >= LinhaDoTempo.ChuvaForteMm && c.Data <= hoje && hoje.DayNumber - c.Data.DayNumber <= DiasParaAvisarChuva)
            .Select(c => new NovaNotificacao(TipoNotificacao.ChuvaForte, $"chuva:{c.Data:yyyy-MM-dd}", c.Data,
                Preencher(Textos.NotificacaoChuvaTitulo, ("mm", Mm(c.Mm)), ("data", Datas.PorExtenso(c.Data, hoje))),
                Textos.NotificacaoChuva, $"/fazenda/{fazendaId}/chuva"))];

    public const string ChaveDoisSatelites = "dois-satelites";

    /// <summary>
    /// O aviso "Mais fotos do seu pasto", uma vez por fazenda (a chave não repete): quando a fazenda tem a primeira foto
    /// boa do Landsat. O produtor não precisa saber qual satélite é: o app já põe o Landsat na escala do Sentinel-2.
    /// Abrir leva ao painel, onde o cartão some.
    /// </summary>
    public IReadOnlyList<NovaNotificacao> NotificacaoDoisSatelites(Guid fazendaId, bool temFotoDoLandsat, DateOnly hoje) =>
        temFotoDoLandsat
            ? [new NovaNotificacao(TipoNotificacao.DoisSatelites, ChaveDoisSatelites, hoje, Textos.NotificacaoDoisSatelitesTitulo,
                Textos.NotificacaoDoisSatelites, $"/fazenda/{fazendaId}")]
            : [];

    private static string Lista(List<string> nomes) =>
        nomes.Count == 1 ? nomes[0] : string.Join(", ", nomes.Take(nomes.Count - 1)) + " e " + nomes[^1];

    private static string Minuscula(string texto) => texto.Length == 0 ? texto : char.ToLowerInvariant(texto[0]) + texto[1..];

    private static string Mm(double mm) => Numeros.UmaCasa((decimal)Math.Round(mm, 0));
}
