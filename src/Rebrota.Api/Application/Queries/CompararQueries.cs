using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>
/// "Vender, segurar ou confinar?" de um lote. <c>Plano</c>: a engorda planejada escolhida; <c>PlanoEnviado</c> com
/// <c>Plano</c> nulo: sem confinar. Sem escolha: o plano deste lote, senão o mais novo.
/// </summary>
public sealed record CompararQuery(Guid LoteId, Guid? Plano, bool PlanoEnviado) : IRequest<BaseResult<CompararDto>>;

/// <summary>
/// "O suplemento se paga?": aberta de um lote (<c>Lote</c>, com o suplemento <c>Item</c>) ou da fazenda; os números como
/// digitados (preço do kg, peso, % do peso que come, a outra dose, a arroba, o ganho com o suplemento e só com o sal).
/// </summary>
public sealed record SuplementoQuePagaQuery(Guid? Lote, long? Item, string? Preco, string? Peso, string? Pct, string? Outra, string? Arroba, string? Com,
    string? Sal) : IRequest<BaseResult<SuplementoQuePagaDto>>;
