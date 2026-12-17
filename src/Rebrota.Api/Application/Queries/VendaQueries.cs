using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>Vender animais do lote (<c>Animais</c> e <c>Arroba</c>: do simulador, com ponto decimal).</summary>
public sealed record VendaQuery(Guid LoteId, string? Animais, string? Arroba) : IRequest<BaseResult<VendaDto>>;

/// <summary>Vendas e margem da fazenda.</summary>
public sealed record VendasQuery : IRequest<BaseResult<VendasDto>>;

/// <summary>Vender (a venda combinada): o peso e o ganho do lote, os animais com brinco, os números de partida e os preços da região.</summary>
public sealed record VendaPorAnimalQuery(Guid LoteId) : IRequest<BaseResult<VendaPorAnimalDto>>;

/// <summary>
/// A conta da venda, sem gravar, com o combinado como digitado: pelo brinco, um peso por animal marcado (vazio: sem peso);
/// pela quantidade (<c>Pesos</c> vazio), <c>Quantidade</c> e <c>PesoMedio</c>. O dia depois de hoje é a simulação, com o
/// peso projetado. Os erros vêm dentro da resposta, para a tela mostrar o total enquanto a pessoa preenche.
/// </summary>
public sealed record ContaDaVendaQuery(Guid LoteId, IReadOnlyList<string> Pesos, string? Forma, string? Preco, string? Rendimento, string? Funrural,
    string? Comissao, string? Frete, string? Parcelas, DateOnly? PrimeiraParcela, DateOnly? Data, string? Quantidade = null, string? PesoMedio = null)
    : IRequest<BaseResult<ContaDaVendaDto>>;
