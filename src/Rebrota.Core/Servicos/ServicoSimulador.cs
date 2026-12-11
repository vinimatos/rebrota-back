using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Vender animais de um lote, a um preço por arroba ou por cabeça.</summary>
public sealed record VendaSimulada(Guid LoteId, int Animais, decimal? PrecoArroba, decimal? PrecoCabeca);

/// <summary>Comprar comida: o produto, os kg e o preço por kg (nulo: o da última compra).</summary>
public sealed record CompraSimulada(ProdutoRacao Produto, decimal Kg, decimal? PrecoKg);

/// <summary>Mudar o trato: o lote passa a comer outro tanto de um produto (0 = parar de dar).</summary>
public sealed record TratoSimulado(Guid LoteId, ProdutoRacao Produto, decimal NovoKgDiaPorAnimal);

/// <summary>Segurar o lote mais um tempo antes de vender, ao preço da arroba informado.</summary>
public sealed record SegurarSimulado(Guid LoteId, int Dias, decimal PrecoArroba);

/// <summary>Carro-pipa enchendo uma cisterna ou caixa d'água: litros por viagem, viagens por semana e o preço de cada viagem.</summary>
public sealed record CarroPipaSimulado(long EstruturaId, int LitrosPorViagem, int ViagensPorSemana, decimal? PrecoViagem)
{
    public double LitrosPorDia => LitrosPorViagem * ViagensPorSemana / 7.0;
}

/// <summary>"E se...": o horizonte sem chuva e as mudanças combinadas. Simular não grava nada na fazenda.</summary>
public sealed record Cenario(int HorizonteDias, VendaSimulada? Venda = null, CompraSimulada? Compra = null, TratoSimulado? Trato = null,
    SegurarSimulado? Segurar = null, CarroPipaSimulado? CarroPipa = null);

/// <summary>Uma faixa de valores (de, até): reais, kg, litros.</summary>
public sealed record Faixa(decimal De, decimal Ate)
{
    public static Faixa Zero { get; } = new(0, 0);
    public Faixa Mais(Faixa outra) => new(De + outra.De, Ate + outra.Ate);
}

/// <summary>O que falta de um produto para chegar ao fim do horizonte: kg (sem ganho, com ganho) e quanto custa comprar.</summary>
public sealed record FaltaAteOHorizonte(string Produto, bool Volume, Faixa Kg, Faixa? Reais);

/// <summary>Segurar o lote: quanto o peso pode render a mais e quanto custa a comida no período (faixas), lado a lado com vender agora.</summary>
public sealed record ResultadoSegurar(string Lote, int Dias, Faixa ReceitaAgora, Faixa ReceitaDepois, Faixa CustoDeManter, bool ComidaOuAguaAcabaAntes)
{
    public Faixa Diferenca => new(ReceitaDepois.De - ReceitaAgora.Ate - CustoDeManter.Ate, ReceitaDepois.Ate - ReceitaAgora.De - CustoDeManter.De);
}

/// <summary>O resultado do cenário: a autonomia antes e depois, o que falta comprar e o dinheiro para atravessar o horizonte.</summary>
public sealed record ResultadoCenario(DateOnly Horizonte, AutonomiaDaFazenda Antes, AutonomiaDaFazenda Depois,
    IReadOnlyList<FaltaAteOHorizonte> Falta, Faixa DinheiroComida, decimal CustosFixos, IReadOnlyList<string> SemPreco,
    Faixa? ReceitaDaVenda, decimal? CustoDaCompra, decimal? TratoPorDiaAntes, decimal? TratoPorDiaDepois, ResultadoSegurar? Segurar,
    bool ComidaChega, bool AguaChega, decimal? CustoCarroPipa = null)
{
    /// <summary>Dinheiro para atravessar o horizonte: a comida que falta comprar, o carro-pipa e os custos fixos do período.</summary>
    public Faixa Dinheiro => new(DinheiroComida.De + CustosFixos + (CustoCarroPipa ?? 0), DinheiroComida.Ate + CustosFixos + (CustoCarroPipa ?? 0));
}

/// <summary>
/// Simulador "E se...", sem banco e sem tela: aplica o cenário numa cópia das entradas da autonomia (vender tira animais
/// do lote, comprar põe comida no estoque, mudar o trato troca o kg por animal a partir de hoje) e refaz a mesma conta.
/// Não diz "venda" nem "segure": mostra quanto custa esperar e o risco de esperar. Sempre faixas; o preço vem do produtor.
/// </summary>
public sealed class ServicoSimulador(ServicoAutonomia autonomia, ServicoEstoque estoque, ServicoRepresa agua, ConfiguracaoGado gado)
{
    public static readonly int[] Horizontes = [30, 60, 90, 180, 365, ServicoRepresa.DiasMaximos];

