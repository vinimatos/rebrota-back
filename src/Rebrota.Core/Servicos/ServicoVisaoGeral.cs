using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Os números grandes do alto do Início.</summary>
public enum NumeroPainel { Despesas, Agua, Rebanho, Pastos, Autonomia }

/// <summary>
/// Um número do alto do Início: o rótulo, o valor e a tela que abre. Valor nulo: falta lançar o dado, e a ação leva a
/// cadastrar ("Cadastrar lote"); com valor, a ação leva à tela dele ("Ver rebanho"). <paramref name="Detalhe"/>: uma linha
/// curta embaixo do valor que diz o que ele quer dizer ("3 de 6 pastos" / "mais secos que nos outros anos, nesta época"),
/// para o número não ficar solto. <paramref name="Linhas"/>: o número aberto em partes, curtas, embaixo do detalhe (o
/// rebanho: "50 · Pasto da Palma", "36 · Baixada").
/// </summary>
public sealed record NumeroNoPainel(NumeroPainel Numero, string Rotulo, string? Valor, string Acao, DestinoPainel Destino, string? Detalhe = null,
    IReadOnlyList<LinhaDoNumero>? Linhas = null)
{
    public bool Falta => Valor is null;
}

/// <summary>Uma parte do número ("50" em "Pasto da Palma").</summary>
public sealed record LinhaDoNumero(string Valor, string Nome);

/// <summary>
/// "Atenção à fazenda" numa faixa só: quantos pontos pedem atenção, a frase do mais grave (ou "nada pedindo atenção")
/// e o grupo dele. A lista inteira abre embaixo da faixa.
/// </summary>
public sealed record AtencaoNoPainel(int Total, int Gravidade, string Frase);

/// <summary>Uma barra do gráfico do financeiro: o mês (1 a 12), o rótulo curto e o gasto dele.</summary>
public sealed record BarraDoMes(int Mes, string Rotulo, decimal Total);

/// <summary>
/// O cartão do financeiro: gastos e vendas lançados no ano (o saldo não entra: o valor pago pelos animais não está no
/// app) e os gastos dos últimos meses do ano para o gráfico. Frase nula: nada lançado ainda, e a ação leva a lançar.
/// </summary>
public sealed record FinanceiroNoPainel(string? Frase, string Acao, DestinoPainel Destino, IReadOnlyList<BarraDoMes> Barras);

/// <summary>O alto do Início: os números grandes, a faixa de atenção e o cartão do financeiro (nulo: quem não vê dinheiro).</summary>
public sealed record VisaoGeral(IReadOnlyList<NumeroNoPainel> Numeros, AtencaoNoPainel Atencao, FinanceiroNoPainel? Financeiro);

public sealed partial class ServicoPainelGerencial
{
    /// <summary>Meses no gráfico do financeiro (os do ano até o mês de hoje).</summary>
    public const int MesesNoGrafico = 8;

    /// <summary>
    /// O alto do Início, na ordem do produtor: quanto gastou no mês (ou, para quem não vê dinheiro, como está a água),
    /// o rebanho, como estão os pastos e até quando a comida dá; depois, o que pede atenção e o financeiro do ano. Só
    /// números que as telas do app já mostram; o que falta lançar diz que falta e leva a lançar.
    /// </summary>
    public VisaoGeral Visao(EntradasPainel e)
    {
        var numeros = new List<NumeroNoPainel>
        {
            e.Financeiro is { } financeiro ? Despesas(financeiro, e.Hoje) : AguaNumero(e.Agua),
        };
        if (e.Rebanho is { } rebanho) numeros.Add(RebanhoNumero(rebanho));
        numeros.Add(PastosNumero(e.Pastagens));
        if (e.Planejamento is { } planejamento) numeros.Add(AutonomiaNumero(planejamento, e.Rebanho, e.Hoje));
        else if (e.Financeiro is not null) numeros.Add(AguaNumero(e.Agua));
        return new(numeros, Atencao(e.Pontos), e.Financeiro is { } f ? FinanceiroDoAno(f, e.Hoje) : null);
    }

