using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma engorda planejada para escolher no comparador.</summary>
public sealed record PlanoNaEscolhaDto(Guid Id, string Nome);

/// <summary>
/// "Vender, segurar ou confinar?" de um lote: o motivo de não haver conta (<see cref="SemConta"/>: sem peso, sem cotação,
/// categoria sem arroba), as engordas planejadas e a escolhida, a comparação e o segurar até a chuva de um ano bom,
/// normal e seco (o que acaba antes em todos, dito uma vez só em <see cref="CenariosAviso"/>).
/// </summary>
public sealed record CompararDto(string Lote, string? SemConta, IReadOnlyList<PlanoNaEscolhaDto> Planos, Guid? Plano, ComparacaoDto? Comparacao,
    string CenariosTitulo, string CenariosIntro, IReadOnlyList<string> Cenarios, string? CenariosAviso, bool SoLeitura, string? EmNomeDe);
