using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Uma engorda para a conta do estoque e dos alertas: o ciclo, as cabeças do lote, as fases com os alimentos, os tratos
/// lançados, o ganho medido nas pesagens (nulo: a curva do plano) e o dia da saída (o da projeção refeita).
/// </summary>
public sealed record EngordaNaConta(CicloConfinamento Ciclo, int Cabecas, IReadOnlyList<FasePlanejada> Fases, IReadOnlyList<Trato> Tratos,
    GanhoDoCiclo? Ganho, DateOnly Saida)
{
    /// <summary>Em andamento come até a saída; encerrada, comeu até o dia em que acabou.</summary>
    public bool EmAndamento => Ciclo.Status == StatusCiclo.Andamento;
}

/// <summary>O que a engorda come num dia: o trato lançado ou, sem ele, o que o app falaria (<see cref="Lancado"/> falso).</summary>
public sealed record DiaDaEngorda(DateOnly Dia, IReadOnlyList<ItemDoTrato> Itens, bool Lancado);

/// <summary>
/// A comida da engorda no estoque, sem banco (documento: "dias de autonomia = estoque ÷ consumo diário planejado do
/// lote"). Cada dia da engorda come o trato lançado; o dia sem trato lançado come o que o app falaria, supondo o cocho
/// na meta e as fezes normais (a dieta segue as fases do plano no peso do dia, o pesado quando há pesagem). Para o
/// estoque: os dias que já passaram (e o trato de hoje, se lançado) saem como saída do depósito; o de hoje em diante é
/// o consumo do lote, com o que o lote come hoje. Só entra o alimento ligado a um produto do estoque. Enquanto o lote
/// está na engorda, o trato toma o lugar do "O que ele come" do lote nos produtos da dieta (sem contar duas vezes).
/// </summary>
public static class ServicoComidaDaEngorda
{
    /// <summary>
    /// Os dias da engorda da entrada até o dia antes de <paramref name="ate"/>, cada um com o que foi para o cocho
    /// (lançado ou o que o app falaria).
    /// </summary>
    public static IReadOnlyList<DiaDaEngorda> Dias(EngordaNaConta e, ParametrosConfinamento p, DateOnly ate)
    {
        var d = e.Ciclo.Dados;
        var lista = new List<DiaDaEngorda>();
        if (e.Fases.Count == 0 || e.Cabecas <= 0) return lista;
        var lancados = e.Tratos.GroupBy(t => t.Data).ToDictionary(g => g.Key, g => g.Last());
        var historico = e.Tratos.OrderBy(t => t.Data).ToList();
        // A leitura que a conta supõe no dia sem trato: cocho na meta e fezes normais (a dieta muda quando pode)
        var leitura = new LeituraDoTrato(1, Math.Min(5, (int)p.FezesNotaMole + 1), null, 0, true);
        for (var dia = d.DataEntrada; dia < ate; dia = dia.AddDays(1))
        {
            if (lancados.TryGetValue(dia, out var trato))
            {
                lista.Add(new(dia, trato.Dados.Itens, true));
                continue;
            }
            var s = ServicoTrato.Sugerir(d, e.Cabecas, e.Fases, historico, dia, leitura.CochoNota, leitura.FezesNota, p, e.Ganho);
            var itens = ServicoTrato.Itens(s);
            historico.Add(new Trato(0, e.Ciclo.Id, new NovoTrato(dia, s.Fase, e.Cabecas, leitura, s.Fator, true, itens), null, default));
            lista.Add(new(dia, itens, false));
        }
        return lista;
    }

    /// <summary>
    /// O estoque com as engordas: os consumos do "O que ele come" (sem os produtos da dieta enquanto o lote está na
    /// engorda) mais o consumo de hoje de cada engorda em andamento, e as saídas mais o que as engordas já comeram.
    /// </summary>
    /// <param name="produtoDoAlimento">O produto do estoque de cada alimento ligado (o alimento sem produto fica fora).</param>
    public static (IReadOnlyList<ConsumoRacao> Consumos, IReadOnlyList<SaidaRacao> Saidas) NoEstoque(IReadOnlyList<ConsumoRacao> consumos,
        IReadOnlyList<SaidaRacao> saidas, IEnumerable<EngordaNaConta> engordas, IReadOnlyDictionary<long, ProdutoRacao> produtoDoAlimento,
        ParametrosConfinamento p, DateOnly hoje)
    {
        var novosConsumos = consumos.ToList();
        var novasSaidas = saidas.ToList();
        foreach (var e in engordas)
        {
            var d = e.Ciclo.Dados;
            if (d.LoteId is not { } lote || d.DataEntrada > hoje) continue;
            var fim = e.EmAndamento ? hoje : e.Ciclo.EncerradoEm ?? d.DataEntrada;
            if (fim > hoje) fim = hoje;
            var dias = Dias(e, p, fim.AddDays(1));
            var produtos = e.Fases.SelectMany(f => f.Itens).Select(i => produtoDoAlimento.GetValueOrDefault(i.Alimento.Id))
                .OfType<ProdutoRacao>().Select(x => x.Chave).ToHashSet();
            if (produtos.Count == 0) continue;

            // O que já foi para o cocho: os dias antes de hoje e o trato de hoje, se lançado
            foreach (var dia in dias.Where(x => x.Dia < hoje || x.Lancado))
                foreach (var g in PorProduto(dia.Itens, produtoDoAlimento))
                    novasSaidas.Add(new SaidaRacao(0, g.Produto, g.Kg, dia.Dia));

            // O "O que ele come" do lote nos produtos da dieta sai no tempo da engorda (antes e depois dela continua)
            novosConsumos = [.. novosConsumos.SelectMany(c => c.LoteId == lote && produtos.Contains(c.Produto.Chave)
                ? ForaDaEngorda(c, d.DataEntrada, e.EmAndamento ? null : fim) : [c])];

            // Daqui para a frente, o lote come o de hoje (o trato lançado ou o que o app falaria)
            if (e.EmAndamento && dias.Count > 0 && dias[^1] is { } deHoje && deHoje.Dia == hoje)
                foreach (var g in PorProduto(deHoje.Itens, produtoDoAlimento))
                    novosConsumos.Add(new ConsumoRacao(g.Produto, g.Kg / e.Cabecas, e.Cabecas, hoje, null, lote));
        }
        return (novosConsumos, novasSaidas);
    }

    /// <summary>Os itens de um dia somados por produto do estoque (dois alimentos podem vir do mesmo produto).</summary>
    public static IEnumerable<(ProdutoRacao Produto, decimal Kg)> PorProduto(IEnumerable<ItemDoTrato> itens,
        IReadOnlyDictionary<long, ProdutoRacao> produtoDoAlimento) =>
        itens.Select(i => (Produto: produtoDoAlimento.GetValueOrDefault(i.IngredienteId), i.KgMnLote))
            .Where(x => x.Produto is not null && x.KgMnLote > 0)
            .GroupBy(x => x.Produto!.Chave)
            .Select(g => (g.First().Produto!, g.Sum(x => x.KgMnLote)));

    /// <summary>O consumo partido em volta da engorda: o pedaço antes da entrada e, encerrada, o pedaço depois do fim.</summary>
    private static IEnumerable<ConsumoRacao> ForaDaEngorda(ConsumoRacao c, DateOnly entrada, DateOnly? fim)
    {
        if (c.Desde < entrada) yield return c with { Ate = c.Ate is { } a && a < entrada ? a : entrada };
        if (fim is { } f && (c.Ate is null || c.Ate > f)) yield return c with { Desde = c.Desde > f ? c.Desde : f };
    }
}
