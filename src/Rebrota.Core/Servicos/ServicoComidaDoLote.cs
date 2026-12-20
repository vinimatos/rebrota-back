using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

public enum TipoPerguntaComida
{
    /// <summary>"O que o lote come no cocho hoje?": o lote não tem nada lançado e o produtor não disse que está só no pasto.</summary>
    OQueCome,
    /// <summary>"Quando acabar, ele passa para outra comida?": o lote come uma coisa e outro lote come um suplemento que ele não come.</summary>
    Troca,
    /// <summary>"Já passou para...?": a troca combinada, quando a comida de agora acabou pela conta (ou depois de alguns dias).</summary>
    Acabou,
}

/// <summary>
/// Uma resposta de um toque. <paramref name="Resposta"/>: o que o app grava (<see cref="ServicoComidaDoLote.Respostas"/>).
/// <paramref name="SuplementoId"/>: o registro de outro lote copiado ("o mesmo do lote Bezerros").
/// </summary>
public sealed record OpcaoDaComida(string Resposta, string Texto, long? SuplementoId = null);

/// <param name="DepoisDe">Na troca, o registro que o lote come agora (a troca vale para quando ele acabar).</param>
/// <param name="TrocaId">Em "Já passou?", a troca combinada.</param>
public sealed record PerguntaDaComida(TipoPerguntaComida Tipo, Guid LoteId, string Lote, string Pergunta, string Ajuda,
    IReadOnlyList<OpcaoDaComida> Opcoes, long? DepoisDe = null, long? TrocaId = null);

/// <summary>
/// A comida do lote perguntada ao produtor, sem banco e sem tela. No lugar do "Lance o que o lote come no cocho", uma
/// pergunta de um toque que já traz o que a fazenda tem ("Proteico-energético, o mesmo do lote Bezerros", "Outra comida",
/// "Nada no cocho, só pasto"). O lote que come uma coisa enquanto outro come um suplemento ("os Garrotes comem um resto
/// de ração, ainda não começaram no proteico") ganha a troca combinada; quando a comida de agora acaba pela conta, ou
/// alguns dias depois quando o estoque não diz, o app pergunta se a troca aconteceu. A conta do suplemento mostra os dias
/// com o lote que vai começar a comer.
/// </summary>
public sealed class ServicoComidaDoLote(Frases frases)
{
    public ServicoComidaDoLote() : this(Frases.Padrao) { }

    /// <summary>Sem o estoque da comida de agora (o "resto" que ninguém lançou), "Já passou?" vem depois disso.</summary>
    public const int DiasParaPerguntarSemConta = 7;
    /// <summary>"Ainda não" adia "Já passou?" por isso.</summary>
    public const int DiasParaPerguntarDeNovo = 5;
    /// <summary>Quantas comidas de outros lotes a pergunta oferece, no máximo.</summary>
    public const int MaximoDeOpcoes = 3;

    /// <summary>As respostas que o app aceita.</summary>
    public static class Respostas
    {
        public const string Igual = "igual";
        public const string Outra = "outra";
        public const string SoPasto = "soPasto";
        public const string Trocar = "trocar";
        public const string NaoTrocar = "naoTrocar";
        public const string Acabou = "acabou";
        public const string AindaNao = "aindaNao";
    }

    private FrasesComidaDoLote Textos => frases.ComidaDoLote;

    /// <summary>
    /// O suplemento que mata a fome e que um lote pode passar a comer junto com outro (proteinado, proteico-energético,
    /// ração, milho...). Comida de volume não (silagem, palma: cada lote tem a sua conta), nem sal mineral e ureia pura.
    /// </summary>
    public static bool EhSuplementoDeCocho(ProdutoRacao produto) =>
        !ServicoAutonomia.EhVolume(produto.Tipo) && ServicoAutonomia.EhAlimento(produto);

    /// <summary>
    /// As perguntas da fazenda, uma por lote no máximo, na ordem dos lotes: primeiro "O que come?" (o lote sem nada),
    /// depois "Já passou?" (a troca que pela conta já devia ter acontecido), por último a troca para combinar.
    /// </summary>
    /// <param name="estoque">A conta do estoque de hoje: diz se a comida de agora já acabou.</param>
    public IReadOnlyList<PerguntaDaComida> Perguntas(IReadOnlyList<LoteParaAComida> lotes, IReadOnlyList<TrocaDeComida> trocas,
        IReadOnlyList<SituacaoEstoque> estoque, DateOnly hoje)
    {
        var lista = new List<PerguntaDaComida>();
        foreach (var lote in lotes)
        {
            var come = lote.Come.Where(s => s.EmUso && s.Desde <= hoje).ToList();
            var outros = lotes.Where(l => l.Id != lote.Id).ToList();
            var dosOutros = Ofertas(outros, come, hoje);
            if (come.Count == 0)
            {
                if (!lote.SoPasto) lista.Add(OQueCome(lote, dosOutros));
                continue;
            }
            if (AcabouATroca(lote, come, trocas, estoque, hoje) is { } acabou)
            {
                lista.Add(acabou);
                continue;
            }
            if (Troca(lote, come, trocas, dosOutros) is { } troca) lista.Add(troca);
        }
        return lista;
    }

