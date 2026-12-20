using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Uma represa com o que a conta da água precisa: a profundidade (se informada) e as fotos do espelho.</summary>
/// <param name="Produtor">Represa que o satélite não vê (cadastrada pelo produtor ou coberta de plantas): a água vem do nível informado.</param>
public sealed record RepresaParaConta(Guid Id, string Nome, double? ProfundidadeM, IReadOnlyList<LeituraAgua> Leituras,
    InformacaoDoProdutor? Produtor = null);

/// <summary>
/// Um lote ativo com onde bebe (represa ou estrutura), a reserva (para onde vai quando a principal acaba) e o peso e o
/// ganho para a conta do consumo. <paramref name="Outras"/>: as outras águas onde ele também bebe hoje; o que ele bebe se
/// divide em partes iguais entre todas.
/// </summary>
public sealed record LoteNaConta(LoteBebendo Lote, Guid? RepresaId, long? EstruturaId, Guid? ReservaRepresaId = null, long? ReservaEstruturaId = null,
    IReadOnlyList<FonteDoLote>? Outras = null)
{
    /// <summary>Todas as águas onde o lote bebe hoje, a principal primeiro.</summary>
    public IReadOnlyList<FonteDoLote> Fontes =>
        [.. new[] { new FonteDoLote(RepresaId, EstruturaId) }.Concat(Outras ?? []).Where(f => !f.Vazia).Distinct()];

    public bool BebeEm(Guid? represa, long? estrutura) =>
        Fontes.Any(f => (represa is not null && f.Represa == represa) || (estrutura is not null && f.Estrutura == estrutura));

    /// <summary>O lote como entra na conta de uma das águas dele: com a parte que sai dela.</summary>
    public LoteBebendo NaFonte => Fontes.Count <= 1 ? Lote : Lote with { Parte = 1m / Fontes.Count };

    /// <summary>
    /// Só as águas que valem para a conta (a fonte cancelada ou a represa que não conta mais sai), para dividir o que o
    /// lote bebe só entre elas. Lote de uma água só, ou sem nenhuma que valha, fica como está.
    /// </summary>
    public LoteNaConta SoAs(Func<FonteDoLote, bool> valendo)
    {
        if (Outras is not { Count: > 0 }) return this;
        var fontes = Fontes.Where(valendo).ToList();
        if (fontes.Count == 0) return this;
        return this with { RepresaId = fontes[0].Represa, EstruturaId = fontes[0].Estrutura, Outras = [.. fontes.Skip(1)] };
    }

    /// <summary>As mesmas águas, com <paramref name="de"/> trocada por <paramref name="para"/> (sem repetir).</summary>
    public LoteNaConta Trocar(FonteDoLote de, FonteDoLote para)
    {
        var fontes = Fontes.Select(f => f == de ? para : f).Where(f => !f.Vazia).Distinct().ToList();
        var principal = fontes.Count > 0 ? fontes[0] : default;
        return this with { RepresaId = principal.Represa, EstruturaId = principal.Estrutura, Outras = [.. fontes.Skip(1)] };
    }
}

/// <summary>
/// Tudo o que a autonomia da fazenda usa, como está no banco: o estoque (compras, contagens, saídas e o que cada lote
/// come), as represas, as fontes de água da manutenção e os lotes. O simulador (Entrega 5) muda uma cópia disto e
/// refaz a mesma conta.
/// </summary>
/// <param name="DemandaKgSecoDia">Quanto o rebanho no pasto come por dia, pesado seco (a demanda da lotação): para os dias da
/// comida guardada que nenhum lote come ainda. Zero: sem lote com peso.</param>
/// <param name="MateriaSeca">A matéria seca (% do peso natural) por código do catálogo dos alimentos, como na lotação.</param>
/// <param name="SoPasto">Os lotes que o produtor disse que estão só no pasto: não entram no "falta lançar".</param>
/// <param name="Trocas">As trocas de comida combinadas (<see cref="ServicoComidaDoLote"/>): os dias do suplemento com o lote que vai começar.</param>
public sealed record EntradasAutonomia(Guid FazendaId, DateOnly Hoje,
    IReadOnlyList<CompraRacao> Compras, IReadOnlyList<ContagemRacao> Contagens, IReadOnlyList<ConsumoRacao> Consumos, IReadOnlyList<SaidaRacao> Saidas,
    IReadOnlyList<RepresaParaConta> Represas, IReadOnlyList<Estrutura> Estruturas, IReadOnlyList<LoteNaConta> Lotes,
    IReadOnlyList<ReservaNoCampo>? Reservas = null, IReadOnlyDictionary<long, double>? EntradaLitrosDia = null,
    decimal DemandaKgSecoDia = 0, IReadOnlyDictionary<string, decimal>? MateriaSeca = null, IReadOnlySet<Guid>? SoPasto = null,
    IReadOnlyList<TrocaDeComida>? Trocas = null);

