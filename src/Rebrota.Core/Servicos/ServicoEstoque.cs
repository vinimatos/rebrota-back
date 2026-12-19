using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Estoque de ração, sem banco e sem tela. O estoque de hoje é conta: a última contagem do produtor (ou zero) mais
/// as compras depois dela, menos o que os lotes comem pelo "O que ele come" (kg por animal × os animais de cada dia × dias) e as
/// saídas avulsas (perda, empréstimo). Compras, contagens e saídas excluídas não entram (o repositório já as deixa de fora).
/// Por isso a tela diz "deve ter" e pede para contar de vez em quando. Até quando dá: o que sobra ÷ o consumo de hoje.
/// </summary>
public sealed class ServicoEstoque(Frases frases)
{
    /// <summary>Menos que isso de dias: "acabando" (vai para "O que merece sua atenção?").</summary>
    public const int DiasAcabando = 15;
    public const int DiasAtencao = 30;
    public const int TamanhoMaximoNome = 60;

    private FrasesEstoque Textos => frases.Estoque;

    /// <summary>Um item por produto comprado ou contado, do que acaba primeiro para o que dura mais.</summary>
    public IReadOnlyList<SituacaoEstoque> Calcular(IReadOnlyList<CompraRacao> compras, IReadOnlyList<ContagemRacao> contagens,
        IReadOnlyList<ConsumoRacao> consumos, DateOnly hoje, IReadOnlyList<SaidaRacao>? saidas = null, IReadOnlyList<MinimoRacao>? minimos = null)
    {
        saidas ??= [];
        minimos ??= [];
        var produtos = compras.Select(c => c.Produto).Concat(contagens.Select(c => c.Produto))
            .GroupBy(p => p.Chave).Select(g => g.Last()).ToList();
        var lista = new List<SituacaoEstoque>();
        foreach (var produto in produtos)
        {
            var chave = produto.Chave;
            var suasCompras = compras.Where(c => c.Produto.Chave == chave && c.Data <= hoje).OrderBy(c => c.Data).ThenBy(c => c.Id).ToList();
            var contagem = contagens.Where(c => c.Produto.Chave == chave && c.Data <= hoje).OrderBy(c => c.Data).ThenBy(c => c.Id).LastOrDefault();
            if (suasCompras.Count == 0 && contagem is null) continue;

            // A conta começa na última contagem (as compras do mesmo dia já estavam nela) ou na primeira compra
            var inicio = contagem?.Data ?? suasCompras[0].Data;
            var entradas = suasCompras.Where(c => contagem is null || c.Data > contagem.Data).Sum(c => c.Kg);
            // A saída do mesmo dia da contagem, como a compra, já estava nela
            var avulsas = saidas.Where(s => s.Produto.Chave == chave && s.Data <= hoje && (contagem is null || s.Data > contagem.Data)).Sum(s => s.Kg);
            var comido = consumos.Where(c => c.Produto.Chave == chave).Sum(c =>
            {
                var de = c.Desde > inicio ? c.Desde : inicio;
                var ate = c.Ate is { } a && a < hoje ? a : hoje;
                return ate > de ? c.KgDiaPorAnimal * c.Animais * (ate.DayNumber - de.DayNumber) : 0;
            });
            var conta = (contagem?.Kg ?? 0) + entradas - avulsas - comido;
            var saldo = Math.Max(0, Math.Round(conta, 0, MidpointRounding.AwayFromZero));
            var porDia = consumos.Where(c => c.Produto.Chave == chave && c.Ate is null && c.Desde <= hoje).Sum(c => c.KgDiaPorAnimal * c.Animais);
            // O preço vem da compra mais recente com valor (o corte da palma ou da capineira entra sem custo)
            decimal? preco = suasCompras.LastOrDefault(c => c.Valor > 0)?.PrecoKg;
            var kgSaco = suasCompras.LastOrDefault(c => c.KgSaco is not null)?.KgSaco;
            // A última compra ou contagem: o aviso do estoque volta a valer depois dela
            var ultimaEntrada = new[] { contagem?.Data, suasCompras.LastOrDefault()?.Data }.Max();
            var nome = produto.NomeNaTela;

            if (conta <= 0)
            {
                lista.Add(new(produto, 0, porDia, null, preco, NivelEstoque.Acabou, contagem?.Data, Preencher(Textos.Acabou, ("produto", nome)),
                    KgSaco: kgSaco, UltimaEntrada: ultimaEntrada));
                continue;
            }
            var validades = Validades(suasCompras, conta, porDia, hoje);
            if (porDia <= 0)
            {
                lista.Add(new(produto, saldo, 0, null, preco, NivelEstoque.SemConsumo, contagem?.Data,
                    Preencher(Textos.SemConsumo, ("produto", nome), ("saldo", Saldo(saldo, kgSaco))), KgSaco: kgSaco, Validades: validades, UltimaEntrada: ultimaEntrada));
                continue;
            }
            var dias = (int)Math.Floor(conta / porDia);
            var fim = hoje.AddDays(dias);
            var nivel = dias < DiasAcabando ? NivelEstoque.Acabando : dias < DiasAtencao ? NivelEstoque.Atencao : NivelEstoque.Bom;
            lista.Add(new(produto, saldo, porDia, fim, preco, nivel, contagem?.Data,
                Preencher(Textos.DaAte, ("produto", nome), ("saldo", Saldo(saldo, kgSaco)), ("consumo", Numeros.Kg(Math.Round(porDia, 1))),
                    ("data", Datas.PorExtenso(fim, hoje))), KgSaco: kgSaco, Validades: validades, UltimaEntrada: ultimaEntrada));
        }
        // Estoque mínimo do produtor: o saldo chegou nele (ou acabou) e a frase diz quanto ele pediu
        lista = [.. lista.Select(s => minimos.FirstOrDefault(m => m.Produto.Chave == s.Produto.Chave) is { } m
            ? s with
            {
                MinimoKg = m.Kg,
                FraseMinimo = s.SaldoKg <= m.Kg
                    ? Preencher(Textos.AbaixoDoMinimo, ("produto", s.Produto.NomeNaTela), ("saldo", Numeros.Kg(s.SaldoKg)), ("minimo", Numeros.Kg(m.Kg)))
                    : null,
            }
            : s)];
        return [.. lista.OrderBy(s => s.Nivel switch { NivelEstoque.Acabou => 0, NivelEstoque.Acabando => 1, NivelEstoque.Atencao => 2, NivelEstoque.Bom => 3, _ => 4 })
            .ThenBy(s => s.Ate ?? DateOnly.MaxValue)];
    }

