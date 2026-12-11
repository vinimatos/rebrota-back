namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>A linha marcada no mapa, <c>[[lon, lat], ...]</c> (texto, como o mapa grava).</summary>
public sealed record LinhaRequest(string? Linha);

/// <summary>A divisão: a linha, o nome de cada parte e a parte de cada lote da área (lote → 1 ou 2).</summary>
public sealed record DividirRequest(string? Linha, string? NomeA, string? NomeB, Dictionary<Guid, int>? ParteDoLote);

/// <summary>O motivo de o celular barrar o "Terminar cerca": poucos, no, inicio ou fim.</summary>
public sealed record TentativaRequest(string? Motivo);

/// <summary>
/// Os dois pastos: <c>cerca</c> ("idA,idB", tocada no mapa ou escolhida na lista) ou <c>areas</c>. Com a linha e os
/// nomes no que pede.
/// </summary>
public sealed record CercaRequest(List<Guid>? Areas, string? Cerca, string? Linha, string? Nome, string? NomeA, string? NomeB);