    private NumeroNoPainel Despesas(EntradasFinanceiro f, DateOnly hoje) => f.Gastos.Total == 0
        ? new(NumeroPainel.Despesas, Textos.DespesasMes, null, Textos.LancarDespesa, DestinoPainel.NovaDespesa)
        : new(NumeroPainel.Despesas, Textos.DespesasMes, Numeros.Reais(f.Gastos.Meses.FirstOrDefault(m => m.Mes == hoje.Month)?.Total ?? 0),
            Textos.VerDespesas, DestinoPainel.Relatorio);

    // A água pela represa mais baixa: o detalhe diz qual é (e de quantas), senão "Boa" não diz de onde
    private NumeroNoPainel AguaNumero(EntradasAgua a) => a.Pior is { } pior
        ? new(NumeroPainel.Agua, Textos.AguaNumero, pior.Selo, Textos.VerAgua, DestinoPainel.Agua,
            a.Represas == 1 ? Preencher(Textos.AguaUmaDetalhe, ("nome", pior.Nome))
                : Preencher(Textos.AguaVariasDetalhe, ("nome", pior.Nome), ("n", a.Represas)))
        : new(NumeroPainel.Agua, Textos.AguaNumero, null, Textos.CadastrarRepresa, DestinoPainel.NovaRepresa);

    /// <summary>Até tantos lugares, um por linha; acima, os maiores e o resto somado numa linha só.</summary>
    public const int LugaresNoRebanho = 3;

    /// <summary>
    /// Quantos animais, em quantos lotes e onde estão: um lugar por linha, do que tem mais gado para o que tem menos
    /// ("50 · Pasto da Palma", "36 · Baixada"), para o produtor seguir do rebanho para os pastos logo ao lado. Os currais
    /// somam numa linha ("Confinamento"); lote sem lugar, em "Sem pasto marcado".
    /// </summary>
    private NumeroNoPainel RebanhoNumero(EntradasRebanho r)
    {
        if (r.Lotacao.Animais == 0) return new(NumeroPainel.Rebanho, Textos.Rebanho, null, Textos.CadastrarLote, DestinoPainel.NovoLote);
        var valor = r.Lotacao.Animais == 1 ? Textos.UmAnimal : Preencher(Textos.VariosAnimais, ("n", Numeros.Inteiro(r.Lotacao.Animais)));
        var detalhe = r.Lotacao.Lotes == 1 ? Textos.EmUmLote : Preencher(Textos.EmVariosLotes, ("n", r.Lotacao.Lotes));
        var lugares = (r.Lugares ?? []).Where(l => l.Animais > 0)
            .OrderByDescending(l => l.Animais).ThenBy(l => l.Tipo).ThenBy(l => l.Nome, StringComparer.CurrentCulture).ToList();
        LinhaDoNumero Linha(int animais, string nome) => new(Numeros.Inteiro(animais), nome);
        List<LinhaDoNumero> linhas = lugares.Count <= LugaresNoRebanho
            ? [.. lugares.Select(l => Linha(l.Animais, NomeDoLugar(l)))]
            : [.. lugares.Take(LugaresNoRebanho - 1).Select(l => Linha(l.Animais, NomeDoLugar(l))),
                Linha(lugares.Skip(LugaresNoRebanho - 1).Sum(l => l.Animais), Preencher(Textos.OutrosLugares, ("n", lugares.Count - LugaresNoRebanho + 1)))];
        return new(NumeroPainel.Rebanho, Textos.Rebanho, valor, Textos.VerRebanho, DestinoPainel.Gado, detalhe, linhas);
    }

    private string NomeDoLugar(GadoNoLugar l) => l.Tipo switch
    {
        LugarDoGado.Pasto => l.Nome ?? Textos.SemPastoMarcado,
        LugarDoGado.Confinamento => Textos.Confinamento,
        _ => Textos.SemPastoMarcado,
    };