    /// <summary>
    /// As comidas de cocho que outros lotes comem hoje e este não, uma por produto (a primeira lançada), com os lotes que
    /// comem: o que a pergunta oferece de um toque.
    /// </summary>
    private static List<(Suplemento Registro, ProdutoRacao Produto, List<string> Lotes)> Ofertas(IReadOnlyList<LoteParaAComida> outros,
        IReadOnlyList<Suplemento> come, DateOnly hoje)
    {
        var jaCome = come.Select(s => new ProdutoRacao(s.Tipo, s.Nome).Chave).ToHashSet();
        return [.. outros
            .SelectMany(l => l.Come.Where(s => s.EmUso && s.Desde <= hoje).Select(s => (Lote: l, Registro: s, Produto: new ProdutoRacao(s.Tipo, s.Nome))))
            .Where(x => EhSuplementoDeCocho(x.Produto) && !jaCome.Contains(x.Produto.Chave))
            .GroupBy(x => x.Produto.Chave)
            .Select(g => (g.OrderBy(x => x.Registro.Desde).ThenBy(x => x.Registro.Id).First().Registro, g.First().Produto,
                g.Select(x => x.Lote.Nome).Distinct().ToList()))
            .OrderBy(x => x.Item1.Desde).ThenBy(x => x.Item1.Id)
            .Take(MaximoDeOpcoes)];
    }

    private PerguntaDaComida OQueCome(LoteParaAComida lote, IEnumerable<(Suplemento Registro, ProdutoRacao Produto, List<string> Lotes)> ofertas)
    {
        var opcoes = ofertas.Select(o => new OpcaoDaComida(Respostas.Igual,
                Preencher(o.Lotes.Count == 1 ? Textos.IgualUm : Textos.IgualVarios, ("produto", Datas.Maiuscula(o.Registro.NomeNaTela)),
                    ("lotes", Lista(o.Lotes))), o.Registro.Id))
            .Append(new OpcaoDaComida(Respostas.Outra, Textos.Outra))
            .Append(new OpcaoDaComida(Respostas.SoPasto, Textos.SoPasto));
        return new(TipoPerguntaComida.OQueCome, lote.Id, lote.Nome, Preencher(Textos.Pergunta, ("lote", lote.Nome)), Textos.Ajuda, [.. opcoes]);
    }

    /// <summary>Proteinado e proteico-energético: o suplemento da seca que um lote passa a comer junto com outro.</summary>
    public static bool EhProteinado(TipoSuplemento tipo) => tipo is TipoSuplemento.Proteinado or TipoSuplemento.ProteicoEnergetico;

    /// <summary>
    /// "Quando acabar, ele passa para outra comida?": o lote come uma comida de cocho (o resto de ração) sem troca
    /// respondida, não come proteinado, e outros lotes comem um proteinado que ele não come. O lote que já está no
    /// proteinado não é perguntado se passa para a ração dos outros; comida de volume não puxa a pergunta (o lote na
    /// silagem fica nela).
    /// </summary>
    private PerguntaDaComida? Troca(LoteParaAComida lote, IReadOnlyList<Suplemento> come, IReadOnlyList<TrocaDeComida> trocas,
        IReadOnlyList<(Suplemento Registro, ProdutoRacao Produto, List<string> Lotes)> todas)
    {
        var ofertas = todas.Where(o => EhProteinado(o.Produto.Tipo)).ToList();
        if (ofertas.Count == 0 || come.Any(s => EhProteinado(s.Tipo))) return null;
        var respondidas = trocas.Where(t => t.LoteId == lote.Id).Select(t => t.DepoisDe).ToHashSet();
        if (come.FirstOrDefault(s => EhSuplementoDeCocho(new ProdutoRacao(s.Tipo, s.Nome)) && !respondidas.Contains(s.Id)) is not { } agora)
            return null;
        // Já tem uma troca combinada esperando acontecer: não pergunta outra
        if (trocas.Any(t => t.LoteId == lote.Id && t.Pendente)) return null;
        var comida = agora.NomeNaTela;
        var opcoes = ofertas.Select(o => new OpcaoDaComida(Respostas.Trocar,
                Preencher(o.Lotes.Count == 1 ? Textos.TrocaSimUm : Textos.TrocaSimVarios, ("produto", o.Registro.NomeNaTela), ("lotes", Lista(o.Lotes))),
                o.Registro.Id))
            .Append(new OpcaoDaComida(Respostas.NaoTrocar, Preencher(Textos.TrocaNao, ("comida", comida))));
        return new(TipoPerguntaComida.Troca, lote.Id, lote.Nome, Preencher(Textos.TrocaPergunta, ("lote", lote.Nome), ("comida", comida)),
            Textos.TrocaAjuda, [.. opcoes], DepoisDe: agora.Id);
    }