    public ResultadoCenario Simular(EntradasAutonomia e, Cenario c, decimal custosFixosPorMes)
    {
        var antes = autonomia.Montar(e, estoque, agua);
        var mudada = Aplicar(e, c);
        var depois = autonomia.Montar(mudada, estoque, agua);
        var horizonte = e.Hoje.AddDays(c.HorizonteDias);

        // O que falta de cada produto em uso para chegar ao horizonte (com o cenário), e quanto custa comprar
        var situacao = estoque.Calcular(mudada.Compras, mudada.Contagens, mudada.Consumos, e.Hoje, mudada.Saidas);
        var todos = mudada.Lotes.Select(l => l.Lote).ToList();
        var hojeM3 = agua.ConsumoM3Dia(todos);
        var fatorMedio = hojeM3 <= 0 ? 1 : (decimal)((hojeM3 + agua.ConsumoM3Dia(todos, horizonte)) / 2 / hojeM3);
        var falta = new List<FaltaAteOHorizonte>();
        var semPreco = new List<string>();
        foreach (var s in situacao.Where(s => s.ConsumoKgDia > 0))
        {
            var precisa = s.ConsumoKgDia * c.HorizonteDias;
            var faltaKg = new Faixa(Math.Max(0, precisa - s.SaldoKg), Math.Max(0, precisa * fatorMedio - s.SaldoKg));
            if (faltaKg.Ate <= 0) continue;
            Faixa? reais = s.PrecoKg is { } p ? new Faixa(Math.Round(faltaKg.De * p, 2), Math.Round(faltaKg.Ate * p, 2)) : null;
            if (reais is null) semPreco.Add(s.Produto.NomeNaTela);
            falta.Add(new(s.Produto.NomeNaTela, ServicoAutonomia.EhVolume(s.Produto.Tipo), Arredondar(faltaKg), reais));
        }
        var dinheiroComida = falta.Where(f => f.Reais is not null).Aggregate(Faixa.Zero, (soma, f) => soma.Mais(f.Reais!));
        var fixos = Math.Round(custosFixosPorMes * c.HorizonteDias / 30m, 2);

        Faixa? receita = null;
        if (c.Venda is { } v && e.Lotes.FirstOrDefault(l => l.Lote.Id == v.LoteId)?.Lote is { } vendido)
            receita = Receita(vendido, Math.Min(v.Animais, vendido.Quantidade), v.PrecoArroba, v.PrecoCabeca, e.Hoje, 0);
        decimal? custoCompra = c.Compra is { } compra ? Math.Round(compra.Kg * (compra.PrecoKg ?? PrecoDe(e, compra.Produto) ?? 0), 2) : null;
        decimal? tratoAntes = null, tratoDepois = null;
        if (c.Trato is { } t)
        {
            tratoAntes = CustoPorDia(e, t.LoteId, e.Hoje);
            tratoDepois = CustoPorDia(mudada, t.LoteId, e.Hoje);
        }

        ResultadoSegurar? segurar = null;
        if (c.Segurar is { } sg && e.Lotes.FirstOrDefault(l => l.Lote.Id == sg.LoteId)?.Lote is { } lote && lote.PesoKg is not null)
        {
            var agora = Receita(lote, lote.Quantidade, sg.PrecoArroba, null, e.Hoje, 0)!;
            var depoisReceita = Receita(lote, lote.Quantidade, sg.PrecoArroba, null, e.Hoje, sg.Dias)!;
            var custoDia = CustoPorDia(mudada, sg.LoteId, e.Hoje) ?? 0;
            var custo = new Faixa(Math.Round(custoDia * sg.Dias, 2), Math.Round(custoDia * sg.Dias * fatorMedio, 2));
            var limite = e.Hoje.AddDays(sg.Dias);
            var acaba = (depois.Comida?.De is { } dc && dc < limite) || (depois.Agua?.De is { } da && !depois.Agua.NaoAcaba && da < limite);
            segurar = new(lote.Nome, sg.Dias, agora, depoisReceita, custo, acaba);
        }

        // Carro-pipa: as viagens que cabem no horizonte, ao preço informado
        decimal? custoPipa = c.CarroPipa is { PrecoViagem: { } preco } pipa
            ? Math.Round(preco * pipa.ViagensPorSemana * c.HorizonteDias / 7m, 2) : null;

        bool Chega(FonteDaFazenda? f) => f is not null && (f.NaoAcaba || f.De is null || f.De >= horizonte);
        return new(horizonte, antes, depois, falta, dinheiroComida, fixos, semPreco, receita, custoCompra, tratoAntes, tratoDepois, segurar,
            Chega(depois.Comida), Chega(depois.Agua), custoPipa);
    }

