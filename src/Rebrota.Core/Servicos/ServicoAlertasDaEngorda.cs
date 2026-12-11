using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

public enum TipoAlertaEngorda { Agua, Comida, Margem, Ganho }

/// <summary>Um alerta da engorda em andamento, em palavras do produtor: o que foi visto e o que vale conferir.</summary>
/// <param name="Grave">Vai para o topo de "O que merece sua atenção?" (a água que acaba sempre é grave).</param>
/// <param name="Fonte">A fonte de água do alerta da água (para não repetir o ponto da autonomia da mesma fonte).</param>
public sealed record AlertaDaEngorda(TipoAlertaEngorda Tipo, bool Grave, string Frase, string Conferir, string? Fonte = null);

/// <summary>Os alertas da engorda e o que o técnico confere da conta (sem sigla só na parte do produtor).</summary>
public sealed record AlertasDaEngorda(IReadOnlyList<AlertaDaEngorda> Alertas, IReadOnlyList<string> Tecnico)
{
    public static readonly AlertasDaEngorda Nenhum = new([], []);
}

/// <summary>
/// Os alertas da engorda em andamento, sem banco (documento: "Riscos e alertas"):
/// <list type="bullet">
/// <item>Falta de água: a fonte onde o lote bebe (a do curral, ou a reserva quando a principal acaba antes) dá para
/// menos de <c>agua_dias_alerta</c> dias, pela conta da autonomia (sempre grave: gado preso não tem outra água).</item>
/// <item>Falta de comida: algum produto do estoque usado na dieta acaba antes da saída, contando o que a engorda come
/// em cada dia até lá (as fases do plano no peso do dia) e o que os outros lotes comem hoje; grave quando acaba em
/// menos de <c>estoque_dias_grave</c> dias.</item>
/// <item>Margem negativa: o preço da arroba de hoje abaixo do preço que empata a engorda (o da conta refeita com o ganho
/// medido); grave quando fica mais de <c>margem_grave_pct</c> abaixo.</item>
/// <item>Ganho abaixo do plano: as pesagens mostram menos que <c>gmd_alerta_pct</c> do planejado; o alerta diz o que
/// isso custa (os dias a mais no curral com as diárias, ou os quilos a menos no dia da saída com o valor), sem o
/// dinheiro para quem não vê as telas de dinheiro (<see cref="ServicoGanhoDoCiclo.Atraso"/>).</item>
/// </list>
/// </summary>
public static class ServicoAlertasDaEngorda
{
    /// <summary>A fonte de água do lote na conta da autonomia; quando a principal acaba e o lote tem reserva, a reserva.</summary>
    public static FonteDaFazenda? AguaDoLote(AutonomiaDaFazenda autonomia, EntradasAutonomia entradas, Guid loteId)
    {
        if (entradas.Lotes.FirstOrDefault(l => l.Lote.Id == loteId) is not { } lote) return null;
        FonteDaFazenda? Achar(Guid? represa, long? estrutura)
        {
            var link = represa is { } r ? ServicoAutonomia.LinkDaRepresa(entradas.FazendaId, r)
                : estrutura is { } s ? ServicoAutonomia.LinkDaEstrutura(entradas.FazendaId, s) : null;
            return link is null ? null : autonomia.Fontes.FirstOrDefault(f => f.Tipo == TipoFonte.Agua && f.Link == link);
        }
        var principal = Achar(lote.RepresaId, lote.EstruturaId);
        return principal is { ComReserva: true } && Achar(lote.ReservaRepresaId, lote.ReservaEstruturaId) is { } reserva ? reserva : principal;
    }

