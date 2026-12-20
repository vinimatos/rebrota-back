using System.Text.Json.Nodes;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma cor da legenda do mapa, sempre com o texto (a cor nunca é o único sinal).</summary>
public sealed record LegendaDto(string Cor, string Texto);

/// <summary>
/// "O que mudou" (Evolução dos pastos): uma foto × outra. <see cref="Comparacao"/> nula: não há duas fotos boas para
/// comparar. <see cref="Ver"/>: "comparar" (as duas fotos com a barra de arrastar) ou "mudanca" (pintado pela mudança).
/// <see cref="ExplicaVerde"/>: o que é o número do verde, com o limite de "parecido" da regra.
/// </summary>
public sealed record MudouDto(DateOnly Hoje, bool VeGado, bool SemAreas, IReadOnlyList<FotoDaFazenda> Fotos, ComparacaoDeFotos? Comparacao,
    bool TemAnoPassado, IReadOnlyList<GrupoDeMudanca> Grupos, IReadOnlyDictionary<Guid, int> Numeros, string Ver, JsonObject? Mapa,
    IReadOnlyList<LegendaDto> Legenda, string ExplicaVerde);

/// <summary>Uma área em "Nomes dos pastos": o nome de hoje, o tamanho e o tipo.</summary>
public sealed record NomeDaAreaDto(Guid Id, string Nome, string Tamanho, TipoArea Tipo);

/// <summary>"Nomes dos pastos": um campo por área e o mapa com o nome de cada uma.</summary>
public sealed record NomesDto(IReadOnlyList<NomeDaAreaDto> Areas, JsonObject Mapa, string? EmNomeDe);
