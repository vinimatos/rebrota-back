using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Os números grandes do alto do Início.</summary>
public enum NumeroPainel { Despesas, Agua, Rebanho, Pastos, Autonomia }

/// <summary>
/// Um número do alto do Início: o rótulo, o valor e a tela que abre. Valor nulo: falta lançar o dado, e a ação leva a
/// cadastrar ("Cadastrar lote"); com valor, a ação leva à tela dele ("Ver rebanho"). <paramref name="Detalhe"/>: uma linha
/// curta embaixo do valor que diz o que ele quer dizer ("3 de 6 pastos" / "mais secos que nos outros anos, nesta época"),
/// para o número não ficar solto.
/// </summary>
public sealed record NumeroNoPainel(NumeroPainel Numero, string Rotulo, string? Valor, string Acao, DestinoPainel Destino, string? Detalhe = null)
{
    public bool Falta => Valor is null;
}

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

    /// <summary>
    /// Quantos animais e em quantos lotes ("86 animais" / "em 2 lotes"). Onde está cada lote fica na tela do rebanho: o
    /// card do Início é curto, para caber no celular.
    /// </summary>
    private NumeroNoPainel RebanhoNumero(EntradasRebanho r) => r.Lotacao.Animais == 0
        ? new(NumeroPainel.Rebanho, Textos.Rebanho, null, Textos.CadastrarLote, DestinoPainel.NovoLote)
        : new(NumeroPainel.Rebanho, Textos.Rebanho,
            r.Lotacao.Animais == 1 ? Textos.UmAnimal : Preencher(Textos.VariosAnimais, ("n", Numeros.Inteiro(r.Lotacao.Animais))),
            Textos.VerRebanho, DestinoPainel.Gado,
            r.Lotacao.Lotes == 1 ? Textos.EmUmLote : Preencher(Textos.EmVariosLotes, ("n", r.Lotacao.Lotes)));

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
    /// Até quando a comida guardada dá sem chuva, em dias. Sem comida de volume, até quando o suplemento dá (gado no pasto
    /// com proteinado ou ração), dizendo que o pasto fica fora; sem nada sendo comido, os dias da comida guardada se o
    /// rebanho comer só ela; só com sal mineral, "só pasto". A comida guardada que nenhum lote come ainda vai no detalhe.
    /// Sem rebanho ou sem nada lançado do que o gado come, falta lançar (o convite leva à tela que diz o que falta).
    /// </summary>
    private NumeroNoPainel AutonomiaNumero(EntradasPlanejamento p, EntradasRebanho? rebanho, DateOnly hoje)
    {
        if (rebanho is { Lotacao.Animais: 0 })
            return new(NumeroPainel.Autonomia, Textos.AutonomiaEstimada, null, Textos.CadastrarLote, DestinoPainel.NovoLote);
        var conta = p.Conta;
        var comida = p.FonteComida is { ComConta: true } volume ? volume
            : conta?.Suplemento is { ComConta: true } suplemento ? suplemento
            : null;
        if (comida is null)
            return conta?.DiasGuardada is { } diasGuardada
                ? new(NumeroPainel.Autonomia, Textos.AutonomiaEstimada, diasGuardada == 1 ? Textos.UmDia : Preencher(Textos.VariosDias, ("n", diasGuardada)),
                    Textos.VerPrevisao, DestinoPainel.Autonomia, Textos.AutonomiaGuardada)
                : conta?.NoPastoCom is { } sal
                    ? new(NumeroPainel.Autonomia, Textos.AutonomiaEstimada, Textos.SoPastoCurta, Textos.VerPrevisao, DestinoPainel.Autonomia,
                        Preencher(Textos.AutonomiaSoPasto, ("nome", sal.Nome.ToLowerInvariant())))
                    : new(NumeroPainel.Autonomia, Textos.AutonomiaEstimada, null, Textos.InformarComida, DestinoPainel.Autonomia);
        // O que já acabou pela conta diz o que fazer: contar o que tem ou lançar a compra
        var detalhe = ServicoAutonomia.JaAcabou(comida, hoje) ? Preencher(Textos.AutonomiaAcabou, ("nome", comida.Nome))
            : comida.Tipo == TipoFonte.Complemento ? Preencher(Textos.AutonomiaSuplemento, ("nome", comida.Nome)) : Textos.AutonomiaDetalhe;
        if (conta is not null && autonomia.TrocaCurta(conta, comida) is { } troca) detalhe = $"{detalhe}. {troca}";
        if (conta is not null && autonomia.GuardadaCurta(conta) is { } guardada) detalhe = $"{detalhe}. {guardada}";
        var valor = comida.NaoAcaba ? Textos.NaoAcabaCurta
            : comida.De is not { } de ? Textos.MaisDeUmAnoCurta
            : Math.Max(0, de.DayNumber - hoje.DayNumber) switch
            {
                0 => Textos.Acabou,
                1 => Textos.UmDia,
                var dias => Preencher(Textos.VariosDias, ("n", dias)),
            };
        return new(NumeroPainel.Autonomia, Textos.AutonomiaEstimada, valor, Textos.VerPrevisao, DestinoPainel.Autonomia, detalhe);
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