    /// <summary>
    /// "Já passou de ração para proteico?": a troca combinada e não feita, quando a comida de agora foi encerrada, quando
    /// o estoque dela acabou pela conta ou, sem o estoque dela, a partir de <see cref="TrocaDeComida.PerguntarAPartir"/>.
    /// O lote que já come o produto novo (lançado pelo "O que ele come") não precisa da pergunta.
    /// </summary>
    private PerguntaDaComida? AcabouATroca(LoteParaAComida lote, IReadOnlyList<Suplemento> come, IReadOnlyList<TrocaDeComida> trocas,
        IReadOnlyList<SituacaoEstoque> estoque, DateOnly hoje)
    {
        foreach (var t in trocas.Where(t => t.LoteId == lote.Id && t.Pendente && hoje >= t.PerguntarAPartir))
        {
            if (come.Any(s => new ProdutoRacao(s.Tipo, s.Nome).Chave == t.Produto!.Chave)) continue;
            var agora = come.FirstOrDefault(s => s.Id == t.DepoisDe);
            var antes = agora ?? lote.Come.FirstOrDefault(s => s.Id == t.DepoisDe);
            if (antes is null) continue;
            var situacao = estoque.FirstOrDefault(s => s.Produto.Chave == new ProdutoRacao(antes.Tipo, antes.Nome).Chave);
            var acabouPelaConta = situacao is { } s && (s.Nivel == NivelEstoque.Acabou || s.Ate is { } fim && fim <= hoje);
            if (agora is not null && situacao is not null && !acabouPelaConta) continue;
            var comida = antes.NomeNaTela;
            return new(TipoPerguntaComida.Acabou, lote.Id, lote.Nome,
                Preencher(Textos.AcabouPergunta, ("lote", lote.Nome), ("comida", comida), ("produto", t.NomeNaTela)),
                acabouPelaConta ? Preencher(Textos.AcabouAjudaConta, ("comida", comida)) : Textos.AcabouAjudaDias,
                [new OpcaoDaComida(Respostas.Acabou, Textos.AcabouSim), new OpcaoDaComida(Respostas.AindaNao, Textos.AcabouAindaNao)],
                DepoisDe: t.DepoisDe, TrocaId: t.Id);
        }
        return null;
    }

    /// <summary>
    /// Quando perguntar "Já passou?" pela primeira vez: com o estoque da comida de agora na conta, a partir de hoje (a
    /// pergunta espera a conta dizer que acabou); sem ele, daqui a <see cref="DiasParaPerguntarSemConta"/> dias.
    /// </summary>
    public static DateOnly PrimeiraPergunta(Suplemento agora, IReadOnlyList<SituacaoEstoque> estoque, DateOnly hoje) =>
        estoque.Any(s => s.Produto.Chave == new ProdutoRacao(agora.Tipo, agora.Nome).Chave && s.ConsumoKgDia > 0)
            ? hoje
            : hoje.AddDays(DiasParaPerguntarSemConta);

