namespace Rebrota.Core.Dominio;

/// <summary>
/// A compra e as metas do lote de corte, como o produtor informou (tela "Quanto o lote vai dar"). Corrige-se no lugar,
/// com rastro, como os lançamentos; não se apaga.
/// </summary>
/// <param name="ValorCompra">O que pagou pelo lote todo (ou quanto ele valia, se nasceu na fazenda).</param>
/// <param name="AnimaisCompra">Quantos animais entraram.</param>
/// <param name="PesoEntradaKg">Peso médio de cada animal na entrada.</param>
/// <param name="MetaRecriaArrobas">Até quantas arrobas vai a recria (nulo: sem recria, o lote já está na engorda).</param>
/// <param name="MetaVendaArrobas">Com quantas arrobas vende.</param>
/// <param name="GanhoRecria">Ganho por dia na recria (nulo: o das pesagens).</param>
/// <param name="GanhoEngorda">Ganho por dia na engorda (nulo: o das pesagens, ou o da recria).</param>
/// <param name="Suplemento">O gasto com suplemento do lote todo, da entrada até a venda (nulo: não informado).</param>
/// <param name="CustoMesCabeca">Custo da fazenda por cabeça por mês (nulo: a parte do lote nos custos fixos lançados).</param>
public sealed record ContaDoLote(long Id, Guid LoteId, decimal ValorCompra, int AnimaisCompra, decimal PesoEntradaKg, DateOnly DataEntrada,
    decimal? MetaRecriaArrobas, decimal MetaVendaArrobas, decimal? GanhoRecria, decimal? GanhoEngorda, decimal? Suplemento, decimal? CustoMesCabeca)
{
    public decimal PorCabeca => AnimaisCompra <= 0 ? 0 : Math.Round(ValorCompra / AnimaisCompra, 2, MidpointRounding.AwayFromZero);
}

/// <summary>A conta do lote com quem lançou e corrigiu (a versão vai no formulário de correção).</summary>
public sealed record ContaLancada(ContaDoLote Conta, Rastro Rastro);

/// <summary>Recria (até a meta da recria), engorda (até o peso de venda) ou pronto para vender.</summary>
public enum FaseDoLote { Recria, Engorda, Pronto }

/// <summary>Lucro, empate (perto do preço de equilíbrio), prejuízo ou sem o preço da arroba para dizer.</summary>
public enum SituacaoResultado { Lucro, Empata, Prejuizo, SemPreco }

/// <summary>De onde veio o ganho por dia usado na conta.</summary>
public enum OrigemGanho { Informado, Pesagens }

/// <summary>De onde veio o custo da fazenda por cabeça usado na conta.</summary>
public enum OrigemCustoFazenda { Informado, CustosFixos, Nenhum }

/// <summary>Uma fase à frente: até quantas arrobas, quando termina, quantos dias e o ganho por dia usado.</summary>
public sealed record FaseProjetada(FaseDoLote Fase, decimal AteArrobas, DateOnly Fim, int Dias, decimal GanhoDia);

/// <summary>
/// O que entra na conta do lote. Arroba aqui é a do produtor: peso vivo ÷ kg por arroba (30 kg, <see cref="ConfiguracaoGado.KgPorArroba"/>).
/// </summary>
/// <param name="Animais">Animais do lote hoje (os que vão ser vendidos).</param>
/// <param name="ValorCompra">O que pagou pelo lote todo (animal que morreu continua no custo).</param>
/// <param name="PesoKg">O peso de partida da projeção (a pesagem mais nova, ou o da entrada) e o dia dele.</param>
/// <param name="GanhoMedido">Ganho por dia das últimas pesagens (nulo: sem dado).</param>
/// <param name="Suplemento">Gasto com suplemento do lote todo até a venda.</param>
/// <param name="CustoMesCabeca">Custo da fazenda por cabeça por mês (mão de obra, energia, manutenção...).</param>
/// <param name="OutrosCustos">Despesas já lançadas no lote (remédio, vacina, frete...).</param>
/// <param name="Arroba">O preço da arroba para dizer lucro ou prejuízo (o de hoje, ou o que o produtor espera); nulo: sem preço.</param>
/// <param name="SuplementoDia">O que o lote come hoje, em reais por animal por dia, somado de hoje até a venda (o
/// produtor não informou o gasto todo).</param>
public sealed record EntradaResultado(int Animais, decimal ValorCompra, DateOnly DataEntrada, decimal PesoKg, DateOnly DataPeso,
    decimal? MetaRecriaArrobas, decimal MetaVendaArrobas, decimal? GanhoRecria, decimal? GanhoEngorda, decimal? GanhoMedido,
    decimal Suplemento, decimal CustoMesCabeca, decimal OutrosCustos, decimal? Arroba, decimal SuplementoDia = 0);