    /// <summary>A cópia das entradas com o cenário aplicado (nada é gravado).</summary>
    public static EntradasAutonomia Aplicar(EntradasAutonomia e, Cenario c)
    {
        var compras = e.Compras.ToList();
        var consumos = e.Consumos.ToList();
        var lotes = e.Lotes.ToList();
        if (c.Compra is { Kg: > 0 } compra)
            compras.Add(new CompraRacao(-1, compra.Produto, compra.Kg, Math.Round(compra.Kg * (compra.PrecoKg ?? PrecoDe(e, compra.Produto) ?? 0), 2), e.Hoje));
        if (c.Venda is { Animais: > 0 } venda && lotes.FindIndex(l => l.Lote.Id == venda.LoteId) is var i and >= 0)
        {
            var restam = Math.Max(0, lotes[i].Lote.Quantidade - venda.Animais);
            if (restam == 0) lotes.RemoveAt(i);
            // O leite (e a água a mais por ele) cai na mesma proporção dos animais que saem
            else lotes[i] = lotes[i] with
            {
                Lote = lotes[i].Lote with
                {
                    Quantidade = restam, LeiteLitrosDia = lotes[i].Lote.LeiteLitrosDia * restam / lotes[i].Lote.Quantidade,
                },
            };
            consumos = Trocar(consumos, c2 => c2.LoteId == venda.LoteId, c2 => restam == 0 ? null : c2 with { Animais = restam }, e.Hoje);
        }
        if (c.Trato is { } trato)
            consumos = Trocar(consumos, c2 => c2.LoteId == trato.LoteId && c2.Produto.Chave == trato.Produto.Chave,
                c2 => trato.NovoKgDiaPorAnimal <= 0 ? null : c2 with { KgDiaPorAnimal = trato.NovoKgDiaPorAnimal }, e.Hoje);
        var entrada = e.EntradaLitrosDia?.ToDictionary() ?? [];
        if (c.CarroPipa is { LitrosPorViagem: > 0, ViagensPorSemana: > 0 } pipa
            && e.Estruturas.Any(s => s.Id == pipa.EstruturaId && s.Tipo.TemNivel()))
            entrada[pipa.EstruturaId] = entrada.GetValueOrDefault(pipa.EstruturaId) + pipa.LitrosPorDia;
        return e with { Compras = compras, Consumos = consumos, Lotes = lotes, EntradaLitrosDia = entrada };
    }

    // O consumo em uso que muda termina hoje e o novo começa hoje: o que já foi comido não muda
    private static List<ConsumoRacao> Trocar(List<ConsumoRacao> consumos, Func<ConsumoRacao, bool> escolhe, Func<ConsumoRacao, ConsumoRacao?> novo, DateOnly hoje)
    {
        var lista = new List<ConsumoRacao>();
        foreach (var c in consumos)
        {
            if (c.Ate is not null || !escolhe(c)) { lista.Add(c); continue; }
            lista.Add(c with { Ate = hoje });
            if (novo(c) is { } trocado) lista.Add(trocado with { Desde = hoje, Ate = null });
        }
        return lista;
    }

    private static decimal? PrecoDe(EntradasAutonomia e, ProdutoRacao produto) =>
        e.Compras.Where(c => c.Produto.Chave == produto.Chave && c.Valor > 0).OrderBy(c => c.Data).ThenBy(c => c.Id).LastOrDefault()?.PrecoKg;

    /// <summary>O que o lote come por dia, em reais (com o preço da última compra de cada produto; sem preço, fora da conta).</summary>
    private static decimal? CustoPorDia(EntradasAutonomia e, Guid loteId, DateOnly hoje)
    {
        var emUso = e.Consumos.Where(c => c.LoteId == loteId && c.Ate is null && c.Desde <= hoje).ToList();
        if (emUso.Count == 0) return 0;
        return Math.Round(emUso.Sum(c => c.KgDiaPorAnimal * c.Animais * (PrecoDe(e, c.Produto) ?? 0)), 2);
    }

    /// <summary>
    /// Receita de vender os animais daqui a tantos dias: pela arroba (peso vivo ÷ kg por arroba × preço) ou pela cabeça. Faixa:
    /// de nenhum ganho até o ganho das últimas pesagens (na seca o ganho cai). Nula sem peso (pela arroba) e sem preço.
    /// </summary>
    private Faixa? Receita(LoteBebendo lote, int animais, decimal? precoArroba, decimal? precoCabeca, DateOnly hoje, int dias)
    {
        if (precoCabeca is { } cabeca) return new Faixa(animais * cabeca, animais * cabeca);
        if (precoArroba is not { } arroba || lote.PesoKg is not { } peso) return null;
        var desdeAPesagem = lote.DataPeso is { } d ? Math.Clamp(hoje.DayNumber - d.DayNumber, 0, ServicoRepresa.DiasMaximosDeGanho) : 0;
        var ganho = lote.GanhoKgDia is > 0 ? lote.GanhoKgDia.Value : 0;
        var pesoHoje = peso + ganho * desdeAPesagem;
        var pesoDepois = peso + ganho * Math.Min(desdeAPesagem + dias, ServicoRepresa.DiasMaximosDeGanho);
        decimal Valor(decimal kg) => Math.Round(animais * kg / gado.KgPorArroba * arroba, 2);
        return new Faixa(Valor(pesoHoje), Valor(pesoDepois));
    }

    private static Faixa Arredondar(Faixa f) => new(Math.Round(f.De, 0), Math.Round(f.Ate, 0));
}