    /// <summary>
    /// Os dias de cada suplemento com os lotes que combinaram passar para ele. Cada lote começa quando a comida de agora
    /// dele acaba pela conta (ou hoje, sem a conta dela, ou se ela já foi encerrada); a conta junta os lotes de um mesmo
    /// produto e usa o começo mais cedo. A mesma conta do estoque: o saldo dividido pelo consumo de cada dia, com o
    /// <paramref name="fatorDeConsumo"/> do ganho de peso como na linha do suplemento. Só o suplemento com estoque e
    /// consumo entra; o lote que entraria depois que ele já acabou não muda nada.
    /// </summary>
    /// <param name="lotes">Os lotes ativos: nome e animais de hoje.</param>
    public static IReadOnlyList<ProjecaoDaTroca> Projecoes(IReadOnlyList<SituacaoEstoque> estoque, IReadOnlyList<ConsumoRacao> consumos,
        IReadOnlyList<TrocaDeComida> trocas, IReadOnlyDictionary<Guid, (string Nome, int Quantidade)> lotes, DateOnly hoje,
        Func<int, double> fatorDeConsumo)
    {
        var lista = new List<ProjecaoDaTroca>();
        foreach (var grupo in trocas.Where(t => t.Pendente && lotes.ContainsKey(t.LoteId)).GroupBy(t => t.Produto!.Chave))
        {
            if (estoque.FirstOrDefault(s => s.Produto.Chave == grupo.Key) is not { ConsumoKgDia: > 0, SaldoKg: > 0, Ate: not null } s) continue;
            var comemHoje = consumos.Where(c => c.Produto.Chave == grupo.Key && c.Ate is null && c.Desde <= hoje && c.LoteId is { } l && lotes.ContainsKey(l))
                .Select(c => c.LoteId!.Value).ToHashSet();
            // O lote que já come o produto (lançou pelo "O que ele come") já está na conta
            var entram = grupo.Where(t => !comemHoje.Contains(t.LoteId)).ToList();
            if (entram.Count == 0) continue;
            var extra = entram.Sum(t => t.KgDiaPorAnimal!.Value * lotes[t.LoteId].Quantidade);
            var comeco = entram.Select(t => Comeco(t, estoque, consumos, hoje)).Min();
            var aPartir = Math.Max(0, comeco.DayNumber - hoje.DayNumber);
            var porDia = s.ConsumoKgDia;
            if (porDia * aPartir >= s.SaldoKg) continue;
            var diasAteAcabar = aPartir + (int)Math.Floor((s.SaldoKg - porDia * aPartir) / (porDia + extra));
            var ate = hoje.AddDays(diasAteAcabar);
            var dias = (int)Math.Floor(diasAteAcabar / Math.Max(1, fatorDeConsumo(diasAteAcabar)));
            var antes = entram.Select(t => consumos.FirstOrDefault(c => c.SuplementoId == t.DepoisDe)?.Produto.NomeNaTela)
                .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            lista.Add(new(s.Produto.NomeNaTela, [.. comemHoje.Select(l => lotes[l].Nome).Order(StringComparer.CurrentCulture)],
                [.. entram.Select(t => lotes[t.LoteId].Nome).Distinct()], dias, ate, antes));
        }
        return lista;
    }

    /// <summary>Quando o lote começa a comer o produto novo: quando a comida de agora acaba pela conta, ou hoje.</summary>
    private static DateOnly Comeco(TrocaDeComida t, IReadOnlyList<SituacaoEstoque> estoque, IReadOnlyList<ConsumoRacao> consumos, DateOnly hoje)
    {
        var agora = consumos.FirstOrDefault(c => c.SuplementoId == t.DepoisDe && c.Ate is null);
        if (agora is null) return hoje;
        return estoque.FirstOrDefault(s => s.Produto.Chave == agora.Produto.Chave) is { Ate: { } fim } && fim > hoje ? fim : hoje;
    }

    /// <summary>"Só com o lote Bezerros. Com o lote Garrotes comendo também: cerca de 22 dias, até 11 jan." (a tela da seca).</summary>
    /// <param name="linha">O nome da linha em que a frase aparece: na da comida que o lote deixa, a frase diz para onde ele vai.</param>
    public string Frase(ProjecaoDaTroca p, DateOnly hoje, string? linha = null)
    {
        if (linha is not null && p.Deixam(linha))
            return Preencher(p.Lotes.Count == 1 ? Textos.DepoisUm : Textos.DepoisVarios, ("lotes", Lista(p.Lotes)),
                ("produto", p.Produto.ToLowerInvariant()), ("dias", p.Dias), ("data", Datas.Curta(p.Ate, hoje)));
        var so = p.ComemHoje.Count == 0 ? ""
            : Preencher(p.ComemHoje.Count == 1 ? Textos.SoComUm : Textos.SoComVarios, ("lotes", Lista(p.ComemHoje))) + " ";
        return so + Preencher(p.Lotes.Count == 1 ? Textos.ComTrocaUm : Textos.ComTrocaVarios, ("lotes", Lista(p.Lotes)), ("dias", p.Dias),
            ("data", Datas.Curta(p.Ate, hoje)));
    }

    /// <summary>"com o lote Garrotes também, cerca de 22 dias" (o cartão do Início).</summary>
    public string FraseCurta(ProjecaoDaTroca p, string? linha = null) =>
        linha is not null && p.Deixam(linha)
            ? Preencher(p.Lotes.Count == 1 ? Textos.DepoisUmCurta : Textos.DepoisVariosCurta, ("lotes", Lista(p.Lotes)),
                ("produto", p.Produto.ToLowerInvariant()), ("dias", p.Dias))
            : Preencher(p.Lotes.Count == 1 ? Textos.ComTrocaUmCurta : Textos.ComTrocaVariosCurta, ("lotes", Lista(p.Lotes)), ("dias", p.Dias));

    /// <summary>"Bezerros", "Bezerros e Garrotes", "Bezerros, Garrotes e Vacas".</summary>
    internal static string Lista(IReadOnlyList<string> nomes) =>
        nomes.Count <= 1 ? string.Concat(nomes) : $"{string.Join(", ", nomes.Take(nomes.Count - 1))} e {nomes[^1]}";
}