/// <summary>
/// A conta do lote até a venda: as fases com as datas, as arrobas, o custo separado, o preço de equilíbrio (a arroba
/// que empata) e, com o preço, a receita e o resultado.
/// </summary>
public sealed record ResultadoDoLote(
    IReadOnlyList<FaseProjetada> Fases,
    FaseDoLote FaseAtual,
    DateOnly DataVenda,
    int DiasAteVender,
    int Meses,
    decimal ArrobasPorCabeca,
    decimal ArrobasDoLote,
    decimal Compra,
    decimal Suplemento,
    decimal Operacional,
    decimal Outros,
    decimal PrecoEquilibrio,
    decimal? Arroba,
    OrigemGanho OrigemGanho)
{
    public decimal CustoTotal => Compra + Suplemento + Operacional + Outros;
    public decimal? Receita => Arroba is { } a ? Math.Round(a * ArrobasDoLote, 2, MidpointRounding.AwayFromZero) : null;
    public decimal? Resultado => Receita is { } r ? r - CustoTotal : null;

    /// <summary>
    /// Lucro ou prejuízo pela arroba; perto do equilíbrio (até <see cref="Servicos.ServicoResultadoDoLote.FaixaEmpatePct"/> do
    /// custo, para cima ou para baixo) é empate: a diferença some num frete ou num quilo a menos.
    /// </summary>
    public SituacaoResultado Situacao => Resultado is not { } r ? SituacaoResultado.SemPreco
        : Math.Abs(r) <= CustoTotal * Servicos.ServicoResultadoDoLote.FaixaEmpatePct / 100m ? SituacaoResultado.Empata
        : r > 0 ? SituacaoResultado.Lucro : SituacaoResultado.Prejuizo;
}

/// <summary>
/// O lote do pasto ganhando menos que a meta informada na conta: o que isso custa.
/// </summary>
/// <param name="Meta">O ganho por dia informado para a fase de agora.</param>
/// <param name="Medido">O ganho por dia das últimas pesagens.</param>
/// <param name="Dias">Os dias da conta dos quilos a menos (até <see cref="Servicos.ServicoResultadoDoLote.DiasDoGanhoAbaixo"/>, nunca depois da venda).</param>
/// <param name="KgAMenos">Os quilos que o lote todo deixa de ganhar nesses dias.</param>
/// <param name="ValorAMenos">Esses quilos pela arroba de hoje (nulo: sem preço).</param>
/// <param name="VendaPeloMedido">O dia em que o lote chega ao peso de venda no ganho das pesagens (nulo: longe demais).</param>
/// <param name="DiasAMais">Os dias a mais até a venda nesse ritmo.</param>
/// <param name="CustoAMais">O custo a mais nesses dias (custo da fazenda e suplemento do dia).</param>
/// <param name="PelasPesagens">A conta do lote com o ganho das pesagens na fase de agora: é a que o cartão mostra (nula: longe demais).</param>
public sealed record GanhoAbaixoDaMeta(decimal Meta, decimal Medido, int Animais, int Dias, decimal KgAMenos, decimal? ValorAMenos,
    DateOnly? VendaPeloMedido, int DiasAMais, decimal CustoAMais, ResultadoDoLote? PelasPesagens);