public static class ContaDaAutonomia
{
    /// <summary>
    /// Faz a conta da autonomia com as regras de sempre: o estoque (ServicoEstoque), a água das represas (ServicoRepresa)
    /// e a das fontes informadas, com o rebanho de hoje e o ganho de peso das últimas pesagens.
    /// </summary>
    public static AutonomiaDaFazenda Montar(this ServicoAutonomia regra, EntradasAutonomia e, ServicoEstoque estoque, ServicoRepresa agua)
    {
        var situacaoEstoque = estoque.Calcular(e.Compras, e.Contagens, e.Consumos, e.Hoje, e.Saidas);
        var (represas, fontes, reservaDe) = AguaComReserva.Agua(regra, e, agua);
        // O lote que come algo lançado (comida de volume ou suplemento, como o proteinado no pasto) já disse o que come
        var comComida = e.Consumos.Where(c => c.Ate is null && c.Desde <= e.Hoje).Select(c => c.LoteId).ToHashSet();
        var semComida = e.Lotes.Where(l => !comComida.Contains(l.Lote.Id) && e.SoPasto?.Contains(l.Lote.Id) != true).Select(l => l.Lote.Nome).ToList();
        var represasAtivas = e.Represas.Select(r => r.Id).ToHashSet();
        var fontesAtivas = fontes.Select(f => f.Estrutura.Id).ToHashSet();
        var semAgua = e.Lotes.Where(l => !l.Fontes.Any(f => (f.Represa is { } r && represasAtivas.Contains(r)) || (f.Estrutura is { } s && fontesAtivas.Contains(s))))
            .Select(l => l.Lote.Nome).ToList();
        var todos = e.Lotes.Select(l => l.Lote).ToList();
        var hojeM3 = agua.ConsumoM3Dia(todos);
        double Fator(int dias) => hojeM3 <= 0 ? 1 : agua.ConsumoM3Dia(todos, e.Hoje.AddDays(dias)) / hojeM3;
        var conta = regra.Calcular(e.FazendaId, situacaoEstoque, represas, fontes, semComida, semAgua, Fator,
            (lotes, dia) => agua.ConsumoM3Dia(lotes, dia) * 1000, e.Hoje, reservaDe, FaltaEstoque(regra, e, situacaoEstoque));
        var noCampo = (e.Reservas ?? []).GroupBy(r => r.Produto.Chave).ToDictionary(g => g.Key, g => g.Sum(r => r.RestaKg));
        var lotes = e.Lotes.GroupBy(l => l.Lote.Id).ToDictionary(g => g.Key, g => (g.First().Lote.Nome, g.First().Lote.Quantidade));
        conta = conta with
        {
            Guardadas = Guardadas(e, situacaoEstoque, noCampo),
            Trocas = ServicoComidaDoLote.Projecoes(situacaoEstoque, e.Consumos, e.Trocas ?? [], lotes, e.Hoje, Fator),
        };
        // A palma e a capineira que ainda estão no campo entram na conta junto com o estoque: a linha diz quanto é do campo
        if (noCampo.Count == 0) return conta;
        FonteDaFazenda Anotar(FonteDaFazenda f) =>
            f.Tipo == TipoFonte.Comida && noCampo.FirstOrDefault(n => string.Equals(new ProdutoRacao(n.Key.Item1, null).NomeNaTela, f.Nome,
                StringComparison.OrdinalIgnoreCase)) is { Value: > 0 } achada
                ? f with { Nota = $"Inclui {Numeros.Kg(Math.Round(achada.Value))} ainda no campo (a sua estimativa)." }
                : f;
        return conta with
        {
            Fontes = [.. conta.Fontes.Select(Anotar)],
            Comida = conta.Comida is { } c ? Anotar(c) : null,
        };
    }

