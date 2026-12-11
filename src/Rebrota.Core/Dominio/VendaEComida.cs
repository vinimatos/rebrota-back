namespace Rebrota.Core.Dominio;

/// <summary>Uma venda: quantos animais, o peso médio, o preço pela arroba (se foi assim) e o valor total recebido.</summary>
public sealed record Venda(long Id, Guid LoteId, string LoteNome, DateOnly Data, int Animais, decimal? PesoMedioKg, decimal? PrecoArroba, decimal Valor,
    string? Comprador, bool EncerrouLote)
{
    /// <summary>O preço recebido por arroba (o informado ou o que sai do valor e do peso); nulo sem peso nem preço.</summary>
    public decimal? PorArroba(decimal kgPorArroba) => PrecoArroba ?? (PesoMedioKg is { } p && p > 0
        ? Math.Round(Valor / (Animais * p / kgPorArroba), 2, MidpointRounding.AwayFromZero) : null);

    public decimal PorCabeca => Math.Round(Valor / Animais, 2, MidpointRounding.AwayFromZero);
}

/// <summary>O que o lote rendeu e o que custou, com o que está lançado no app.</summary>
public sealed record MargemDoLote(decimal Receita, decimal Racao, decimal Despesas, decimal Saude, decimal Fixos, bool FaltaPrecoDaRacao)
{
    public decimal Custos => Racao + Despesas + Saude + Fixos;
    public decimal Margem => Receita - Custos;
}

public enum TipoReserva { Palma, Capineira }

/// <summary>
/// Palma ou capineira plantada: as toneladas que o produtor estima ter para cortar (no dia <see cref="EstimadoEm"/>) e
/// o que já foi cortado desde então. O corte vai para o estoque; o que resta no campo conta como reserva.
/// </summary>
public sealed record ReservaNoCampo(long Id, TipoReserva Tipo, string Nome, Guid? AreaId, string? AreaNome, decimal Toneladas, DateOnly EstimadoEm,
    decimal CortadoKg)
{
    public decimal RestaKg => Math.Max(0, Toneladas * 1000 - CortadoKg);
    public ProdutoRacao Produto => new(Tipo == TipoReserva.Palma ? TipoSuplemento.Palma : TipoSuplemento.Capineira, null);
}

/// <summary>Um corte de uma reserva no campo: entra no estoque como entrada sem custo.</summary>
public sealed record CorteDaReserva(long Id, long ReservaId, TipoReserva Tipo, DateOnly Data, decimal Kg);

public enum ConclusaoAgua { Propria, ComRestricao, Impropria, SemConclusao }

/// <summary>O que o laboratório mediu e concluiu da água de uma represa ou de uma fonte da manutenção. Sem conta do app em cima.</summary>
public sealed record AnaliseAgua(long Id, Guid? AreaId, long? EstruturaId, string Fonte, DateOnly Data, string? Laboratorio, string? Salinidade, decimal? Ph,
    decimal? SolidosMgL, ConclusaoAgua Conclusao, string? Observacao);

public static class RotulosVendaEComida
{
    public static string Nome(this TipoReserva tipo) => tipo == TipoReserva.Palma ? "Palma" : "Capineira";

    public static string Nome(this ConclusaoAgua c) => c switch
    {
        ConclusaoAgua.Propria => "Própria para o gado",
        ConclusaoAgua.ComRestricao => "Com restrição",
        ConclusaoAgua.Impropria => "Imprópria",
        _ => "Sem conclusão no laudo",
    };
}