    /// <summary>
    /// O "O que ele come" por animal dividido nos períodos em que o lote teve outro tamanho (venda de parte, morte, edição),
    /// para o estoque descontar o que o lote comeu com os animais que tinha em cada dia, e não com os de hoje o tempo
    /// todo. O último pedaço fica com os animais de hoje (<paramref name="animaisHoje"/>) e com o fim do registro: o
    /// consumo de hoje não muda. As mudanças depois de <paramref name="hoje"/> não dividem nada.
    /// A conta volta dos animais de hoje desfazendo cada mudança (quantos entraram ou saíram), então a morte lançada com um
    /// dia de antes de outra mudança fica no lugar certo. A correção ("o número estava errado") não divide: ela vale desde
    /// a última mudança de verdade lançada antes dela (ou desde o começo), porque o lote já tinha aquele número.
    /// </summary>
    /// <param name="mudancas">O histórico do lote na ordem em que foi lançado.</param>
    public static IEnumerable<ConsumoRacao> PeloTamanhoDoLote(ConsumoRacao consumo, int animaisHoje, IReadOnlyList<MudancaDeTamanho> mudancas,
        DateOnly hoje)
    {
        // Quantos entraram (+) ou saíram (−) e a partir de que dia. A correção vai para o dia mais recente das mudanças de
        // verdade lançadas antes dela; sem nenhuma, vale desde o começo e não entra na conta
        var diferencas = new List<(DateOnly Dia, int Animais)>();
        DateOnly? ancora = null;
        foreach (var m in mudancas.Where(m => m.Data <= hoje))
        {
            if (!m.Correcao)
            {
                diferencas.Add((m.Data, m.Depois - m.Antes));
                ancora = ancora is { } a && a > m.Data ? a : m.Data;
            }
            else if (ancora is { } dia) diferencas.Add((dia, m.Depois - m.Antes));
        }
        var dias = diferencas.Where(d => d.Animais != 0).Select(d => d.Dia).Distinct().Order().ToList();
        // Os animais a partir de um dia: os de hoje, desfeitas as mudanças dos dias seguintes
        int TamanhoEm(DateOnly dia) => Math.Max(0, animaisHoje - diferencas.Where(d => d.Dia > dia).Sum(d => d.Animais));

        var inicio = consumo.Desde;
        var animais = TamanhoEm(inicio);
        foreach (var dia in dias)
        {
            if (dia <= inicio) continue;
            if (consumo.Ate is { } fim && dia >= fim) break;
            var tamanho = TamanhoEm(dia);
            if (tamanho == animais) continue;
            yield return consumo with { Animais = animais, Desde = inicio, Ate = dia };
            (inicio, animais) = (dia, tamanho);
        }
        yield return consumo with { Animais = animais, Desde = inicio };
    }