    /// <summary>
    /// Os pastos pela foto do satélite, comparados com a mesma época dos outros anos (o selo de cada área: atenção ou
    /// crítico conta como mais seco). O valor diz quantos ("3 de 6 pastos") e o detalhe, o que isso quer dizer ("mais
    /// secos que nos outros anos, nesta época"): "secos" sozinho confundia, porque na seca todo pasto está seco.
    /// </summary>
    private NumeroNoPainel PastosNumero(EntradasPastagens p)
    {
        var (valor, detalhe) = p.Areas == 0 ? (Textos.SemDesenho, Textos.SemDesenhoDetalhe)
            : !p.ComLeitura ? (Textos.SemLeituraCurta, Textos.SemLeituraDetalhe)
            : p.AreasEmAtencao == 0 ? (Textos.Boa, Textos.PastosBoaDetalhe)
            : (Preencher(Textos.PastosSecos, ("n", p.AreasEmAtencao), ("m", p.Areas)),
                p.AreasEmAtencao == 1 ? Textos.PastoSecoDetalhe : Textos.PastosSecosDetalhe);
        return new(NumeroPainel.Pastos, Textos.CondicaoPastos, valor, Textos.VerPastagens, DestinoPainel.Pastos, detalhe);
    }

    /// <summary>
    /// Até quando a comida guardada dá sem chuva, em dias. Sem rebanho ou sem o que o gado come e o estoque, falta
    /// lançar (o convite leva à tela que diz o que falta).
    /// </summary>
    private NumeroNoPainel AutonomiaNumero(EntradasPlanejamento p, EntradasRebanho? rebanho, DateOnly hoje)
    {
        if (rebanho is { Lotacao.Animais: 0 })
            return new(NumeroPainel.Autonomia, Textos.AutonomiaEstimada, null, Textos.CadastrarLote, DestinoPainel.NovoLote);
        if (p.FonteComida is not { ComConta: true } comida)
            return new(NumeroPainel.Autonomia, Textos.AutonomiaEstimada, null, Textos.InformarComida, DestinoPainel.Autonomia);
        var valor = comida.NaoAcaba ? Textos.NaoAcabaCurta
            : comida.De is not { } de ? Textos.MaisDeUmAnoCurta
            : Math.Max(0, de.DayNumber - hoje.DayNumber) switch
            {
                0 => Textos.Acabou,
                1 => Textos.UmDia,
                var dias => Preencher(Textos.VariosDias, ("n", dias)),
            };
        return new(NumeroPainel.Autonomia, Textos.AutonomiaEstimada, valor, Textos.VerPrevisao, DestinoPainel.Autonomia, Textos.AutonomiaDetalhe);
    }

    /// <summary>A faixa de atenção: o ponto mais grave ("Dose atrasada: Garrotes") e quantos mais; pedido de ajuda não conta.</summary>
    private AtencaoNoPainel Atencao(IReadOnlyList<PontoDeAtencao> pontos)
    {
        var problemas = pontos.Where(p => p.Gravidade > 0).OrderByDescending(p => p.Gravidade).ToList();
        if (problemas.Count == 0) return new(0, 0, Textos.AlertasNenhum);
        var primeiro = problemas[0];
        var frase = problemas.Count == 1
            ? Preencher(Textos.AtencaoUm, ("rotulo", primeiro.Rotulo), ("onde", primeiro.Onde))
            : Preencher(Textos.AtencaoMais, ("rotulo", primeiro.Rotulo), ("onde", primeiro.Onde), ("n", problemas.Count - 1));
        return new(problemas.Count, primeiro.Gravidade, frase);
    }

    private FinanceiroNoPainel FinanceiroDoAno(EntradasFinanceiro f, DateOnly hoje)
    {
        var meses = f.Gastos.Meses.Where(m => m.Mes <= hoje.Month).OrderBy(m => m.Mes).TakeLast(MesesNoGrafico)
            .Select(m => new BarraDoMes(m.Mes, Textos.MesesCurtos[m.Mes - 1], m.Total)).ToList();
        if (f.Gastos.Total == 0 && f.Vendas == 0) return new(null, Textos.LancarDespesa, DestinoPainel.NovaDespesa, []);
        var ano = hoje.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new(Preencher(Textos.ResultadoFrase, ("ano", ano), ("gastos", Numeros.Reais(f.Gastos.Total)), ("vendas", Numeros.Reais(f.Vendas))),
            Textos.VerDetalhes, DestinoPainel.Relatorio, meses.Any(m => m.Total > 0) ? meses : []);
    }
}
