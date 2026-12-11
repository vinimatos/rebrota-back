using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// "Quanto o lote vai dar" e "É uma boa compra?", sem banco e sem tela. Do peso de agora e do ganho por dia, quando o
/// lote chega em cada fase (recria até a meta da recria, engorda até o peso de venda). Somando a compra, o suplemento, o
/// custo da fazenda por cabeça em cada mês e as despesas do lote: o preço de equilíbrio da arroba (o que empata) e, com
/// o preço, o lucro ou o prejuízo. Para quem vai comprar: até quanto pagar por cabeça para empatar numa arroba.
/// Arroba é a do produtor: peso vivo ÷ <see cref="ConfiguracaoGado.KgPorArroba"/> (30 kg). Não entram mortes, frete e
/// impostos da venda (a tela diz isso no "Como funciona").
/// </summary>
public sealed class ServicoResultadoDoLote(Frases frases, ConfiguracaoGado configuracao)
{
    /// <summary>Resultado até esta porcentagem do custo, para cima ou para baixo, é empate.</summary>
    public const decimal FaixaEmpatePct = 2m;

    /// <summary>Metas sugeridas no formulário (o produtor muda): recria até 15 arrobas, venda com 18.</summary>
    public const decimal MetaRecriaPadrao = 15m;
    public const decimal MetaVendaPadrao = 18m;

    /// <summary>Mais do que isso à frente, a conta não serve (ganho muito baixo): sem projeção.</summary>
    public const int DiasMaximos = 365 * 5;

    private FrasesResultadoLote Textos => frases.ResultadoLote;

    public decimal KgPorArroba => configuracao.KgPorArroba;

    /// <summary>Arrobas do produtor de um peso vivo (210 kg = 7 arrobas).</summary>
    public decimal Arrobas(decimal pesoKg) => pesoKg / configuracao.KgPorArroba;

    /// <summary>
    /// A cotação que vende o lote no fim: vaca e novilha pelas delas; boi, touro, garrote, bezerro (que vai virar boi) e lote
    /// misto pelo boi gordo. Cabras e ovelhas não têm essa conta: nulo.
    /// </summary>
    public static CategoriaCotacao? CotacaoDaVenda(CategoriaLote categoria) => categoria switch
    {
        CategoriaLote.Vaca => CategoriaCotacao.VacaGorda,
        CategoriaLote.Novilha => CategoriaCotacao.NovilhaGorda,
        _ when categoria.Especie() == Especie.Bovino || categoria is CategoriaLote.Misto or CategoriaLote.Outro => CategoriaCotacao.BoiGordo,
        _ => null,
    };

    /// <summary>A conta serve para o lote: de corte, de gado (vaca e novilha também) e ativo.</summary>
    public static bool ServePara(Lote lote) => lote.Ativo && lote.Finalidade == FinalidadeLote.Corte && CotacaoDaVenda(lote.Categoria) is not null;

