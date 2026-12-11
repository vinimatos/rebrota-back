using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Uma entrada da calculadora da silagem: o que o produtor informa (nada de número pronto do app).</summary>
public sealed record ResultadoSilagem(decimal Toneladas, int? Dias);

/// <summary>Palma para o rebanho: quantas toneladas serão comidas e quantas tarefas de palma isso pede.</summary>
public sealed record ResultadoPalma(decimal Toneladas, decimal? Tarefas);

/// <summary>Comprar ou produzir: o preço por kg de cada um e a diferença (positiva: produzir sai mais barato).</summary>
public sealed record ResultadoComprarProduzir(decimal ProduzirKg, decimal ComprarKg)
{
    public decimal DiferencaKg => ComprarKg - ProduzirKg;
}

/// <summary>
/// Venda e comida ampliadas, sem banco e sem tela: valida e calcula a venda, a margem do lote (com o que está lançado),
/// a reserva no campo e as calculadoras (silagem, palma, comprar ou produzir). Os números técnicos vêm do produtor.
/// </summary>
public static class ServicoVendaEComida
{
    /// <summary>A venda. Erros por campo ("Animais", "Peso", "PrecoArroba", "Valor", "Data", "Comprador").</summary>
    public static Dictionary<string, string> ValidarVenda(decimal? animais, int animaisNoLote, decimal? peso, decimal? precoArroba, decimal? valorTotal,
        DateOnly? data, string? comprador, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (animais is null || animais != Math.Floor(animais.Value) || animais < 1) erros["Animais"] = "Informe quantos animais foram vendidos, só com números.";
        else if (animais > animaisNoLote) erros["Animais"] = $"O lote tem {Numeros.Inteiro(animaisNoLote)} animais: informe no máximo esse número.";
        if (peso is not null and (< 1 or > 2000)) erros["Peso"] = "Informe o peso médio de um animal em kg, ex.: 480.";
        if (precoArroba is not null and <= 0) erros["PrecoArroba"] = "Informe o preço da arroba em reais, ex.: 300.";
        if (valorTotal is not null and <= 0) erros["Valor"] = "Informe o valor recebido em reais.";
        if (precoArroba is null && valorTotal is null) erros["Valor"] = "Informe o preço da arroba ou o valor total recebido.";
        else if (precoArroba is not null && valorTotal is null && peso is null) erros["Peso"] = "Com o preço da arroba, informe o peso médio para a conta do valor.";
        if (data is null) erros["Data"] = "Informe o dia da venda.";
        else if (data > hoje) erros["Data"] = "A venda não pode ser depois de hoje.";
        if (comprador?.Trim().Length > 80) erros["Comprador"] = "Use até 80 letras.";
        return erros;
    }

    /// <summary>O valor da venda: o total informado ou animais × peso ÷ kg por arroba × preço da arroba.</summary>
    public static decimal Valor(int animais, decimal? peso, decimal? precoArroba, decimal? valorTotal, decimal kgPorArroba) =>
        valorTotal ?? Math.Round(animais * peso!.Value / kgPorArroba * precoArroba!.Value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// A margem do lote com o que está lançado: as vendas, menos a comida (o que ele comeu, pelo preço de cada registro ou
    /// da última compra do produto), as despesas e a saúde do lote e a parte dele nos custos fixos. O valor pago pelos
    /// animais não está no app e não entra.
    /// </summary>
    public static MargemDoLote Margem(IEnumerable<Venda> vendas, IEnumerable<Suplemento> suplementos, int animais, IReadOnlyList<CompraRacao> compras,
        IEnumerable<Despesa> despesas, IEnumerable<EventoSaude> saude, decimal fixos, DateOnly hoje)
    {
        var faltaPreco = false;
        var racao = 0m;
        foreach (var s in suplementos)
        {
            var preco = s.PrecoKg ?? compras.Where(c => c.Produto.Chave == new ProdutoRacao(s.Tipo, s.Nome).Chave && c.Valor > 0)
                .OrderBy(c => c.Data).ThenBy(c => c.Id).LastOrDefault()?.PrecoKg;
            if (preco is null) { faltaPreco = true; continue; }
            var ate = s.Ate is { } a && a < hoje ? a : hoje;
            var dias = Math.Max(0, ate.DayNumber - s.Desde.DayNumber);
            racao += s.KgDiaPorAnimal * animais * dias * preco.Value;
        }
        return new(vendas.Sum(v => v.Valor), Math.Round(racao, 2), despesas.Sum(d => d.Valor), saude.Sum(e => e.Custo ?? 0), Math.Round(fixos, 2), faltaPreco);
    }

    /// <summary>
    /// As reservas no campo com o cortado desde a última estimativa de cada uma. Os cortes viram entradas no estoque (sem
    /// custo: o produto já era da fazenda); o que resta no campo também entra na conta da autonomia como reserva de hoje.
    /// </summary>
    public static IEnumerable<CompraRacao> ComoEntradas(IEnumerable<CorteDaReserva> cortes) =>
        cortes.Select(c => new CompraRacao(-c.Id, new ProdutoRacao(c.Tipo == TipoReserva.Palma ? TipoSuplemento.Palma : TipoSuplemento.Capineira, null),
            c.Kg, 0, c.Data));

    public static IEnumerable<CompraRacao> RestoNoCampo(IEnumerable<ReservaNoCampo> reservas, DateOnly hoje) =>
        reservas.Where(r => r.RestaKg > 0).Select(r => new CompraRacao(-1_000_000_000L - r.Id, r.Produto, r.RestaKg, 0, hoje));

    // ------------------------------------------------------------------ calculadoras (os números vêm do produtor)

    /// <summary>Silagem que a área vai dar: tarefas × toneladas por tarefa × (1 − perdas), e quantos dias dá no consumo informado.</summary>
    public static ResultadoSilagem Silagem(decimal tarefas, decimal toneladasPorTarefa, decimal perdasPct, decimal? kgPorDia)
    {
        var toneladas = Math.Round(tarefas * toneladasPorTarefa * (1 - Math.Clamp(perdasPct, 0, 100) / 100), 1);
        return new(toneladas, kgPorDia is > 0 ? (int)Math.Floor(toneladas * 1000 / kgPorDia.Value) : null);
    }

    /// <summary>Palma para o rebanho: kg por animal por dia × animais × dias, e as tarefas que isso pede na produtividade informada.</summary>
    public static ResultadoPalma Palma(decimal kgPorAnimalDia, int animais, int dias, decimal? toneladasPorTarefa)
    {
        var toneladas = Math.Round(kgPorAnimalDia * animais * dias / 1000, 1);
        return new(toneladas, toneladasPorTarefa is > 0 ? Math.Round(toneladas / toneladasPorTarefa.Value, 1) : null);
    }

    /// <summary>Produzir (o custo total ÷ os kg que vai dar) contra comprar (o preço por kg).</summary>
    public static ResultadoComprarProduzir ComprarOuProduzir(decimal custoDeProduzir, decimal toneladasProduzidas, decimal precoKgComprar) =>
        new(toneladasProduzidas > 0 ? Math.Round(custoDeProduzir / (toneladasProduzidas * 1000), 3) : 0, precoKgComprar);
}