    /// <summary>
    /// O que os lotes comem hoje e não está no estoque: a conta do estoque junta pelo tipo e pelo nome, então o proteico
    /// comprado como "Boi Forte" e dado como "proteico-energético" sem nome não desconta nada. Fazenda sem nenhum produto
    /// no estoque não usa o estoque: não há o que avisar.
    /// </summary>
    public static IReadOnlyList<ComidaSemEstoque> SemEstoque(IEnumerable<ConsumoRacao> consumos, IReadOnlyCollection<ProdutoRacao> noEstoque, DateOnly hoje)
    {
        if (noEstoque.Count == 0) return [];
        var chaves = noEstoque.Select(p => p.Chave).ToHashSet();
        return [.. consumos
            .Where(c => c.LoteId is not null && c.Ate is null && c.Desde <= hoje && !chaves.Contains(c.Produto.Chave))
            .DistinctBy(c => (c.LoteId, c.Produto.Chave))
            .Select(c => new ComidaSemEstoque(c.LoteId!.Value, c.SuplementoId, c.Produto, Parecidos(c.Produto, noEstoque)))];
    }

    /// <summary>Os do mesmo tipo (outro nome) e, depois, os de outro tipo com o nome parecido ("Proteico" e "proteico-energético").</summary>
    internal static List<ProdutoRacao> Parecidos(ProdutoRacao produto, IEnumerable<ProdutoRacao> noEstoque)
    {
        var nome = SemAcento(produto.NomeNaTela);
        return [.. noEstoque.Where(p => p.Tipo == produto.Tipo)
            .Concat(noEstoque.Where(p => p.Tipo != produto.Tipo && NomesParecidos(SemAcento(p.NomeNaTela), nome)))
            .DistinctBy(p => p.Chave)];
    }