    /// <param name="projecao">A conta da engorda (a refeita com o ganho medido, quando há).</param>
    /// <param name="agua">A fonte onde o lote bebe (<see cref="AguaDoLote"/>); nula: sem fonte marcada ou fora da conta.</param>
    /// <param name="estoque">O estoque de hoje já com o que as engordas comeram (<see cref="ServicoComidaDaEngorda.NoEstoque"/>).</param>
    /// <param name="consumos">Os consumos da mesma conta (para saber quanto os outros lotes comem por dia).</param>
    /// <param name="podeVerDinheiro">Falso para quem não vê as telas de dinheiro (o vaqueiro): sem o alerta do preço e sem reais no do ganho.</param>
    /// <param name="ganho">O ganho medido nas pesagens (nulo: sem o alerta do ganho).</param>
    /// <param name="planejada">A conta do plano, para comparar com a refeita no ganho medido.</param>
    public static AlertasDaEngorda Avaliar(EngordaNaConta engorda, ProjecaoCiclo projecao, string lote, FonteDaFazenda? agua,
        IReadOnlyList<SituacaoEstoque> estoque, IReadOnlyList<ConsumoRacao> consumos, IReadOnlyDictionary<long, ProdutoRacao> produtoDoAlimento,
        ParametrosConfinamento p, FrasesConfinamento t, DateOnly hoje, bool podeVerDinheiro = true, GanhoDoCiclo? ganho = null,
        ProjecaoCiclo? planejada = null)
    {
        if (!engorda.EmAndamento || engorda.Ciclo.Dados.LoteId is not { } loteId) return AlertasDaEngorda.Nenhum;
        var alertas = new List<AlertaDaEngorda>();
        var tecnico = new List<string>();

        // Água: a fonte do lote dá para menos dias que o limite
        if (agua is null)
            tecnico.Add("Água: o lote não tem fonte marcada (nem pelo curral): fora da conta.");
        else if (agua.NaoAcaba)
            tecnico.Add($"Água: {agua.Nome} não acaba na conta.");
        else if (agua.De is { } de)
        {
            var dias = de.DayNumber - hoje.DayNumber;
            tecnico.Add($"Água: {agua.Nome} dá de {Datas.PorExtenso(de, hoje)} a {Datas.PorExtenso(agua.Ate ?? de, hoje)} " +
                $"(alerta abaixo de {CatalogoParametros.Formatar(p.AguaDiasAlerta)} dias; {CatalogoParametros.Formatar(p.AguaLitrosCabecaDia)} L/cabeça/dia no curral).");
            if (dias < p.AguaDiasAlerta)
                alertas.Add(new(TipoAlertaEngorda.Agua, true, dias <= 0
                    ? Frases.Preencher(t.AlertaAguaAcabou, ("fonte", agua.Nome), ("lote", lote))
                    : Frases.Preencher(dias == 1 ? t.AlertaAguaUmDia : t.AlertaAgua, ("fonte", agua.Nome), ("dias", dias), ("data", Datas.PorExtenso(de, hoje)),
                        ("lote", lote)), t.AlertaAguaConferir, agua.Nome));
        }
        else tecnico.Add($"Água: {agua.Nome} {(agua.SemDado is null ? "dá para mais de um ano" : "sem dado para a conta")}.");

        // Comida: cada produto da dieta, dia a dia até a saída
        var alimentos = engorda.Fases.SelectMany(f => f.Itens).Select(i => i.Alimento).DistinctBy(a => a.Id).ToList();
        var semProduto = alimentos.Where(a => !produtoDoAlimento.ContainsKey(a.Id)).Select(a => a.Nome).ToList();
        if (semProduto.Count > 0)
            tecnico.Add($"Sem produto do estoque ligado (fora da conta da comida): {string.Join(", ", semProduto)}.");
        var futuro = ServicoComidaDaEngorda.Dias(engorda, p, engorda.Saida).Where(x => x.Dia >= hoje && !x.Lancado)
            .Select(x => (x.Dia, Kg: ServicoComidaDaEngorda.PorProduto(x.Itens, produtoDoAlimento).ToDictionary(g => g.Produto.Chave, g => g.Kg)))
            .ToDictionary(x => x.Dia, x => x.Kg);
        var faltam = new List<(string Nome, DateOnly Acaba, decimal FaltaKg)>();
        foreach (var produto in alimentos.Select(a => produtoDoAlimento.GetValueOrDefault(a.Id)).OfType<ProdutoRacao>().DistinctBy(x => x.Chave))
        {
            if (estoque.FirstOrDefault(s => s.Produto.Chave == produto.Chave) is not { } situacao)
            {
                tecnico.Add($"{produto.NomeNaTela}: sem compra nem contagem no estoque (fora da conta da comida).");
                continue;
            }
            var outros = consumos.Where(c => c.Produto.Chave == produto.Chave && c.LoteId != loteId && c.Ate is null && c.Desde <= hoje)
                .Sum(c => c.KgDiaPorAnimal * c.Animais);
            var resto = situacao.SaldoKg;
            var precisa = 0m;
            DateOnly? acaba = null;
            for (var dia = hoje; dia < engorda.Saida; dia = dia.AddDays(1))
            {
                var doDia = outros + (futuro.GetValueOrDefault(dia)?.GetValueOrDefault(produto.Chave) ?? 0m);
                precisa += doDia;
                if (acaba is null && resto - precisa < 0) acaba = dia;
            }
            tecnico.Add($"{produto.NomeNaTela}: {Numeros.Kg(situacao.SaldoKg)} no estoque; até a saída a engorda e os outros lotes comem " +
                $"{Numeros.Kg(Math.Round(precisa))}" + (acaba is { } a ? $": acaba em {Datas.PorExtenso(a, hoje)}." : ": dá até a saída."));
            if (acaba is { } fim) faltam.Add((produto.NomeNaTela, fim, Math.Ceiling((precisa - resto) / 10m) * 10m));
        }
        if (faltam.Count > 0)
        {
            var itens = faltam.OrderBy(f => f.Acaba).Select(f => Frases.Preencher(f.Acaba <= hoje ? t.AlertaComidaItemAcabou : t.AlertaComidaItem,
                ("alimento", f.Nome.ToLowerInvariant()), ("data", Datas.PorExtenso(f.Acaba, hoje)), ("kg", Numeros.Kg(f.FaltaKg))));
            alertas.Add(new(TipoAlertaEngorda.Comida, faltam.Min(f => f.Acaba).DayNumber - hoje.DayNumber < p.EstoqueDiasGrave,
                Frases.Preencher(t.AlertaComida, ("saida", Datas.PorExtenso(engorda.Saida, hoje)), ("lista", string.Join("; ", itens))),
                t.AlertaComidaConferir));
        }

        // Margem: o preço de hoje abaixo do que empata
        if (podeVerDinheiro && projecao.Arroba is { } arroba && projecao.PrecoEquilibrio is { } equilibrio && equilibrio > 0)
        {
            var abaixo = (equilibrio - arroba.Preco) / equilibrio * 100m;
            tecnico.Add($"Arroba de hoje {Numeros.Reais(arroba.Preco)} e preço de equilíbrio {Numeros.Reais(Math.Round(equilibrio, 2))} " +
                $"({(abaixo > 0 ? $"{ServicoDieta.Pct(abaixo)} abaixo" : "acima")}; grave com mais de {CatalogoParametros.Formatar(p.MargemGravePct)}% abaixo).");
            if (arroba.Preco < equilibrio)
                alertas.Add(new(TipoAlertaEngorda.Margem, abaixo > p.MargemGravePct,
                    Frases.Preencher(t.AlertaMargem, ("preco", ServicoProjecao.Redondo(arroba.Preco, 1)), ("equilibrio", ServicoProjecao.Redondo(equilibrio, 1))),
                    t.AlertaMargemConferir));
        }
        // Ganho abaixo do plano: o que custa em dias, diárias ou quilos
        if (ganho is not null && planejada is not null && ServicoGanhoDoCiclo.Atraso(ganho, engorda.Ciclo.Dados, planejada, projecao) is { } atraso)
        {
            tecnico.Add($"Ganho abaixo do plano: {Numeros.Kg(atraso.GmdReal)}/dia contra {Numeros.Kg(atraso.GmdPlano)}/dia; " +
                (atraso.DiasAMais > 0 ? $"{atraso.DiasAMais} dias a mais ({atraso.Diarias} diárias" + (atraso.Custo is { } c ? $", {Numeros.Reais(c)})" : ")")
                : $"{Numeros.Kg(atraso.KgAMenos)} a menos no lote na saída" + (atraso.ValorAMenos is { } v ? $" ({Numeros.Reais(v)} a menos na venda)" : "")) + ".");
            alertas.Add(new(TipoAlertaEngorda.Ganho, false, FraseDoAtraso(atraso, t, hoje, podeVerDinheiro), t.AlertaGanhoConferir));
        }
        return new([.. alertas.OrderByDescending(a => a.Grave).ThenBy(a => a.Tipo)], tecnico);
    }

