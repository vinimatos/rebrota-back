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

    /// <summary>
    /// O suplemento que mata a fome do gado (proteinado, proteico-energético, ração, milho...). Sal mineral e ureia pura
    /// não: vão em gramas por cabeça e não seguram o gado, então não viram "dias de comida" na tela.
    /// </summary>
    public static bool EhAlimento(ProdutoRacao produto) =>
        produto.Tipo != TipoSuplemento.SalMineral && !(produto.Tipo == TipoSuplemento.Outro && Insumos.EUreia(produto.Nome));

    /// <summary>A fonte que, pela conta, já acabou (o fim é hoje ou antes).</summary>
    public static bool JaAcabou(FonteDaFazenda f, DateOnly hoje) => !f.NaoAcaba && (f.Ate ?? f.De) is { } fim && fim <= hoje;

    /// <param name="fatorDeConsumo">Quanto o rebanho come e bebe daqui a tantos dias, em relação a hoje (1 = igual), pelo ganho de peso.</param>
    /// <param name="consumoAguaLitros">Litros por dia que os lotes bebem no dia (nulo: com o peso de hoje), a mesma conta das represas.</param>
    /// <param name="lotesSemComida">Lotes ativos sem nada lançado do que comem no cocho (nem comida de volume, nem suplemento).</param>
    /// <param name="lotesSemAgua">Lotes ativos sem fonte de água marcada.</param>
    /// <param name="reservaDe">Para a fonte (represa ou estrutura): a frase "quando acabar, vão para..." quando todos os lotes dela têm
    /// reserva; nulo quando algum lote não tem para onde ir.</param>
    /// <param name="faltaEstoque">O que os lotes comem e o estoque não tem (<see cref="FaltaEstoque"/>): vai no que falta, junto da comida.</param>
    public AutonomiaDaFazenda Calcular(Guid fazendaId, IReadOnlyList<SituacaoEstoque> estoque, IReadOnlyList<SituacaoRepresa> represas,
        IReadOnlyList<FonteDeAgua> fontes, IReadOnlyList<string> lotesSemComida, IReadOnlyList<string> lotesSemAgua,
        Func<int, double> fatorDeConsumo, Func<IEnumerable<LoteBebendo>, DateOnly?, double> consumoAguaLitros, DateOnly hoje,
        Func<Guid?, long?, string?>? reservaDe = null, IReadOnlyList<string>? faltaEstoque = null)
    {
        var lista = new List<FonteDaFazenda>();
        // Sal mineral e ureia pura: entram no balanço, mas não viram os dias de comida da tela
        var naoAlimento = new HashSet<FonteDaFazenda>(ReferenceEqualityComparer.Instance);
        // O que, pela conta, já acabou (o consumo passou do estoque): só aparece no lugar da resposta quando não há outra
        // comida nem suplemento com dias; o que falta diz para contar ou lançar a compra
        var acabados = new HashSet<FonteDaFazenda>(ReferenceEqualityComparer.Instance);
        foreach (var s in estoque.Where(s => s.ConsumoKgDia > 0))
        {
            var volume = EhVolume(s.Produto.Tipo);
            var acabou = s.Nivel == NivelEstoque.Acabou || s.Ate is null;
            DateOnly? de = acabou ? hoje : null;
            if (!acabou && s.Ate is { } ate)
            {
                var dias = Math.Max(0, ate.DayNumber - hoje.DayNumber);
                de = hoje.AddDays((int)Math.Floor(dias / Math.Max(1, fatorDeConsumo(dias))));
            }
            var linha = new FonteDaFazenda(volume ? TipoFonte.Comida : TipoFonte.Complemento, s.Produto.NomeNaTela, OrigemDado.Estimativa,
                Numeros.Kg(Math.Max(0, s.SaldoKg)), Preencher(Textos.PorDia, ("quanto", Numeros.Kg(s.ConsumoKgDia))), de, acabou ? hoje : s.Ate, false,
                null, null, $"/fazenda/{fazendaId}/estoque");
            lista.Add(linha);
            if (!volume && !EhAlimento(s.Produto)) naoAlimento.Add(linha);
            if (acabou) acabados.Add(linha);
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
            lista.Where(f => f.Tipo == tipo && !f.ComReserva && f.SemDado is null && f.De is not null && !acabados.Contains(f)).MinBy(f => f.De)
            ?? lista.FirstOrDefault(f => f.Tipo == tipo && !f.ComReserva && f.SemDado is null && (f.NaoAcaba || f.Nota is not null) && !acabados.Contains(f));
        var comidaComDias = Primeira(TipoFonte.Comida);
        // Gado no pasto com suplemento: o que acaba primeiro aparece no lugar de "falta lançar" (só na tela). Sal mineral e
        // ureia pura não contam: sem outro suplemento, o gado está só no pasto
        var suplementoComDias = comidaComDias is null
            ? lista.Where(f => f.Tipo == TipoFonte.Complemento && !naoAlimento.Contains(f) && f.De is not null && !acabados.Contains(f)).MinBy(f => f.De)
            : null;
        // Sem nada com dias, o que já acabou fica no lugar de "falta lançar": primeiro a comida de volume, depois o suplemento
        var comida = comidaComDias ?? (suplementoComDias is null ? lista.FirstOrDefault(f => f.Tipo == TipoFonte.Comida && acabados.Contains(f)) : null);
        var suplemento = suplementoComDias ?? (comida is null
            ? lista.FirstOrDefault(f => f.Tipo == TipoFonte.Complemento && !naoAlimento.Contains(f) && acabados.Contains(f))
            : null);
        var noPastoCom = comida is null && suplemento is null ? lista.FirstOrDefault(naoAlimento.Contains) : null;
        var agua = Primeira(TipoFonte.Agua);
        var complementos = comida?.De is { } deComida
            ? lista.Where(f => f.Tipo == TipoFonte.Complemento && f.De is { } d && d < deComida).OrderBy(f => f.De).ToList()
            : [];

        var falta = new List<string>();
        falta.AddRange(lotesSemComida.Select(l => Preencher(Textos.FaltaComida, ("lote", l))));
        falta.AddRange(faltaEstoque ?? []);
        falta.AddRange(lotesSemAgua.Select(l => Preencher(Textos.FaltaAgua, ("lote", l))));
        falta.AddRange(lista.Where(f => f.SemDado is not null).Select(f => $"{f.Nome}: {f.SemDado}"));
        falta.AddRange(lista.Where(acabados.Contains).Select(f => $"{f.Nome}: {Textos.SemContagem}"));
        return new(comida, agua, [.. lista.OrderBy(f => f.Tipo == TipoFonte.Agua ? 1 : 0).ThenBy(f => f.De ?? DateOnly.MaxValue)], complementos, falta,
            suplemento, noPastoCom);
    }

    /// <summary>
    /// O que lançar quando os lotes comem um produto que o estoque não tem: a compra ou a contagem; com um produto de nome
    /// parecido no estoque ("Boi Forte" e "proteico-energético"), pergunta se é o mesmo, porque a conta junta pelo nome.
    /// </summary>
    public string FaltaEstoque(ProdutoRacao produto, IReadOnlyList<string> lotes, IReadOnlyList<ProdutoRacao> parecidos)
    {
        var quem = Preencher(lotes.Count == 1 ? Textos.QuemComeUm : Textos.QuemComeVarios, ("lotes", Lista(lotes)));
        return parecidos.Count == 0
            ? Preencher(Textos.FaltaEstoque, ("produto", produto.NomeNaTela), ("quem", quem))
            : Preencher(Textos.FaltaEstoqueParecido, ("produto", produto.NomeNaTela), ("quem", quem), ("nomes", Lista([.. parecidos.Select(p => p.NomeNaTela)], "ou")));
    }

    /// <summary>"Bezerros", "Bezerros e Garrotes", "Bezerros, Garrotes e Vacas".</summary>
    private static string Lista(IReadOnlyList<string> nomes, string e = "e") =>
        nomes.Count <= 1 ? string.Concat(nomes) : $"{string.Join(", ", nomes.Take(nomes.Count - 1))} {e} {nomes[^1]}";

    /// <summary>
    /// As linhas da comida guardada que nenhum lote come ainda, para a tela da seca: quanto tem, quanto é do campo e os dias
    /// que daria ao rebanho no pasto se ele comesse só ela (ou o que falta para estimar).
    /// </summary>
    public IReadOnlyList<string> LinhasGuardadas(AutonomiaDaFazenda a) =>
        [.. (a.Guardadas ?? []).Select(g => Juntar(
            Preencher(g.Dias is > 0 ? Textos.GuardadaLinha : Textos.GuardadaLinhaSemDias, ("nome", g.Nome), ("kg", Numeros.Kg(Math.Round(g.Kg))),
                ("dias", g.Dias ?? 0)),
            g.NoCampoKg > 0 ? Preencher(Textos.GuardadaNoCampo, ("kg", Numeros.Kg(Math.Round(g.NoCampoKg)))) : null,
            g.SemPeso ? Textos.GuardadaSemPeso : null,
            // Os dias são da quantidade de comida, como na lotação: a palma sozinha não é dieta
            g.Dias is > 0 && g.Tipo == TipoSuplemento.Palma ? frases.Lotacao.AvisoPalma : null)!)];

    /// <summary>"Com o lote Garrotes também, cerca de 22 dias" (o cartão do Início). Nulo sem troca combinada para essa comida.</summary>
    public string? TrocaCurta(AutonomiaDaFazenda a, FonteDaFazenda f) =>
        a.TrocaDe(f) is { } troca ? Datas.Maiuscula(new ServicoComidaDoLote(frases).FraseCurta(troca, f.Nome)) : null;

    /// <summary>"Guardada, sem lote comendo: Silagem (30.000 kg, cerca de 45 dias)." Nulo sem comida guardada.</summary>
    public string? GuardadaCurta(AutonomiaDaFazenda a) =>
        a.Guardadas is { Count: > 0 } guardadas
            ? Preencher(Textos.Guardada, ("lista", Lista([.. guardadas.Select(g => Preencher(g.Dias is > 0 ? Textos.GuardadaItem : Textos.GuardadaItemSemDias,
                ("nome", g.Nome), ("kg", Numeros.Kg(Math.Round(g.Kg))), ("dias", g.Dias ?? 0)))])))
            : null;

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
        var comida = a.Comida is { } c
                ? JaAcabou(c, hoje) ? Preencher(Textos.ComidaAcabou, ("nome", c.Nome)) : Preencher(Textos.Comida, ("faixa", Faixa(c, hoje)))
            : a.Suplemento is { } s
                ? JaAcabou(s, hoje) ? Preencher(Textos.SuplementoAcabou, ("nome", s.Nome)) : Preencher(Textos.Suplemento, ("nome", s.Nome), ("faixa", Faixa(s, hoje)))
            : a.DiasGuardada is { } dias ? Preencher(Textos.GuardadaSo, ("dias", dias))
            : a.NoPastoCom is { } sal ? Preencher(Textos.SoPasto, ("nome", sal.Nome.ToLowerInvariant()))
            : Textos.ComidaSemDado;
        // A comida guardada que nenhum lote come ainda vem junto, menos quando ela já é a frase
        if (a.ComidaNaTela is not null || a.DiasGuardada is null) comida = Juntar(comida, GuardadaCurta(a))!;
        var agua = a.Agua is { } g
            ? JaAcabou(g, hoje) ? Preencher(Textos.AguaAcabou, ("nome", g.Nome)) : Preencher(Textos.Agua, ("faixa", Faixa(g, hoje)))
            : Textos.AguaSemDado;
        var primeira = new[] { a.ComidaNaTela, a.Agua }.Where(f => f?.De is not null && !f.NaoAcaba).MinBy(f => f!.De);
        // O que já acabou já diz isso na frase dele
        return (comida, agua, primeira is null || JaAcabou(primeira, hoje) ? null : Preencher(Textos.Primeiro, ("nome", primeira.Nome)));
    }

    /// <summary>
    /// A resposta curta da tela, um lado para a comida e outro para a água: o número de dias em destaque, as datas embaixo
    /// e "acaba primeiro" no lado que acaba antes. Sem dado, "Falta lançar" e o que lançar. Sem comida de volume, o lado da
    /// comida mostra o suplemento ("Suplemento", com o gado no pasto). As frases inteiras do cartão
    /// (<see cref="FrasesDoCartao"/>) continuam no Início.
    /// </summary>
    /// <param name="outroAcabaEm">
    /// Quando outro quadro ao lado (o do Pasto, no Início) acaba antes dos dois: nenhum dos dois diz "acaba primeiro".
    /// </param>
    public IReadOnlyList<LadoDaResposta> Resposta(AutonomiaDaFazenda a, DateOnly hoje, DateOnly? outroAcabaEm = null)
    {
        var primeira = new[] { a.ComidaNaTela, a.Agua }.Where(f => f?.De is not null && !f.NaoAcaba).MinBy(f => f!.De);
        if (primeira?.De is { } de && outroAcabaEm is { } outro && outro < de) primeira = null;
        var comida = a.ComidaNaTela is null && a.DiasGuardada is { } dias ? LadoGuardada(a, dias)
            : SoPasto(a) is { } sal
                ? new(ParteDaResposta.Comida, Textos.LadoSoPasto, Textos.DestaqueSoPasto, Preencher(Textos.DetalheSoPasto, ("nome", sal.Nome.ToLowerInvariant())),
                    Textos.NotaSoPasto, SituacaoDaResposta.Pendente)
            : Lado(ParteDaResposta.Comida, a.ComidaNaTela, primeira, hoje);
        // O lote que combinou passar para este suplemento: os dias com ele comendo também
        if (a.ComidaNaTela is { } naTela && a.TrocaDe(naTela) is { } troca)
            comida = comida with { Troca = new ServicoComidaDoLote(frases).Frase(troca, hoje, naTela.Nome) };
        return [comida, Lado(ParteDaResposta.Agua, a.Agua, primeira, hoje)];
    }

    /// <summary>O gado só no pasto (com sal mineral ou ureia, sem comida nem suplemento, sem comida guardada): o sal que ele come.</summary>
    private static FonteDaFazenda? SoPasto(AutonomiaDaFazenda a) => a.ComidaNaTela is null && a.DiasGuardada is null ? a.NoPastoCom : null;

    /// <summary>Medida do capim mais velha que isso: o quadro do Pasto pede para medir de novo (o capim muda na seca).</summary>
    public const int DiasMedidaRecente = 30;

    /// <summary>
    /// A resposta do Início, com o quadro do Pasto entre a comida e a água (<see cref="LadoDoPasto"/>). O "acaba primeiro"
    /// só fica na comida ou na água quando o capim não acaba antes; com o quadro do Pasto, o gado só no pasto não repete
    /// "Meça o capim" no lado da comida. Sem o quadro do Pasto, a mesma resposta da tela da seca.
    /// </summary>
    public IReadOnlyList<LadoDaResposta> RespostaComPasto(AutonomiaDaFazenda a, AjusteDeLotacao? lotacao, DateOnly hoje)
    {
        if (LadoDoPasto(lotacao, hoje) is not { } pasto) return Resposta(a, hoje);
        var lados = Resposta(a, hoje, lotacao?.AcabaOPasto?.De);
        var comida = SoPasto(a) is null ? lados[0] : lados[0] with { Nota = null };
        return [comida, pasto, lados[1]];
    }

    /// <summary>
    /// O quadro do Pasto: até quando o capim dos pastos dá para o rebanho, sem chuva, pela conta da lotação (o capim medido,
    /// ou pelo satélite com os cortes da fazenda, vezes as tarefas e o fator de uso, dividido pelo que o rebanho no pasto
    /// come por dia), em faixa como os outros quadros. Sem capim medido, "Falta medir"; sem o peso dos lotes, "Falta lançar"
    /// o peso. A nota diz o que deixa a conta fraca: pasto sem medida que ficou de fora, ou a medida velha. Nulo sem a conta
    /// ou sem gado no pasto (todo no curral).
    /// </summary>
    public LadoDaResposta? LadoDoPasto(AjusteDeLotacao? a, DateOnly hoje)
    {
        if (a is null) return null;
        var faltaPeso = new LadoDaResposta(ParteDaResposta.Pasto, Textos.LadoPasto, Textos.DestaqueFalta, Textos.DetalheFaltaPeso, null,
            SituacaoDaResposta.Pendente);
        if (a.Cabecas == 0) return a.LotesSemPeso.Count > 0 ? faltaPeso : null;
        if (a.PastosMedidos.Count == 0)
            return new(ParteDaResposta.Pasto, Textos.LadoPasto, Textos.DestaqueFaltaMedir, Textos.DetalheFaltaMedir, null, SituacaoDaResposta.Pendente);
        if (a.DiasDePasto is not { } dias || a.AcabaOPasto is not { } datas) return faltaPeso;
        var semMedida = a.PastosSemMedida.Count;
        var maisVelha = a.PastosMedidos.Select(p => p.MedidoEm).OfType<DateOnly>().DefaultIfEmpty(hoje).Min();
        var nota = semMedida == 1 ? Textos.NotaSemMedidaUm
            : semMedida > 1 ? Preencher(Textos.NotaSemMedidaVarios, ("n", semMedida))
            : hoje.DayNumber - maisVelha.DayNumber > DiasMedidaRecente ? Preencher(Textos.NotaMedidaVelha, ("data", Datas.Curta(maisVelha, hoje)))
            : null;
        var (dDe, dAte) = ((int)dias.De, (int)dias.Ate);
        var situacao = dDe < DiasUrgente ? SituacaoDaResposta.Urgente : dDe < DiasAtencao ? SituacaoDaResposta.Atencao : SituacaoDaResposta.Folga;
        return dDe == dAte
            ? new(ParteDaResposta.Pasto, Textos.LadoPasto, Preencher(Textos.DestaqueUmDia, ("dias", dAte)),
                Preencher(Textos.DetalheUmDia, ("data", Datas.Curta(datas.Ate, hoje))), nota, situacao)
            : new(ParteDaResposta.Pasto, Textos.LadoPasto, Preencher(Textos.DestaqueDias, ("de", dDe), ("ate", dAte)),
                Preencher(Textos.DetalheDias, ("dataDe", Datas.Curta(datas.De, datas.De.Year == datas.Ate.Year ? datas.Ate : hoje)),
                    ("dataAte", Datas.Curta(datas.Ate, hoje))), nota, situacao);
    }

    /// <summary>Sem comida sendo comida, o lado da comida mostra a guardada: os dias se o rebanho no pasto comer só ela.</summary>
    private LadoDaResposta LadoGuardada(AutonomiaDaFazenda a, int dias) =>
        new(ParteDaResposta.Comida, Textos.LadoComida, Preencher(Textos.DestaqueGuardada, ("dias", dias)), Textos.DetalheGuardada, Textos.NotaGuardada,
            dias < DiasUrgente ? SituacaoDaResposta.Urgente : dias < DiasAtencao ? SituacaoDaResposta.Atencao : SituacaoDaResposta.Folga);

    private LadoDaResposta Lado(ParteDaResposta tipo, FonteDaFazenda? f, FonteDaFazenda? primeira, DateOnly hoje)
    {
        var doSuplemento = f?.Tipo == TipoFonte.Complemento;
        var rotulo = tipo == ParteDaResposta.Agua ? Textos.LadoAgua : doSuplemento ? Textos.LadoSuplemento : Textos.LadoComida;
        if (f is null)
            return new(tipo, rotulo, Textos.DestaqueFalta, tipo == ParteDaResposta.Comida ? Textos.DetalheFaltaComida : Textos.DetalheFaltaAgua, null,
                SituacaoDaResposta.Pendente);
        if (f.NaoAcaba) return new(tipo, rotulo, Textos.DestaqueNaoAcaba, Textos.DetalheNaoAcaba, null, SituacaoDaResposta.Folga);
        if (f.De is not { } de) return new(tipo, rotulo, Datas.Maiuscula(Textos.MaisDeUmAno), null, null, SituacaoDaResposta.Folga);
        var ate = f.Ate ?? de;
        // O ano vai uma vez só, no fim ("12 jan a 18 jan 2027"), e só quando não é o ano de hoje
        var (dDe, dAte) = (Math.Max(0, de.DayNumber - hoje.DayNumber), Math.Max(0, ate.DayNumber - hoje.DayNumber));
        var nota = ReferenceEquals(f, primeira) ? Preencher(Textos.AcabaPrimeiro, ("nome", f.Nome))
            : doSuplemento ? Preencher(Textos.NotaSuplemento, ("nome", f.Nome)) : null;
        var situacao = dDe < DiasUrgente ? SituacaoDaResposta.Urgente : dDe < DiasAtencao ? SituacaoDaResposta.Atencao : SituacaoDaResposta.Folga;
        if (dAte == 0)
            return new(tipo, rotulo, Textos.DestaqueJaAcabou, Textos.DetalheJaAcabou, tipo == ParteDaResposta.Comida ? Textos.NotaJaAcabou : nota,
                SituacaoDaResposta.Urgente);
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
            // A comida que já acabou pela conta tem o ponto do estoque ("conte o que tem"): não repete
            var acabou = JaAcabou(f, hoje);
            if (acabou && f.Tipo == TipoFonte.Comida) continue;
            pontos.Add(new(RecursoAtencao.Autonomia, dias < DiasUrgente ? 4 : 3, Guid.Empty, f.Nome, Textos.CurtaRotulo,
                acabou ? Textos.CurtaAcabou : Preencher(Textos.Curta, ("faixa", Faixa(f, hoje))), porQue, Textos.Conferir, hoje, OrigemDado.Estimativa,
                MaisCerteza(a, f)));
        }
        return pontos;
    }
}
