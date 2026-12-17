using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>Vender animais do lote (<c>Animais</c> e <c>Arroba</c>: do simulador, com ponto decimal).</summary>
public sealed record VendaQuery(Guid LoteId, string? Animais, string? Arroba) : IRequest<BaseResult<VendaDto>>;

/// <summary>Vendas e margem da fazenda.</summary>
public sealed record VendasQuery : IRequest<BaseResult<VendasDto>>;

/// <summary>Vender pelo brinco: os animais do lote com o último peso, os números de partida e o preço da região.</summary>
public sealed record VendaPorAnimalQuery(Guid LoteId) : IRequest<BaseResult<VendaPorAnimalDto>>;

/// <summary>
/// A conta da venda pelo brinco, sem gravar: um peso por animal marcado (vazio: sem peso) e o combinado, como digitados.
/// Os erros vêm dentro da resposta, para a tela mostrar o total enquanto a pessoa preenche.
/// </summary>
public sealed record ContaDaVendaQuery(Guid LoteId, IReadOnlyList<string> Pesos, string? Forma, string? Preco, string? Rendimento, string? Funrural,
    string? Comissao, string? Frete, string? Parcelas, DateOnly? PrimeiraParcela, DateOnly? Data) : IRequest<BaseResult<ContaDaVendaDto>>;
