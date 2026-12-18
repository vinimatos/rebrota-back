using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Uma fonte de água que o satélite não vê (cisterna, caixa d'água, poço, água encanada) e os lotes que bebem nela.</summary>
/// <param name="Chegam">Lotes que passam a beber aqui quando a fonte principal deles acaba (esta é a reserva deles).</param>
/// <param name="EntraLitrosDia">Água que entra por dia (carro-pipa do simulador); 0 no dia a dia.</param>
public sealed record FonteDeAgua(Estrutura Estrutura, IReadOnlyList<LoteBebendo> Lotes, IReadOnlyList<LoteChegando>? Chegam = null,
    double EntraLitrosDia = 0);

/// <summary>
/// Autonomia da fazenda, sem banco e sem tela: junta o estoque de comida (a conta do estoque), a água das represas (a
/// conta do satélite) e a das cisternas e caixas d'água (o nível informado), com o rebanho de hoje. Regras:
/// <list type="bullet">
/// <item>Sempre faixa: a data mais tarde é a conta com o consumo de hoje; a mais cedo, com o gado ganhando peso no ritmo
/// das últimas pesagens (come e bebe mais a cada dia).</item>
/// <item>Comida de volume (silagem, palma, feno) e complemento (sal, proteinado, ração) não se somam: a autonomia é a da
/// comida de volume que acaba primeiro; o complemento que acaba antes dela aparece à parte.</item>
/// <item>Sem comida de volume (gado no pasto com suplemento), a tela mostra até quando o suplemento dá, no lugar de
/// "falta lançar"; as contas da seca seguem só com a comida de volume.</item>
/// <item>O pasto fica fora da conta de dias: o satélite não mede quilos de capim.</item>
/// <item>Poço e água encanada não acabam na conta. Sem dado, sem número: diz o que falta lançar.</item>
/// </list>
/// </summary>
public sealed class ServicoAutonomia(Frases frases)
{
    public ServicoAutonomia() : this(Frases.Padrao) { }

    /// <summary>Faltando menos que isso (pela data mais cedo), vai para "O que merece sua atenção?".</summary>
    public const int DiasAtencao = 30;
    public const int DiasUrgente = 15;
    /// <summary>Nível da cisterna informado há mais que isso: a tela pede para conferir.</summary>
    public const int DiasNivelVelho = 30;

    internal FrasesAutonomia Textos => frases.Autonomia;

    /// <summary>O link da fonte da manutenção no balanço (também identifica a linha dela).</summary>
    public static string LinkDaEstrutura(Guid fazendaId, long estruturaId) => $"/fazenda/{fazendaId}/manutencao/{estruturaId}";

    /// <summary>O link da represa no balanço (também identifica a linha dela).</summary>
    public static string LinkDaRepresa(Guid fazendaId, Guid represaId) => $"/fazenda/{fazendaId}/agua#represa-{represaId}";

    public static bool EhVolume(TipoSuplemento tipo) =>
        tipo is TipoSuplemento.Silagem or TipoSuplemento.Palma or TipoSuplemento.Feno or TipoSuplemento.Capineira;

    /// <param name="fatorDeConsumo">Quanto o rebanho come e bebe daqui a tantos dias, em relação a hoje (1 = igual), pelo ganho de peso.</param>
    /// <param name="consumoAguaLitros">Litros por dia que os lotes bebem no dia (nulo: com o peso de hoje), a mesma conta das represas.</param>
    /// <param name="lotesSemComida">Lotes ativos sem nada lançado do que comem no cocho (nem comida de volume, nem suplemento).</param>
    /// <param name="lotesSemAgua">Lotes ativos sem fonte de água marcada.</param>
    /// <param name="reservaDe">Para a fonte (represa ou estrutura): a frase "quando acabar, vão para..." quando todos os lotes dela têm
    /// reserva; nulo quando algum lote não tem para onde ir.</param>
    public AutonomiaDaFazenda Calcular(Guid fazendaId, IReadOnlyList<SituacaoEstoque> estoque, IReadOnlyList<SituacaoRepresa> represas,
        IReadOnlyList<FonteDeAgua> fontes, IReadOnlyList<string> lotesSemComida, IReadOnlyList<string> lotesSemAgua,
        Func<int, double> fatorDeConsumo, Func<IEnumerable<LoteBebendo>, DateOnly?, double> consumoAguaLitros, DateOnly hoje,
        Func<Guid?, long?, string?>? reservaDe = null)
    {
        var lista = new List<FonteDaFazenda>();
        foreach (var s in estoque.Where(s => s.ConsumoKgDia > 0))
        {
            var volume = EhVolume(s.Produto.Tipo);
            DateOnly? de = null;
            if (s.Ate is { } ate)
            {
                var dias = Math.Max(0, ate.DayNumber - hoje.DayNumber);
                de = hoje.AddDays((int)Math.Floor(dias / Math.Max(1, fatorDeConsumo(dias))));
            }
            lista.Add(new(volume ? TipoFonte.Comida : TipoFonte.Complemento, s.Produto.NomeNaTela, OrigemDado.Estimativa,
                Numeros.Kg(Math.Max(0, s.SaldoKg)), Preencher(Textos.PorDia, ("quanto", Numeros.Kg(s.ConsumoKgDia))), de, s.Ate, false,
                s.Ate is null ? Textos.SemContagem : null, null, $"/fazenda/{fazendaId}/estoque"));
        }

        foreach (var r in represas.Where(r => r.Animais > 0 || r.AnimaisQueChegam > 0))
        {
            var semDado = r.Nivel switch
            {
                NivelAgua.SemDados => r.FrasePrincipal,
                NivelAgua.Seca => Textos.RepresaSemAgua,
                _ => null,
            };
            var maisDeUmAno = semDado is null && r.AteDe is null;
            var vai = r.Animais > 0 ? reservaDe?.Invoke(r.AreaId, null) : null;
            lista.Add(new(TipoFonte.Agua, r.Nome, OrigemDado.Satelite, null, null, r.AteDe, r.AteAte, false, semDado,
                vai ?? (maisDeUmAno ? Textos.MaisDeUmAno : null), LinkDaRepresa(fazendaId, r.AreaId), vai is not null));
        }

        foreach (var (e, lotes, chegamOuNulo, entra) in fontes.Where(f => f.Lotes.Count > 0 || f.Chegam is { Count: > 0 }))
        {
            var link = LinkDaEstrutura(fazendaId, e.Id);
            var chegam = chegamOuNulo ?? [];
            var vai = lotes.Count > 0 ? reservaDe?.Invoke(null, e.Id) : null;
            var recebe = chegam.Count > 0
                ? Preencher(Textos.RecebeReserva, ("lotes", string.Join(", ", chegam.Select(c => c.Lote.Nome))),
                    ("data", Datas.PorExtenso(chegam.Min(c => c.Desde), hoje)))
                : null;
            if (e.Tipo.NaoAcaba())
            {
                lista.Add(new(TipoFonte.Agua, e.Nome, OrigemDado.Produtor, null, null, null, null, true, null,
                    Juntar(Textos.NaoAcabaNota, recebe), link));
                continue;
            }
            if (e.LitrosUteis is not { } litros || e.NivelEm is not { } quando)
            {
                lista.Add(new(TipoFonte.Agua, e.Nome, OrigemDado.Produtor, null, null, null, null, false, Textos.SemNivel, null, link));
                continue;
            }
            var hojeLitros = Math.Max(1, consumoAguaLitros(lotes, null));
            int tarde, cedo;
            if (chegam.Count == 0 && entra <= 0)
            {
                tarde = (int)Math.Floor(litros / hojeLitros);
                cedo = (int)Math.Floor(litros / Math.Max(hojeLitros, consumoAguaLitros(lotes, quando.AddDays(tarde))));
            }
            else
            {
                // Dia a dia: os lotes que chegam passam a beber aqui no dia em que a fonte deles acaba
                IEnumerable<LoteBebendo> Bebendo(DateOnly dia) => lotes.Concat(chegam.Where(c => dia >= c.Desde).Select(c => c.Lote));
                tarde = DiasAteAcabar(litros, dia => consumoAguaLitros(Bebendo(quando.AddDays(dia)), null) - entra);
                cedo = Math.Min(tarde, DiasAteAcabar(litros, dia => consumoAguaLitros(Bebendo(quando.AddDays(dia)), quando.AddDays(dia)) - entra));
            }
            // Com o carro-pipa entrando mais do que sai, a água não acaba no horizonte da conta
            var maisDeDoisAnos = tarde >= ServicoRepresa.DiasMaximos;
            var pipa = entra > 0 ? Preencher(Textos.CarroPipa, ("litros", Numeros.Inteiro((int)Math.Round(entra)))) : null;
            lista.Add(new(TipoFonte.Agua, e.Nome, OrigemDado.Produtor,
                Preencher(e.FundoPct is > 0 ? Textos.LitrosUteis : Textos.Litros, ("litros", Numeros.Inteiro((int)Math.Round(litros))),
                    ("data", Datas.PorExtenso(quando, hoje))),
                Preencher(Textos.LitrosPorDia, ("litros", Numeros.Inteiro((int)Math.Round(lotes.Count == 0
                    ? consumoAguaLitros(chegam.Select(c => c.Lote), null) : hojeLitros)))),
                maisDeDoisAnos ? null : quando.AddDays(cedo), maisDeDoisAnos ? null : quando.AddDays(tarde), false, null,
                Juntar(pipa, maisDeDoisAnos ? Textos.MaisDeUmAno : null, vai, recebe, hoje.DayNumber - quando.DayNumber > DiasNivelVelho ? Preencher(Textos.NivelVelho, ("data", Datas.PorExtenso(quando, hoje))) : null),
                link, vai is not null));
        }

        // A fonte cujos lotes têm todos reserva não é o fim da água: a conta segue pela reserva
        FonteDaFazenda? Primeira(TipoFonte tipo) =>
            lista.Where(f => f.Tipo == tipo && !f.ComReserva && f.SemDado is null && f.De is not null).MinBy(f => f.De)
            ?? lista.FirstOrDefault(f => f.Tipo == tipo && !f.ComReserva && f.SemDado is null && (f.NaoAcaba || f.Nota is not null));
        var comida = Primeira(TipoFonte.Comida);
        // Gado no pasto com suplemento: o que acaba primeiro aparece no lugar de "falta lançar" (só na tela)
        var suplemento = comida is null ? Primeira(TipoFonte.Complemento) : null;
        var agua = Primeira(TipoFonte.Agua);
        var complementos = comida?.De is { } deComida
            ? lista.Where(f => f.Tipo == TipoFonte.Complemento && f.De is { } d && d < deComida).OrderBy(f => f.De).ToList()
            : [];

        var falta = new List<string>();
        falta.AddRange(lotesSemComida.Select(l => Preencher(Textos.FaltaComida, ("lote", l))));
        falta.AddRange(lotesSemAgua.Select(l => Preencher(Textos.FaltaAgua, ("lote", l))));
        falta.AddRange(lista.Where(f => f.SemDado is not null).Select(f => $"{f.Nome}: {f.SemDado}"));
        return new(comida, agua, [.. lista.OrderBy(f => f.Tipo == TipoFonte.Agua ? 1 : 0).ThenBy(f => f.De ?? DateOnly.MaxValue)], complementos, falta,
            suplemento);
    }

    /// <summary>
    /// O que lançar para a conta do ponto ficar mais certa: na água, o nível velho da fonte ou o lote sem fonte marcada; na
    /// comida, o lote sem o que come. Nulo quando não falta nada daquele assunto.
    /// </summary>
    private string? MaisCerteza(AutonomiaDaFazenda a, FonteDaFazenda f)
    {
        static string Comeco(string modelo) => modelo.Split('{')[0];
        if (f.Tipo == TipoFonte.Agua && f.Nota is { } nota && nota.Contains(Comeco(Textos.NivelVelho), StringComparison.Ordinal)) return nota;
        var assunto = Comeco(f.Tipo == TipoFonte.Agua ? Textos.FaltaAgua : Textos.FaltaComida);
        return a.Falta.FirstOrDefault(x => x.StartsWith(assunto, StringComparison.Ordinal));
    }

    /// <summary>Dias até a água acabar, somando o consumo de cada dia; no máximo dois anos.</summary>
    private static int DiasAteAcabar(double litros, Func<int, double> litrosNoDia)
    {
        for (var dia = 0; dia < ServicoRepresa.DiasMaximos; dia++)
        {
            litros -= litrosNoDia(dia);
            if (litros < 0) return dia;
        }
        return ServicoRepresa.DiasMaximos;
    }

    private static string? Juntar(params string?[] frases) =>
        frases.Where(f => f is not null).ToList() is { Count: > 0 } lista ? string.Join(" ", lista) : null;

    /// <summary>"de 40 a 55 dias (de 28 de dezembro a 12 de janeiro)", "mais de um ano" ou "não acaba".</summary>
    public string Faixa(FonteDaFazenda f, DateOnly hoje)
    {
        if (f.NaoAcaba) return Textos.NaoAcaba;
        if (f.De is not { } de) return Textos.MaisDeUmAno;
        var ate = f.Ate ?? de;
        var (dDe, dAte) = (Math.Max(0, de.DayNumber - hoje.DayNumber), Math.Max(0, ate.DayNumber - hoje.DayNumber));
        if (dAte == 0) return Textos.JaAcabou;
        return dDe == dAte
            ? Preencher(Textos.FaixaUmDia, ("dias", dAte), ("data", Datas.PorExtenso(ate, hoje)))
            : Preencher(Textos.Faixa, ("de", dDe), ("ate", dAte), ("dataDe", Datas.PorExtenso(de, hoje)), ("dataAte", Datas.PorExtenso(ate, hoje)));
    }

    /// <summary>
    /// As frases do cartão da visão geral: comida, água e o que acaba primeiro. Sem comida de volume, a frase da comida é a
    /// do suplemento (com o lembrete de que ele não substitui o capim).
    /// </summary>
    public (string Comida, string Agua, string? Primeiro) FrasesDoCartao(AutonomiaDaFazenda a, DateOnly hoje)
    {
        var comida = a.Comida is { } c ? Preencher(Textos.Comida, ("faixa", Faixa(c, hoje)))
            : a.Suplemento is { } s ? Preencher(Textos.Suplemento, ("nome", s.Nome), ("faixa", Faixa(s, hoje)))
            : Textos.ComidaSemDado;
        var agua = a.Agua is { } g ? Preencher(Textos.Agua, ("faixa", Faixa(g, hoje))) : Textos.AguaSemDado;
        var primeira = new[] { a.ComidaNaTela, a.Agua }.Where(f => f?.De is not null && !f.NaoAcaba).MinBy(f => f!.De);
        return (comida, agua, primeira is null ? null : Preencher(Textos.Primeiro, ("nome", primeira.Nome)));
    }

    /// <summary>
    /// A resposta curta da tela, um lado para a comida e outro para a água: o número de dias em destaque, as datas embaixo
    /// e "acaba primeiro" no lado que acaba antes. Sem dado, "Falta lançar" e o que lançar. Sem comida de volume, o lado da
    /// comida mostra o suplemento ("Suplemento", com o gado no pasto). As frases inteiras do cartão
    /// (<see cref="FrasesDoCartao"/>) continuam no Início.
    /// </summary>
    public IReadOnlyList<LadoDaResposta> Resposta(AutonomiaDaFazenda a, DateOnly hoje)
    {
        var primeira = new[] { a.ComidaNaTela, a.Agua }.Where(f => f?.De is not null && !f.NaoAcaba).MinBy(f => f!.De);
        return [Lado(TipoFonte.Comida, a.ComidaNaTela, primeira, hoje), Lado(TipoFonte.Agua, a.Agua, primeira, hoje)];
    }

    private LadoDaResposta Lado(TipoFonte tipo, FonteDaFazenda? f, FonteDaFazenda? primeira, DateOnly hoje)
    {
        var doSuplemento = f?.Tipo == TipoFonte.Complemento;
        var rotulo = tipo == TipoFonte.Agua ? Textos.LadoAgua : doSuplemento ? Textos.LadoSuplemento : Textos.LadoComida;
        if (f is null)
            return new(tipo, rotulo, Textos.DestaqueFalta, tipo == TipoFonte.Comida ? Textos.DetalheFaltaComida : Textos.DetalheFaltaAgua, null,
                SituacaoDaResposta.Pendente);
        if (f.NaoAcaba) return new(tipo, rotulo, Textos.DestaqueNaoAcaba, Textos.DetalheNaoAcaba, null, SituacaoDaResposta.Folga);
        if (f.De is not { } de) return new(tipo, rotulo, Datas.Maiuscula(Textos.MaisDeUmAno), null, null, SituacaoDaResposta.Folga);
        var ate = f.Ate ?? de;
        // O ano vai uma vez só, no fim ("12 jan a 18 jan 2027"), e só quando não é o ano de hoje
        var (dDe, dAte) = (Math.Max(0, de.DayNumber - hoje.DayNumber), Math.Max(0, ate.DayNumber - hoje.DayNumber));
        var nota = ReferenceEquals(f, primeira) ? Preencher(Textos.AcabaPrimeiro, ("nome", f.Nome))
            : doSuplemento ? Preencher(Textos.NotaSuplemento, ("nome", f.Nome)) : null;
        var situacao = dDe < DiasUrgente ? SituacaoDaResposta.Urgente : dDe < DiasAtencao ? SituacaoDaResposta.Atencao : SituacaoDaResposta.Folga;
        if (dAte == 0) return new(tipo, rotulo, Textos.DestaqueJaAcabou, Textos.DetalheJaAcabou, nota, SituacaoDaResposta.Urgente);
        return dDe == dAte
            ? new(tipo, rotulo, Preencher(Textos.DestaqueUmDia, ("dias", dAte)), Preencher(Textos.DetalheUmDia, ("data", Datas.Curta(ate, hoje))), nota, situacao)
            : new(tipo, rotulo, Preencher(Textos.DestaqueDias, ("de", dDe), ("ate", dAte)),
                Preencher(Textos.DetalheDias, ("dataDe", Datas.Curta(de, de.Year == ate.Year ? ate : hoje)), ("dataAte", Datas.Curta(ate, hoje))), nota, situacao);
    }

    /// <summary>A comida ou a água que acaba em menos de <see cref="DiasAtencao"/> dias (pela data mais cedo).</summary>
    public IReadOnlyList<PontoDeAtencao> Pontos(AutonomiaDaFazenda a, DateOnly hoje)
    {
        var pontos = new List<PontoDeAtencao>();
        foreach (var (f, porQue) in new[] { (a.Comida, Textos.PorQueComida), (a.Agua, Textos.PorQueAgua) })
        {
            if (f?.De is not { } de || f.NaoAcaba) continue;
            var dias = de.DayNumber - hoje.DayNumber;
            if (dias >= DiasAtencao) continue;
            pontos.Add(new(RecursoAtencao.Autonomia, dias < DiasUrgente ? 4 : 3, Guid.Empty, f.Nome, Textos.CurtaRotulo,
                Preencher(Textos.Curta, ("faixa", Faixa(f, hoje))), porQue, Textos.Conferir, hoje, OrigemDado.Estimativa,
                MaisCerteza(a, f)));
        }
        return pontos;
    }
}