    /// <summary>
    /// A conta do lote até a venda. Nula sem ganho por dia para a fase que falta (nem informado nem das pesagens), sem
    /// animais ou quando o lote levaria mais de <see cref="DiasMaximos"/> para chegar.
    /// </summary>
    public ResultadoDoLote? Calcular(EntradaResultado e, DateOnly hoje)
    {
        if (e.Animais <= 0 || e.MetaVendaArrobas <= 0) return null;
        var kgVenda = e.MetaVendaArrobas * KgPorArroba;
        var kgRecria = e.MetaRecriaArrobas is { } mr && mr < e.MetaVendaArrobas ? mr * KgPorArroba : (decimal?)null;
        var ganhoRecria = e.GanhoRecria ?? e.GanhoMedido ?? e.GanhoEngorda;
        var ganhoEngorda = e.GanhoEngorda ?? e.GanhoMedido ?? e.GanhoRecria;
        var origem = (e.GanhoRecria ?? e.GanhoEngorda) is null ? OrigemGanho.Pesagens : OrigemGanho.Informado;

        // A projeção parte do peso conhecido mais novo, no dia dele
        var fases = new List<FaseProjetada>();
        var (peso, dia) = (e.PesoKg, e.DataPeso);
        if (kgRecria is { } alvoRecria && peso < alvoRecria)
        {
            if (ganhoRecria is not > 0) return null;
            var dias = (int)Math.Ceiling((alvoRecria - peso) / ganhoRecria.Value);
            fases.Add(new(FaseDoLote.Recria, e.MetaRecriaArrobas!.Value, dia.AddDays(Math.Min(dias, DiasMaximos)), dias, ganhoRecria.Value));
            (peso, dia) = (alvoRecria, dia.AddDays(Math.Min(dias, DiasMaximos)));
        }
        if (peso < kgVenda)
        {
            if (ganhoEngorda is not > 0) return null;
            var dias = (int)Math.Ceiling((kgVenda - peso) / ganhoEngorda.Value);
            fases.Add(new(FaseDoLote.Engorda, e.MetaVendaArrobas, dia.AddDays(Math.Min(dias, DiasMaximos)), dias, ganhoEngorda.Value));
            dia = dia.AddDays(Math.Min(dias, DiasMaximos));
        }
        if (dia.DayNumber - hoje.DayNumber > DiasMaximos) return null;

        // Fase que já passou (o peso de agora é estimado) não conta como "agora"
        var venda = dia < hoje ? hoje : dia;
        var atual = fases.FirstOrDefault(f => f.Fim >= hoje)?.Fase ?? FaseDoLote.Pronto;
        var diasNaFazenda = Math.Max(0, venda.DayNumber - e.DataEntrada.DayNumber);
        var operacional = Math.Round(e.CustoMesCabeca * e.Animais * diasNaFazenda / 30m, 2, MidpointRounding.AwayFromZero);
        var arrobasCabeca = Math.Round(e.MetaVendaArrobas, 2);
        var arrobasLote = arrobasCabeca * e.Animais;
        // O que o lote come hoje, de hoje até a venda (o que já comeu está nas despesas e no estoque)
        var diasAteVender = Math.Max(0, venda.DayNumber - hoje.DayNumber);
        var suplemento = e.Suplemento + Math.Round(e.SuplementoDia * e.Animais * diasAteVender, 2, MidpointRounding.AwayFromZero);
        var custo = e.ValorCompra + suplemento + operacional + e.OutrosCustos;
        var equilibrio = Math.Round(custo / arrobasLote, 2, MidpointRounding.AwayFromZero);
        return new ResultadoDoLote(fases, atual, venda, diasAteVender,
            (int)Math.Round(diasNaFazenda / 30m, 0, MidpointRounding.AwayFromZero), arrobasCabeca, arrobasLote,
            e.ValorCompra, suplemento, operacional, e.OutrosCustos, equilibrio, e.Arroba, origem);
    }

    /// <summary>O ganho das pesagens abaixo desta parte da meta (em %) vira aviso; perto dela, a balança erra mais que a diferença.</summary>
    public const decimal GanhoAbaixoPct = 90m;

    /// <summary>A conta dos quilos a menos olha até estes dias à frente (três meses, como o produtor pensa).</summary>
    public const int DiasDoGanhoAbaixo = 90;