    /// <summary>
    /// O que os lotes comem hoje e o estoque não tem (nem compra, nem contagem, ou com outro nome): sem isso a conta não
    /// desconta nada e a comida fica de fora. Um item por produto, com os lotes que comem.
    /// </summary>
    private static List<string> FaltaEstoque(ServicoAutonomia regra, EntradasAutonomia e, IReadOnlyList<SituacaoEstoque> estoque)
    {
        var noEstoque = estoque.Select(s => s.Produto).ToList();
        var chaves = noEstoque.Select(p => p.Chave).ToHashSet();
        var nomes = e.Lotes.GroupBy(l => l.Lote.Id).ToDictionary(g => g.Key, g => g.First().Lote.Nome);
        return [.. e.Consumos
            .Where(c => c.LoteId is { } lote && nomes.ContainsKey(lote) && c.Ate is null && c.Desde <= e.Hoje && !chaves.Contains(c.Produto.Chave))
            .GroupBy(c => c.Produto.Chave)
            .Select(g => regra.FaltaEstoque(g.First().Produto, [.. g.Select(c => nomes[c.LoteId!.Value]).Distinct()],
                ServicoEstoque.Parecidos(g.First().Produto, noEstoque)))];
    }

    /// <summary>
    /// A comida de volume com saldo que nenhum lote come hoje (o silo fechado para o pico da seca), com os dias que daria
    /// ao rebanho no pasto se ele comesse só ela: kg × matéria seca ÷ o que o rebanho come seco por dia, a conta da lotação.
    /// </summary>
    private static List<ComidaGuardada> Guardadas(EntradasAutonomia e, IReadOnlyList<SituacaoEstoque> estoque,
        IReadOnlyDictionary<(TipoSuplemento, string), decimal> noCampo) =>
        [.. estoque.Where(s => ServicoAutonomia.EhVolume(s.Produto.Tipo) && s.ConsumoKgDia <= 0 && s.SaldoKg > 0)
            .Select(s =>
            {
                var ms = ServicoAjusteLotacao.CodigoDaMateriaSeca(s.Produto.Tipo) is { } codigo && e.MateriaSeca?.GetValueOrDefault(codigo) is > 0 and var pct
                    ? pct : (decimal?)null;
                var dias = ms is { } m && e.DemandaKgSecoDia > 0 ? ServicoAjusteLotacao.DiasAMais(s.SaldoKg, m, e.DemandaKgSecoDia) : 0;
                return new ComidaGuardada(s.Produto.NomeNaTela, s.SaldoKg, dias > 0 ? dias : null,
                    Math.Min(s.SaldoKg, noCampo.GetValueOrDefault(s.Produto.Chave)), ms is not null && e.DemandaKgSecoDia <= 0, s.Produto.Tipo);
            })
            .OrderByDescending(g => g.Kg)];
}

