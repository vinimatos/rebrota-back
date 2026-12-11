namespace Rebrota.Core.Dominio;

/// <summary>
/// Pasto vedado (diferido): o gado saiu para o capim acumular e servir na seca. Aberta até o produtor liberar o pasto ou
/// um lote entrar nele (<see cref="LiberadaPorLote"/>). <see cref="Dias"/> é o prazo que ele pensou, se informou.
/// </summary>
public sealed record Vedacao(long Id, Guid AreaId, string AreaNome, DateOnly Desde, int? Dias, DateOnly? LiberadaEm, bool LiberadaPorLote)
{
    public bool Aberta => LiberadaEm is null;

    /// <summary>O dia em que o prazo informado termina; nulo sem prazo.</summary>
    public DateOnly? ProntaEm => Dias is { } d ? Desde.AddDays(d) : null;
}