    /// <summary>
    /// O lote ganhando menos que a meta da fase de agora (a informada na conta), pelas pesagens: os quilos que deixa de
    /// ganhar nos próximos <see cref="DiasDoGanhoAbaixo"/> dias (até a venda) e quanto valem pela arroba de hoje, e, no
    /// ritmo das pesagens, quantos dias a mais até a venda e o custo desses dias. Nulo: sem meta informada para a fase,
    /// sem ganho das pesagens, ganho até <see cref="GanhoAbaixoPct"/> da meta ou o lote já no peso de vender. Com ele, a
    /// conta que vale (no cartão, no Rebanho e no Início) é a <see cref="GanhoAbaixoDaMeta.PelasPesagens"/>: o ganho de verdade.
    /// </summary>
    /// <param name="r">A conta com a meta (<see cref="Calcular"/> da mesma entrada).</param>
    public GanhoAbaixoDaMeta? GanhoAbaixo(EntradaResultado e, ResultadoDoLote r, DateOnly hoje)
    {
        if (r.FaseAtual == FaseDoLote.Pronto || e.GanhoMedido is not { } medido || medido <= 0) return null;
        var meta = r.FaseAtual == FaseDoLote.Recria ? e.GanhoRecria : e.GanhoEngorda;
        if (meta is not { } m || medido >= m * GanhoAbaixoPct / 100m) return null;

        var dias = Math.Min(DiasDoGanhoAbaixo, r.DiasAteVender);
        if (dias <= 0) return null;
        var kg = Math.Round((m - medido) * e.Animais * dias, 0, MidpointRounding.AwayFromZero);
        decimal? valor = e.Arroba is { } arroba ? Math.Round(kg / KgPorArroba * arroba, 2, MidpointRounding.AwayFromZero) : null;
        // A mesma conta com o ganho das pesagens na fase de agora (as outras fases seguem como estão)
        // (a origem do ganho passa a ser a das pesagens: é o ganho da fase de agora)
        var pelasPesagens = Calcular(r.FaseAtual == FaseDoLote.Recria ? e with { GanhoRecria = null } : e with { GanhoEngorda = null }, hoje)
            is { } medida ? medida with { OrigemGanho = OrigemGanho.Pesagens } : null;
        var diasAMais = pelasPesagens is null ? 0 : Math.Max(0, pelasPesagens.DataVenda.DayNumber - r.DataVenda.DayNumber);
        var custo = pelasPesagens is null ? 0 : Math.Max(0, pelasPesagens.CustoTotal - r.CustoTotal);
        return new(m, medido, e.Animais, dias, kg, valor, pelasPesagens?.DataVenda, diasAMais, custo, pelasPesagens);
    }

    /// <summary>
    /// O aviso do ganho abaixo da meta em palavras do produtor: "O lote ganha 550 g por dia nas pesagens, e a meta é 700 g.",
    /// os quilos a menos (com o valor) e a venda mais tarde (com o custo). Sem dinheiro para quem não vê as telas de dinheiro.
    /// </summary>
    public IReadOnlyList<string> FrasesGanhoAbaixo(GanhoAbaixoDaMeta g, DateOnly hoje, bool comDinheiro = true)
    {
        var t = Textos;
        var linhas = new List<string>
        {
            Preencher(t.AbaixoGanho, ("medido", ServicoSuplementoQuePaga.Consumo(g.Medido)), ("meta", ServicoSuplementoQuePaga.Consumo(g.Meta))),
            comDinheiro && g.ValorAMenos is { } valor
                ? Preencher(t.AbaixoKg, ("dias", g.Dias), ("kg", Numeros.Kg(g.KgAMenos)), ("valor", Cerca(valor)))
                : Preencher(t.AbaixoKgSemValor, ("dias", g.Dias), ("kg", Numeros.Kg(g.KgAMenos))),
        };
        if (g.VendaPeloMedido is { } venda && g.DiasAMais > 0)
            linhas.Add(comDinheiro && g.CustoAMais >= 1
                ? Preencher(t.AbaixoVenda, ("quando", Datas.Periodo(venda, hoje)), ("dias", g.DiasAMais), ("valor", Cerca(g.CustoAMais)))
                : Preencher(t.AbaixoVendaSemCusto, ("quando", Datas.Periodo(venda, hoje)), ("dias", g.DiasAMais)));
        return linhas;
    }

    /// <summary>O ganho abaixo da meta como ponto de "O que merece sua atenção?" (o link leva ao lote; só para quem vê dinheiro).</summary>
    public PontoDeAtencao PontoGanhoAbaixo(Guid loteId, string lote, GanhoAbaixoDaMeta g, DateOnly hoje)
    {
        var f = FrasesGanhoAbaixo(g, hoje);
        return new(RecursoAtencao.Rebanho, 2, loteId, lote, Textos.AbaixoRotulo, $"{f[0]} {f[1]}", Textos.AbaixoPorQue, Textos.AbaixoConferir, hoje,
            OrigemDado.Estimativa);
    }