public static class AguaComReserva
{
    /// <summary>
    /// A água das represas e das fontes com as reservas: primeiro, até quando cada fonte principal dá com os lotes dela;
    /// depois, cada reserva de novo, recebendo os lotes no dia em que a principal deles acaba (a data mais cedo). Uma
    /// reserva que também acaba não passa os lotes adiante (uma reserva por lote). A frase "quando acabar, vão para..."
    /// só vale para a fonte que acaba e cujos lotes têm todos reserva.
    /// </summary>
    internal static (List<SituacaoRepresa> Represas, List<FonteDeAgua> Fontes, Func<Guid?, long?, string?> ReservaDe) Agua(
        ServicoAutonomia regra, EntradasAutonomia e, ServicoRepresa agua)
    {
        var represasPorId = e.Represas.ToDictionary(r => r.Id);
        var estruturas = e.Estruturas.Where(s => s.Tipo.FonteDeAgua()).ToDictionary(s => s.Id);
        // O lote de várias águas divide o que bebe só entre as que valem
        e = e with { Lotes = [.. e.Lotes.Select(l => l.SoAs(f =>
            (f.Represa is { } r && represasPorId.ContainsKey(r)) || (f.Estrutura is { } s && estruturas.ContainsKey(s))))] };
        string? NomeDaReserva(LoteNaConta l) =>
            l.ReservaRepresaId is { } r && !l.BebeEm(r, null) && represasPorId.TryGetValue(r, out var represa) ? represa.Nome
            : l.ReservaEstruturaId is { } s && !l.BebeEm(null, s) && estruturas.TryGetValue(s, out var estrutura) ? estrutura.Nome
            : null;

        // O lote que bebe em mais de uma água entra em cada uma com a parte dele
        List<SituacaoRepresa> Represas(ILookup<Guid, LoteChegando> chegam) => [.. e.Represas.Select(r => agua.Avaliar(r.Id, r.Nome, r.ProfundidadeM,
            r.Leituras, [.. e.Lotes.Where(l => l.BebeEm(r.Id, null)).Select(l => l.NaFonte)], e.Hoje, chegam: [.. chegam[r.Id]], produtor: r.Produtor))];
        List<FonteDeAgua> Fontes(ILookup<long, LoteChegando> chegam) => [.. estruturas.Values.Select(s => new FonteDeAgua(s,
            [.. e.Lotes.Where(l => l.BebeEm(null, s.Id)).Select(l => l.NaFonte)], [.. chegam[s.Id]],
            e.EntradaLitrosDia?.GetValueOrDefault(s.Id) ?? 0))];

        var semNinguem = Array.Empty<(Guid, LoteChegando)>().ToLookup(x => x.Item1, x => x.Item2);
        var represas = Represas(semNinguem);
        var fontes = Fontes(Array.Empty<(long, LoteChegando)>().ToLookup(x => x.Item1, x => x.Item2));
        var comReserva = e.Lotes.Where(l => NomeDaReserva(l) is not null).ToList();
        if (comReserva.Count == 0) return (represas, fontes, (_, _) => null);

        // Primeira passada: quando cada fonte principal acaba (nulo: não acaba, não tem dado ou passa de dois anos)
        double Litros(IEnumerable<LoteBebendo> lotes, DateOnly? dia) => agua.ConsumoM3Dia(lotes, dia) * 1000;
        var primeira = regra.Calcular(e.FazendaId, [], represas, fontes, [], [], _ => 1, Litros, e.Hoje);
        DateOnly? FimDa(FonteDoLote f) =>
            f.Represa is { } r ? represas.FirstOrDefault(x => x.AreaId == r)?.AteDe
            : f.Estrutura is { } s ? primeira.Fontes.FirstOrDefault(x => x.Link == ServicoAutonomia.LinkDaEstrutura(e.FazendaId, s))?.De
            : null;
        // Com mais de uma água, o lote só vai para a reserva quando todas acabam (a que acaba por último)
        DateOnly? FimDaPrincipal(LoteNaConta l) =>
            l.Fontes.Select(FimDa).ToList() is { Count: > 0 } fins && fins.All(f => f is not null) ? fins.Max() : null;

        var chegando = comReserva.Select(l => (Lote: l, Fim: FimDaPrincipal(l))).Where(x => x.Fim is not null).ToList();
        if (chegando.Count == 0) return (represas, fontes, (_, _) => null);
        var naRepresa = chegando.Where(x => x.Lote.ReservaRepresaId is not null)
            .ToLookup(x => x.Lote.ReservaRepresaId!.Value, x => new LoteChegando(x.Lote.Lote, x.Fim!.Value));
        var naEstrutura = chegando.Where(x => x.Lote.ReservaEstruturaId is not null)
            .ToLookup(x => x.Lote.ReservaEstruturaId!.Value, x => new LoteChegando(x.Lote.Lote, x.Fim!.Value));
        var vaoEmbora = chegando.Select(x => x.Lote).ToList();

        string? ReservaDe(Guid? represa, long? estrutura)
        {
            var daqui = e.Lotes.Where(l => l.BebeEm(represa, estrutura)).ToList();
            // Só quando esta é a última água de cada lote daqui a acabar: antes, o lote ainda bebe nas outras
            var fimDaqui = FimDa(new FonteDoLote(represa, estrutura));
            if (daqui.Count == 0 || daqui.Any(l => !vaoEmbora.Contains(l) || FimDaPrincipal(l) != fimDaqui)) return null;
            return Frases.Preencher(regra.Textos.VaiParaReserva, ("lotes", string.Join(", ", daqui.Select(l => l.Lote.Nome))),
                ("reserva", string.Join(", ", daqui.Select(NomeDaReserva).Distinct())));
        }
        return (Represas(naRepresa), Fontes(naEstrutura), ReservaDe);
    }
}

