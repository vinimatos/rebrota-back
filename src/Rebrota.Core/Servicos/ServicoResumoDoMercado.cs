using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Um lote de corte com a conta pelo preço de hoje, como o resumo precisa dele.</summary>
public sealed record LoteNoMercado(Guid Id, string Nome, SituacaoResultado Situacao, decimal PrecoEquilibrio, DateOnly DataVenda);

/// <summary>De que fala a linha do resumo: diz para onde ela leva na tela.</summary>
public enum AssuntoDoResumo { Preco, Lotes, Bolsa }

/// <summary>
/// Uma linha do resumo. <paramref name="Atencao"/>: pede o olho do produtor (preço velho, lote no prejuízo, bolsa abaixo
/// do empate). <paramref name="Lote"/>: a linha fala de um lote só e leva para a conta dele.
/// </summary>
public sealed record LinhaDoResumo(AssuntoDoResumo Assunto, string Texto, bool Atencao, Guid? Lote = null);

/// <summary>
/// O resumo do mercado (a fase 3 sem IA): as regras olham o preço da região, a conta dos lotes e a bolsa e escrevem em
/// poucas linhas o que importa hoje, como um assistente que já traz a informação. Puro: recebe o que a tela já carregou
/// e devolve as linhas, a do preço primeiro e depois as que pedem atenção. Só informa: não diz para vender nem segurar.
/// Número só entra válido e atual: o preço velho aparece como velho e não sustenta conta; a bolsa com o fechamento de
/// mais de <see cref="ServicoBoiNaBolsa.DiasParaVelho"/> dias não entra, e sem a diferença da região medida entra só o
/// preço da bolsa, sem comparar com o empate dos lotes.
/// </summary>
public static class ServicoResumoDoMercado
{
    /// <summary>Bolsa na região até esta porcentagem do preço de empate, para cima ou para baixo, fica "perto do empate".</summary>
    public const decimal PertoDoEmpatePct = ServicoResultadoDoLote.FaixaEmpatePct;

    /// <summary>As linhas do resumo, a do preço primeiro e depois as que pedem atenção.</summary>
    public static IReadOnlyList<LinhaDoResumo> Montar(PracaComPreco? praca, TendenciaDoPreco? tendencia, IReadOnlyList<LoteNoMercado> lotes,
        IReadOnlyList<PrecoFuturo> curva, DiferencaDaRegiao? diferenca, DateOnly hoje, FrasesMercado t)
    {
        var r = t.Resumo;
        var linhas = new List<LinhaDoResumo> { Preco(praca, tendencia, hoje, t) };
        // Lote sem preço (a praça velha ou longe) não tem conta: fica de fora em vez de virar "lucro" ou "prejuízo"
        var comConta = praca is { Velha: false }
            ? lotes.Where(l => l.Situacao is SituacaoResultado.Lucro or SituacaoResultado.Prejuizo or SituacaoResultado.Empata).ToList()
            : [];
        if (Lotes(comConta, r) is { } doLote) linhas.Add(doLote);
        if (Bolsa(comConta, curva, diferenca, hoje, t) is { } daBolsa) linhas.Add(daBolsa);
        return [linhas[0], .. linhas.Skip(1).OrderByDescending(l => l.Atencao)];
    }

    /// <summary>"A arroba está em R$ 302 em Feira de Santana (7 de dezembro), parecida com um mês atrás."</summary>
    private static LinhaDoResumo Preco(PracaComPreco? praca, TendenciaDoPreco? tendencia, DateOnly hoje, FrasesMercado t)
    {
        var r = t.Resumo;
        if (praca is null) return new(AssuntoDoResumo.Preco, r.SemPreco, true);
        var (preco, onde, data) = (Numeros.ReaisRedondo(praca.Preco), praca.Cotacao.Praca, Datas.PorExtenso(praca.Cotacao.Data, hoje));
        if (praca.Velha) return new(AssuntoDoResumo.Preco, Preencher(r.PrecoVelho, ("preco", preco), ("praca", onde), ("dias", praca.DiasAtras)), true);
        var rumo = tendencia?.Rumo switch
        {
            RumoDoPreco.Subiu => Preencher(r.Subiu, ("valor", Numeros.ReaisRedondo(tendencia.Diferenca))),
            RumoDoPreco.Caiu => Preencher(r.Caiu, ("valor", Numeros.ReaisRedondo(-tendencia.Diferenca))),
            RumoDoPreco.Parecido => r.Parecido,
            _ => null,
        };
        var texto = Preencher(r.Preco, ("preco", preco), ("praca", onde), ("data", data));
        return new(AssuntoDoResumo.Preco, rumo is null ? texto + "." : $"{texto}, {rumo}.", false);
    }