    /// <summary>Um valor de estimativa, redondo: de 100 em 100 reais a partir de mil ("R$ 40.500"), de 10 em 10 abaixo.</summary>
    public static string Cerca(decimal valor)
    {
        var passo = Math.Abs(valor) >= 1000m ? 100m : 10m;
        return Numeros.ReaisRedondo(Math.Round(valor / passo, MidpointRounding.AwayFromZero) * passo);
    }

    /// <summary>
    /// Até quanto pagar por cabeça para empatar com a arroba a <paramref name="arroba"/>: o que cada animal vale na venda
    /// menos o que ele custa sem a compra (suplemento, custo da fazenda e despesas, por cabeça). Zero quando nem de graça
    /// empata.
    /// </summary>
    public static decimal PrecoMaximoPorCabeca(ResultadoDoLote r, decimal arroba, int animais)
    {
        if (animais <= 0) return 0;
        var semCompra = (r.CustoTotal - r.Compra) / animais;
        return Math.Max(0, Math.Round(arroba * r.ArrobasPorCabeca - semCompra, 2, MidpointRounding.AwayFromZero));
    }

    /// <summary>A faixa do empate: abaixo dela, prejuízo; acima, lucro.</summary>
    public static (decimal Abaixo, decimal Acima) FaixaDeEmpate(ResultadoDoLote r) =>
        (Math.Round(r.PrecoEquilibrio * (1 - FaixaEmpatePct / 100m), 0, MidpointRounding.AwayFromZero),
         Math.Round(r.PrecoEquilibrio * (1 + FaixaEmpatePct / 100m), 0, MidpointRounding.AwayFromZero));

    /// <summary>
    /// A soma dos lotes com o preço da arroba: o resultado e a situação (com a mesma faixa de empate, sobre o custo somado).
    /// Nula sem nenhum lote com resultado.
    /// </summary>
    public static (decimal Resultado, SituacaoResultado Situacao)? Somar(IEnumerable<ResultadoDoLote> resultados)
    {
        var comPreco = resultados.Where(r => r.Resultado is not null).ToList();
        if (comPreco.Count == 0) return null;
        var (resultado, custo) = (comPreco.Sum(r => r.Resultado!.Value), comPreco.Sum(r => r.CustoTotal));
        var situacao = Math.Abs(resultado) <= custo * FaixaEmpatePct / 100m ? SituacaoResultado.Empata
            : resultado > 0 ? SituacaoResultado.Lucro : SituacaoResultado.Prejuizo;
        return (resultado, situacao);
    }

    /// <summary>"Os lotes somam lucro de R$ 52.000 pela arroba de hoje" (o Início e o Rebanho).</summary>
    public string Total((decimal Resultado, SituacaoResultado Situacao) total) => total.Situacao switch
    {
        SituacaoResultado.Lucro => Preencher(Textos.InicioTotalLucro, ("valor", Numeros.ReaisRedondo(total.Resultado))),
        SituacaoResultado.Prejuizo => Preencher(Textos.InicioTotalPrejuizo, ("valor", Numeros.ReaisRedondo(-total.Resultado))),
        _ => Textos.InicioTotalEmpata,
    };

    // ---------------------------------------------------------------------------------------------------- frases

    /// <summary>"Lucro de R$ 17.400", "Prejuízo de R$ 3.200", "Empata"; sem preço, nulo.</summary>
    public string? Manchete(ResultadoDoLote r) => r.Situacao switch
    {
        SituacaoResultado.Lucro => Preencher(Textos.Lucro, ("valor", Numeros.ReaisRedondo(r.Resultado!.Value))),
        SituacaoResultado.Prejuizo => Preencher(Textos.Prejuizo, ("valor", Numeros.ReaisRedondo(-r.Resultado!.Value))),
        SituacaoResultado.Empata => Textos.Empata,
        _ => null,
    };