/// <summary>Se a fonte secar: os lotes que bebem nela e quanto cada outra fonte aguentaria recebendo esses lotes.</summary>
public sealed record SeAFonteSecar(string Fonte, IReadOnlyList<string> Lotes, int Animais, IReadOnlyList<FonteDaFazenda> Alternativas);

public static class FonteSecando
{
    /// <summary>
    /// Para cada fonte de água com gado: se ela secar, os lotes que ficam sem água e, para cada outra fonte (represa vista pelo
    /// satélite ou fonte da manutenção), até quando ela daria com esses lotes a mais. A mesma conta da autonomia.
    /// </summary>
    public static IReadOnlyList<SeAFonteSecar> SeSecar(this ServicoAutonomia regra, EntradasAutonomia e, ServicoEstoque estoque, ServicoRepresa agua)
    {
        var fontes = e.Represas.Select(r => (Represa: (Guid?)r.Id, Estrutura: (long?)null, r.Nome))
            .Concat(e.Estruturas.Where(s => s.Tipo.FonteDeAgua()).Select(s => (Represa: (Guid?)null, Estrutura: (long?)s.Id, s.Nome))).ToList();
        var lista = new List<SeAFonteSecar>();
        foreach (var fonte in fontes)
        {
            bool BebeAqui(LoteNaConta l) => l.BebeEm(fonte.Represa, fonte.Estrutura);
            var afetados = e.Lotes.Where(BebeAqui).ToList();
            if (afetados.Count == 0) continue;
            var alternativas = new List<FonteDaFazenda>();
            foreach (var outra in fontes.Where(o => o != fonte))
            {
                // Os lotes daqui passam a beber na outra no lugar desta (os que já bebiam nas duas ficam só na outra)
                var mudados = e.Lotes.Select(l => BebeAqui(l)
                    ? l.Trocar(new FonteDoLote(fonte.Represa, fonte.Estrutura), new FonteDoLote(outra.Represa, outra.Estrutura)) : l).ToList();
                var conta = regra.Montar(e with { Lotes = mudados }, estoque, agua);
                if (conta.Fontes.FirstOrDefault(f => f.Tipo == TipoFonte.Agua && f.Nome == outra.Nome) is { } resultado) alternativas.Add(resultado);
            }
            lista.Add(new(fonte.Nome, [.. afetados.Select(l => l.Lote.Nome)], afetados.Sum(l => l.Lote.Quantidade),
                [.. alternativas.OrderByDescending(a => a.NaoAcaba).ThenByDescending(a => a.De ?? DateOnly.MaxValue)]));
        }
        return lista;
    }
}