    /// <summary>
    /// "O lote está ganhando 600 g por dia, e o plano era 800 g. Para chegar ao peso de saída, precisa de mais 25 dias no
    /// curral, até 2 de março: 2.500 diárias, cerca de R$ 37.500." Pela data, os quilos a menos no dia da saída.
    /// </summary>
    public static string FraseDoAtraso(AtrasoDaEngorda a, FrasesConfinamento t, DateOnly hoje, bool comDinheiro)
    {
        var ganho = Frases.Preencher(t.AlertaGanho, ("real", ServicoSuplementoQuePaga.Consumo(a.GmdReal)), ("plano", ServicoSuplementoQuePaga.Consumo(a.GmdPlano)));
        var data = Datas.PorExtenso(a.Saida, hoje);
        string? custo = a.DiasAMais > 0
            ? comDinheiro && a.Custo is { } c && c > 0
                ? Frases.Preencher(t.AlertaGanhoDias, ("dias", a.DiasAMais), ("data", data), ("diarias", Numeros.Inteiro(a.Diarias)), ("valor", ServicoResultadoDoLote.Cerca(c)))
                : Frases.Preencher(t.AlertaGanhoDiasSemValor, ("dias", a.DiasAMais), ("data", data))
            : a.KgAMenos >= 1
                ? comDinheiro && a.ValorAMenos is { } v && v > 0
                    ? Frases.Preencher(t.AlertaGanhoPeso, ("data", data), ("kg", Numeros.Kg(a.KgAMenos)), ("valor", ServicoResultadoDoLote.Cerca(v)))
                    : Frases.Preencher(t.AlertaGanhoPesoSemValor, ("data", data), ("kg", Numeros.Kg(a.KgAMenos)))
                : null;
        return custo is null ? ganho : $"{ganho} {custo}";
    }

    /// <summary>Os alertas como pontos de "O que merece sua atenção?" (o link leva à engorda).</summary>
    public static IEnumerable<PontoDeAtencao> Pontos(AlertasDaEngorda alertas, CicloConfinamento ciclo, FrasesConfinamento t, DateOnly hoje) =>
        alertas.Alertas.Select(a => new PontoDeAtencao(RecursoAtencao.Confinamento, a.Grave ? 4 : 3, ciclo.Id, ciclo.Nome,
            a.Tipo switch
            {
                TipoAlertaEngorda.Agua => t.AlertaAguaRotulo, TipoAlertaEngorda.Comida => t.AlertaComidaRotulo, TipoAlertaEngorda.Ganho => t.AlertaGanhoRotulo,
                _ => t.AlertaMargemRotulo,
            },
            a.Frase,
            a.Tipo switch
            {
                TipoAlertaEngorda.Agua => t.AlertaAguaPorQue, TipoAlertaEngorda.Comida => t.AlertaComidaPorQue, TipoAlertaEngorda.Ganho => t.AlertaGanhoPorQue,
                _ => t.AlertaMargemPorQue,
            },
            a.Conferir, hoje, OrigemDado.Estimativa));
}