    /// <summary>A linha curta do cartão do lote e do Início: "Lucro de R$ 32.000 · empata a R$ 241"; sem preço, só a arroba que empata.</summary>
    public string Resumo(ResultadoDoLote r) => Manchete(r) is { } manchete
        ? Preencher(Textos.Cartao, ("manchete", manchete), ("equilibrio", Numeros.ReaisRedondo(r.PrecoEquilibrio)))
        : Preencher(Textos.CartaoSemPreco, ("equilibrio", Numeros.ReaisRedondo(r.PrecoEquilibrio)));

    /// <summary>"pela arroba de hoje (R$ 310)" ou, com o preço que o produtor espera, "com a arroba a R$ 300".</summary>
    public string ComAArroba(decimal arroba, bool deHoje) =>
        Preencher(deHoje ? Textos.PelaArrobaHoje : Textos.ComAArroba, ("arroba", Numeros.ReaisRedondo(arroba)));

    /// <summary>"Empata com a arroba a R$ 278."</summary>
    public string Equilibrio(ResultadoDoLote r) => Preencher(Textos.Equilibrio, ("valor", Numeros.Reais(r.PrecoEquilibrio)));

    /// <summary>"Acima de R$ 284 a arroba é lucro; abaixo de R$ 272, prejuízo."</summary>
    public string Faixa(ResultadoDoLote r)
    {
        var (abaixo, acima) = FaixaDeEmpate(r);
        return Preencher(Textos.Faixa, ("acima", Numeros.ReaisRedondo(acima)), ("abaixo", Numeros.ReaisRedondo(abaixo)));
    }

    /// <summary>"Na recria", "Na engorda", "Pronto para vender".</summary>
    public string Fase(FaseDoLote fase) => fase switch
    {
        FaseDoLote.Recria => Textos.NaRecria,
        FaseDoLote.Engorda => Textos.NaEngorda,
        _ => Textos.Pronto,
    };

    /// <summary>Uma linha por fase que falta: "Recria até 15 arrobas: o fim de março de 2027".</summary>
    public IReadOnlyList<string> Fases(ResultadoDoLote r, DateOnly hoje)
    {
        if (r.Fases.Count == 0 || r.FaseAtual == FaseDoLote.Pronto)
            return [Preencher(Textos.JaNoPeso, ("arrobas", Numeros.UmaCasa(r.ArrobasPorCabeca)))];
        return [.. r.Fases.Where(f => f.Fim >= hoje).Select(f => Preencher(f.Fase == FaseDoLote.Recria ? Textos.FaseRecria : Textos.FaseVenda,
            ("arrobas", Numeros.UmaCasa(f.AteArrobas)), ("quando", Datas.Periodo(f.Fim, hoje))))];
    }

    /// <summary>"Vende com 18 arrobas no fim de junho de 2027": a linha curta do cartão e do Início.</summary>
    public string Venda(ResultadoDoLote r, DateOnly hoje) => r.FaseAtual == FaseDoLote.Pronto
        ? Preencher(Textos.JaNoPeso, ("arrobas", Numeros.UmaCasa(r.ArrobasPorCabeca)))
        : Preencher(Textos.VendeEm, ("arrobas", Numeros.UmaCasa(r.ArrobasPorCabeca)), ("quando", Datas.Periodo(r.DataVenda, hoje)));

    /// <summary>O custo separado, para o "Ver mais": (rótulo, valor). Só as partes que entram.</summary>
    public IReadOnlyList<(string Rotulo, string Valor)> Custos(ResultadoDoLote r)
    {
        var linhas = new List<(string, string)> { (Textos.Compra, Numeros.Reais(r.Compra)) };
        if (r.Suplemento > 0) linhas.Add((Textos.Suplemento, Numeros.Reais(r.Suplemento)));
        if (r.Operacional > 0) linhas.Add((Preencher(Textos.CustoFazenda, ("meses", r.Meses)), Numeros.Reais(r.Operacional)));
        if (r.Outros > 0) linhas.Add((Textos.DespesasLancadas, Numeros.Reais(r.Outros)));
        linhas.Add((Textos.Total, Numeros.Reais(r.CustoTotal)));
        return linhas;
    }