    /// <summary>O lote que pede atenção (prejuízo, depois empate) ou, com todos no lucro, isso numa linha só.</summary>
    private static LinhaDoResumo? Lotes(List<LoteNoMercado> lotes, FrasesResumoMercado r)
    {
        if (lotes.Count == 0) return null;
        var prejuizo = lotes.Where(l => l.Situacao == SituacaoResultado.Prejuizo).ToList();
        if (prejuizo.Count == 1)
            return new(AssuntoDoResumo.Lotes, Preencher(r.PrejuizoUm, ("lote", prejuizo[0].Nome), ("preco", Numeros.ReaisRedondo(prejuizo[0].PrecoEquilibrio))),
                true, prejuizo[0].Id);
        if (prejuizo.Count > 1)
            return new(AssuntoDoResumo.Lotes, Preencher(r.PrejuizoVarios, ("n", prejuizo.Count), ("lotes", ServicoAvisosDoMercado.Lista(prejuizo.Select(l => l.Nome)))), true);
        var empate = lotes.Where(l => l.Situacao == SituacaoResultado.Empata).ToList();
        if (empate.Count == 1) return new(AssuntoDoResumo.Lotes, Preencher(r.EmpateUm, ("lote", empate[0].Nome)), false, empate[0].Id);
        if (empate.Count > 1) return new(AssuntoDoResumo.Lotes, Preencher(r.EmpateVarios, ("lotes", ServicoAvisosDoMercado.Lista(empate.Select(l => l.Nome)))), false);
        return lotes.Count == 1
            ? new(AssuntoDoResumo.Lotes, Preencher(r.LucroUm, ("lote", lotes[0].Nome)), false, lotes[0].Id)
            : new(AssuntoDoResumo.Lotes, Preencher(r.LucroTodos, ("n", lotes.Count)), false);
    }

    /// <summary>
    /// A bolsa no mês da venda do lote que mais pede atenção, comparada com o preço que empata a conta dele. Sem lote com
    /// o mês na bolsa: a faixa dos próximos meses na região.
    /// </summary>
    private static LinhaDoResumo? Bolsa(List<LoteNoMercado> lotes, IReadOnlyList<PrecoFuturo> curva, DiferencaDaRegiao? diferenca,
        DateOnly hoje, FrasesMercado t)
    {
        var r = t.Resumo;
        if (curva.Count == 0) return null;
        var pregao = curva.Max(c => c.Pregao);
        if (ServicoBoiNaBolsa.Velho(pregao, hoje, t) is not null) return null;
        var data = Datas.PorExtenso(pregao, hoje);

        // Sem a diferença da região medida: só o preço da bolsa, sem comparar com o empate (seria o preço de São Paulo)
        if (ServicoBoiNaBolsa.QueVale(diferenca) is null)
        {
            var naBolsa = ServicoBoiNaBolsa.Curva(curva, null, hoje);
            if (naBolsa.Count == 0) return null;
            var (baixo, alto) = (naBolsa.Min(m => m.Bolsa), naBolsa.Max(m => m.Bolsa));
            return Numeros.ReaisRedondo(baixo) == Numeros.ReaisRedondo(alto)
                ? new(AssuntoDoResumo.Bolsa, Preencher(r.BolsaSoBolsaIgual, ("preco", Numeros.ReaisRedondo(baixo)), ("data", data)), false)
                : new(AssuntoDoResumo.Bolsa, Preencher(r.BolsaSoBolsa, ("menor", Numeros.ReaisRedondo(baixo)), ("maior", Numeros.ReaisRedondo(alto)),
                    ("data", data)), false);
        }

        static int Ordem(SituacaoResultado s) => s switch { SituacaoResultado.Prejuizo => 0, SituacaoResultado.Empata => 1, _ => 2 };
        foreach (var lote in lotes.OrderBy(l => Ordem(l.Situacao)))
        {
            if (ServicoBoiNaBolsa.DaVenda(curva, diferenca, lote.DataVenda) is not { NaRegiao: { } regiao } mes) continue;
            var folga = lote.PrecoEquilibrio * PertoDoEmpatePct / 100m;
            var (frase, atencao) = regiao < lote.PrecoEquilibrio - folga ? (r.BolsaAbaixo, true)
                : regiao > lote.PrecoEquilibrio + folga ? (r.BolsaAcima, false)
                : (r.BolsaPerto, false);
            return new(AssuntoDoResumo.Bolsa, Preencher(frase, ("mes", ServicoBoiNaBolsa.Mes(mes.Mes, hoje)), ("lote", lote.Nome),
                ("regiao", Numeros.ReaisRedondo(regiao)), ("empate", Numeros.ReaisRedondo(lote.PrecoEquilibrio)), ("data", data)), atencao, lote.Id);
        }

        var meses = ServicoBoiNaBolsa.Curva(curva, diferenca, hoje).Where(m => m.NaRegiao is not null).ToList();
        if (meses.Count == 0) return null;
        var (menor, maior) = (meses.Min(m => m.NaRegiao!.Value), meses.Max(m => m.NaRegiao!.Value));
        if (menor == maior)
            return new(AssuntoDoResumo.Bolsa, Preencher(r.BolsaFaixaIgual, ("preco", Numeros.ReaisRedondo(menor)), ("data", data)), false);
        return new(AssuntoDoResumo.Bolsa, Preencher(r.BolsaFaixa, ("menor", Numeros.ReaisRedondo(menor)), ("maior", Numeros.ReaisRedondo(maior)),
            ("data", data)), false);
    }
}
