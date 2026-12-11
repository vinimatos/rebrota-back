namespace Rebrota.Core.Dominio;

/// <summary>
/// O que a conta do suplemento recebe: o peso do animal, o preço do kg do suplemento, quanto ele come por dia (em % do
/// peso), uma outra dose para comparar (nula: sem comparar), a arroba da venda (nula: sem preço) e, se o produtor souber,
/// o ganho por dia com o suplemento e só com o sal (kg).
/// </summary>
public sealed record EntradaSuplemento(decimal PesoKg, decimal PrecoKg, decimal Pct, decimal? OutraPct, decimal? Arroba,
    decimal? GanhoCom = null, decimal? GanhoSal = null);

/// <summary>
/// Uma dose: o consumo em % do peso e em kg por animal por dia, o custo do dia e do mês (30 dias) e o ganho a mais por
/// dia (kg) que paga o custo do dia (nulo: sem a arroba).
/// </summary>
public sealed record DoseSuplemento(decimal Pct, decimal KgDia, decimal CustoDia, decimal CustoMes, decimal? GanhoQuePaga);

/// <summary>Uma linha da tabela: o ganho por dia e o custo de cada arroba ganha em cada dose (a outra: nula sem comparar).</summary>
public sealed record LinhaCustoDaArroba(decimal GanhoDia, decimal CustoArroba, decimal? CustoArrobaOutra, bool DoProdutor);

/// <summary>
/// A projeção: a dose, a outra (para comparar), o valor do kg do animal vivo (arroba ÷ kg por arroba), a diferença entre
/// as doses e o ganho a mais que paga essa diferença, a tabela e, com os dois ganhos, se o suplemento se paga.
/// </summary>
public sealed record ProjecaoSuplemento(
    EntradaSuplemento Entrada,
    DoseSuplemento Dose,
    DoseSuplemento? Outra,
    decimal? ValorKgVivo,
    IReadOnlyList<LinhaCustoDaArroba> Tabela)
{
    /// <summary>Quanto a outra dose custa a mais por dia (negativo: custa menos).</summary>
    public decimal? DiferencaDia => Outra is null ? null : Outra.CustoDia - Dose.CustoDia;

    /// <summary>O ganho a mais (kg por dia) que paga a diferença entre as doses (nulo: sem arroba ou sem comparar).</summary>
    public decimal? GanhoQuePagaDiferenca => DiferencaDia is { } d && ValorKgVivo is > 0 ? Math.Abs(d) / ValorKgVivo.Value : null;

    /// <summary>O ganho a mais que o suplemento dá, com os dois ganhos informados.</summary>
    public decimal? GanhoAMais => Entrada is { GanhoCom: { } com, GanhoSal: { } sal } ? com - sal : null;

    /// <summary>O que sobra (ou falta, negativo) por animal por mês: o ganho a mais vendido pela arroba menos o suplemento.</summary>
    public decimal? SobraMes => GanhoAMais is { } aMais && ValorKgVivo is { } kg ? Math.Round((aMais * kg - Dose.CustoDia) * 30, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>Se paga (nulo: falta um dos ganhos ou a arroba).</summary>
    public bool? SePaga => SobraMes is { } s ? s >= 0 : null;

    /// <summary>O custo do suplemento em cada arroba ganha, com o ganho com o suplemento (nulo: sem o ganho).</summary>
    public decimal? CustoArrobaGanha { get; init; }
}