    private static bool NomesParecidos(string a, string b) =>
        a == b || (Math.Min(a.Length, b.Length) >= 4 && (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal)));

    private static string SemAcento(string texto) =>
        new([.. texto.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)]);

    /// <summary>
    /// As compras com validade que ainda devem estar no depósito. O que há hoje (<paramref name="conta"/>) é feito das
    /// compras que vencem por último: o gado come primeiro o que vence primeiro (a compra sem validade vai por último).
    /// Para cada uma, no ritmo de hoje (<paramref name="porDia"/>): quanto vai vencer antes de ser comido.
    /// </summary>
    private List<ValidadeNoEstoque> Validades(List<CompraRacao> compras, decimal conta, decimal porDia, DateOnly hoje)
    {
        if (conta <= 0 || compras.All(c => c.VenceEm is null)) return [];
        var ordem = compras.OrderBy(c => c.VenceEm ?? DateOnly.MaxValue).ThenBy(c => c.Data).ThenBy(c => c.Id).ToList();
        // Do fim da fila para o começo: quanto de cada compra ainda está lá
        var resta = new decimal[ordem.Count];
        var falta = conta;
        for (var i = ordem.Count - 1; i >= 0 && falta > 0; i--)
        {
            resta[i] = Math.Min(ordem[i].Kg, falta);
            falta -= resta[i];
        }
        var lista = new List<ValidadeNoEstoque>();
        var antes = 0m; // o que é comido antes desta compra (as que vencem antes)
        for (var i = 0; i < ordem.Count; i++)
        {
            if (resta[i] <= 0) continue;
            var compra = ordem[i];
            if (compra.VenceEm is { } vence)
            {
                var (nivel, vencendo) = vence < hoje ? (NivelValidade.Vencida, resta[i])
                    : porDia <= 0 ? (NivelValidade.SemConsumo, resta[i])
                    : Math.Max(0, resta[i] - Math.Max(0, porDia * (vence.DayNumber - hoje.DayNumber) - antes)) is var sobra and > 0
                        ? (NivelValidade.VaiSobrar, sobra)
                        : (NivelValidade.AcabaAntes, 0m);
                lista.Add(new(compra.Id, compra.Data, vence, Math.Round(resta[i], 0, MidpointRounding.AwayFromZero),
                    Math.Round(vencendo, 0, MidpointRounding.AwayFromZero), nivel, FraseDaValidade(compra, vence, resta[i], vencendo, nivel, hoje)));
            }
            antes += resta[i];
        }
        return lista;
    }

    private string FraseDaValidade(CompraRacao compra, DateOnly vence, decimal noEstoque, decimal vencendo, NivelValidade nivel, DateOnly hoje)
    {
        var datas = new (string, object)[] { ("compra", Datas.PorExtenso(compra.Data, hoje)), ("vence", Datas.PorExtenso(vence, hoje)) };
        string Kg(decimal kg) => Saldo(Math.Round(kg, 0, MidpointRounding.AwayFromZero), compra.KgSaco);
        return nivel switch
        {
            NivelValidade.Vencida => Preencher(Textos.ValidadeVencida, [("kg", Kg(noEstoque)), .. datas]),
            NivelValidade.SemConsumo => Preencher(Textos.ValidadeSemConsumo, [("kg", Kg(noEstoque)), .. datas]),
            NivelValidade.VaiSobrar => Preencher(Textos.ValidadeVaiSobrar, [("sobra", Kg(vencendo)), .. datas]),
            _ => Preencher(Textos.ValidadeAcabaAntes, datas),
        };
    }

    /// <summary>"1.200 kg", ou "1.200 kg (40 sacos de 30 kg)" quando a compra veio em sacos.</summary>
    private string Saldo(decimal kg, decimal? kgSaco) =>
        kgSaco is { } saco && Math.Round(kg / saco, 0, MidpointRounding.AwayFromZero) is var sacos and >= 1
            ? Preencher(Textos.SaldoEmSacos, ("kg", Numeros.Kg(kg)), ("sacos", QuantidadeDaComida.Sacos(sacos, saco, frases.Gado)))
            : Numeros.Kg(kg);

    /// <summary>O preço por kg da compra mais recente deste produto (nulo: nunca comprado).</summary>
    public static decimal? PrecoDoEstoque(IReadOnlyList<CompraRacao> compras, ProdutoRacao produto) =>
        compras.Where(c => c.Produto.Chave == produto.Chave && c.Valor > 0).OrderBy(c => c.Data).ThenBy(c => c.Id).LastOrDefault()?.PrecoKg;

    /// <summary>A compra: nome (opcional, menos no "Outro"), kg, valor e dia. Erros por campo ("Nome", "Kg", "Valor", "Data").</summary>
    public static Dictionary<string, string> ValidarCompra(string? nome, decimal? kg, decimal? valor, DateOnly? data, DateOnly hoje,
        TipoSuplemento? tipo = null)
    {
        var erros = ValidarComum(nome, kg, data, hoje, "Informe quantos kg chegaram, ex.: 30.000.");
        // "Outro" sem nome não diz o que chegou: milho, caroço e ureia virariam um produto só
        if (tipo == TipoSuplemento.Outro && string.IsNullOrWhiteSpace(nome)) erros["Nome"] = FormularioRacao.ErroOutroSemNome;
        if (valor is null or < 0) erros["Valor"] = "Informe quanto pagou, em reais, ex.: 15.000.";
        else if (valor > 100_000_000) erros["Valor"] = "Confira o valor.";
        return erros;
    }

    /// <summary>A validade da compra (opcional): não antes do dia da compra, nem mais de 5 anos depois. Nula: vale.</summary>
    public static string? ErroDaValidade(DateOnly? venceEm, DateOnly? compra, FrasesEstoque textos) =>
        venceEm is not { } vence || compra is not { } dia ? null
        : vence < dia ? textos.ErroVenceEm
        : vence > dia.AddDays(DiasMaximosDeValidade) ? textos.ErroVenceEmLonge
        : null;

    /// <summary>Validade mais longa aceita (5 anos): passou disso, é engano de digitação. O banco tem a mesma regra.</summary>
    public const int DiasMaximosDeValidade = 1830;

    /// <summary>A contagem: nome (opcional), kg (pode ser zero) e dia. Erros por campo ("Nome", "Kg", "Data").</summary>
    public static Dictionary<string, string> ValidarContagem(string? nome, decimal? kg, DateOnly? data, DateOnly hoje) =>
        ValidarComum(nome, kg, data, hoje, "Informe quantos kg tem agora (zero se acabou).", podeZero: true);

    /// <summary>O estoque mínimo: kg acima de zero. Erros por campo ("Kg").</summary>
    public static Dictionary<string, string> ValidarMinimo(decimal? kg)
    {
        var erros = new Dictionary<string, string>();
        if (kg is null or <= 0) erros["Kg"] = "Informe abaixo de quantos kg quer ser avisado, ex.: 500.";
        else if (kg > 1_000_000) erros["Kg"] = "Confira a quantidade: até 1.000.000 kg.";
        return erros;
    }

    /// <summary>A saída avulsa: kg (mais que zero), motivo, descrição (opcional) e dia. Erros por campo ("Kg", "Motivo", "Descricao", "Data").</summary>
    public static Dictionary<string, string> ValidarSaida(decimal? kg, MotivoSaida? motivo, string? descricao, DateOnly? data, DateOnly hoje)
    {
        var erros = ValidarComum(null, kg, data, hoje, "Informe quantos kg saíram, ex.: 250.");
        if (motivo is null) erros["Motivo"] = "Escolha por que saiu.";
        if (descricao is { Length: > 0 } d && d.Trim().Length > TamanhoMaximoNome) erros["Descricao"] = $"Use até {TamanhoMaximoNome} letras.";
        return erros;
    }

    private static Dictionary<string, string> ValidarComum(string? nome, decimal? kg, DateOnly? data, DateOnly hoje, string faltaKg, bool podeZero = false)
    {
        var erros = new Dictionary<string, string>();
        if (nome is { Length: > 0 } n && n.Trim().Length > TamanhoMaximoNome) erros["Nome"] = $"Use um nome mais curto (até {TamanhoMaximoNome} letras).";
        if (kg is null || kg < 0 || (!podeZero && kg == 0)) erros["Kg"] = faltaKg;
        else if (kg > 1_000_000) erros["Kg"] = "Confira a quantidade: até 1.000.000 kg.";
        if (data is null) erros["Data"] = "Informe o dia.";
        else if (data > hoje) erros["Data"] = "A data não pode ser depois de hoje.";
        return erros;
    }
}