    /// <summary>De onde veio cada número que o produtor não digitou agora: o ganho, o custo da fazenda e o suplemento.</summary>
    public IReadOnlyList<string> DeOndeVeio(ResultadoDoLote r, decimal custoMesCabeca, OrigemCustoFazenda origemCusto, bool comSuplemento,
        decimal suplementoDia = 0)
    {
        var ganhos = r.Fases.Select(f => f.GanhoDia).Distinct().ToList();
        var ganho = ganhos.Count == 0 ? null : string.Join(" e ", ganhos.Select(g => Numeros.Kg(Math.Round(g, 2))));
        var linhas = new List<string>();
        if (ganho is not null)
            linhas.Add(Preencher(r.OrigemGanho == OrigemGanho.Pesagens ? Textos.GanhoDasPesagens : Textos.GanhoInformado, ("ganho", ganho)));
        linhas.Add(origemCusto switch
        {
            OrigemCustoFazenda.CustosFixos => Preencher(Textos.CustoDosFixos, ("valor", Numeros.Reais(custoMesCabeca))),
            OrigemCustoFazenda.Informado => Preencher(Textos.CustoInformado, ("valor", Numeros.Reais(custoMesCabeca))),
            _ => Textos.SemCustoFazenda,
        });
        if (suplementoDia > 0) linhas.Add(Preencher(Textos.SuplementoDoLote, ("valor", Numeros.Reais(suplementoDia))));
        else if (!comSuplemento) linhas.Add(Textos.SemSuplemento);
        return linhas;
    }

    /// <summary>"Como funciona", com os kg por arroba da fazenda.</summary>
    public string ComoFunciona => Preencher(Textos.ComoFunciona, ("kg", Numeros.UmaCasa(KgPorArroba)), ("pct", Numeros.UmaCasa(FaixaEmpatePct)));

    // ---------------------------------------------------------------------------------------------------- validação

    /// <summary>
    /// O formulário da conta do lote (e da calculadora): erros por campo. <paramref name="animais"/> e <paramref name="valor"/>
    /// são os da compra; as metas em arrobas; os ganhos em kg por dia; suplemento e custo em reais.
    /// </summary>
    public Dictionary<string, string> Validar(decimal? animais, decimal? valor, decimal? pesoKg, DateOnly? data, decimal? metaRecria, decimal? metaVenda,
        decimal? ganhoRecria, decimal? ganhoEngorda, decimal? suplemento, decimal? custoMes, DateOnly hoje, bool exigeData = true)
    {
        var t = Textos;
        var erros = new Dictionary<string, string>();
        if (animais is null or < 1 or > 100_000 || animais != Math.Floor(animais.Value)) erros["Animais"] = t.ErroAnimais;
        if (valor is null or <= 0 or > 1_000_000_000) erros["Valor"] = t.ErroValor;
        if (pesoKg is null or < 20 or > 1500) erros["Peso"] = t.ErroPeso;
        if (exigeData && data is null) erros["Data"] = t.ErroData;
        else if (exigeData && data > hoje) erros["Data"] = t.ErroDataFutura;
        if (metaVenda is null or < 1 or > 60) erros["MetaVenda"] = t.ErroMetaVenda;
        else if (pesoKg is { } p && metaVenda * KgPorArroba <= p && !erros.ContainsKey("Peso")) erros["MetaVenda"] = t.ErroMetaAbaixo;
        if (metaRecria is { } mr && (mr < 1 || (metaVenda is { } mv && mr >= mv))) erros["MetaRecria"] = t.ErroMetaRecria;
        if (ganhoRecria is { } gr && (gr <= 0 || gr > 3)) erros["GanhoRecria"] = t.ErroGanho;
        if (ganhoEngorda is { } ge && (ge <= 0 || ge > 3)) erros["GanhoEngorda"] = t.ErroGanho;
        if (suplemento is { } s && (s < 0 || s > 1_000_000_000)) erros["Suplemento"] = t.ErroValor;
        if (custoMes is { } c && (c < 0 || c > 100_000)) erros["CustoMes"] = t.ErroCusto;
        return erros;
    }
}
