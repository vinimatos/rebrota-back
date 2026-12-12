using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Queries;

/// <summary>Alimentação e estoque, com o filtro dos lançamentos: o produto ("tipo|nome"), o tipo, os excluídos, a ordem ("antigos") e a página.</summary>
public sealed record EstoqueQuery(string? Produto, string? Tipo, bool Excluidos, string? Ordem, int? Pagina) : IRequest<BaseResult<EstoqueDto>>;

/// <summary>
/// Um lançamento do estoque: novo (<c>Movimento</c> nulo; <c>Produto</c> escolhido e, na compra vinda do simulador, o
/// tipo, o nome, os kg e o valor) ou aberto para corrigir.
/// </summary>
public sealed record MovimentoEstoqueQuery(TipoMovimento Tipo, long? Movimento, string? Produto, TipoSuplemento? TipoProduto, string? Nome, string? Kg,
    string? Valor) : IRequest<BaseResult<MovimentoEstoqueDto>>;

/// <summary>O estoque mínimo de cada produto (<c>Produto</c>: o que vem primeiro).</summary>
public sealed record MinimoEstoqueQuery(string? Produto) : IRequest<BaseResult<MinimoEstoqueDto>>;

/// <summary>Palma e capineira no campo.</summary>
public sealed record CampoQuery : IRequest<BaseResult<CampoDto>>;

/// <summary>As calculadoras de comida (nada é gravado): os números como digitados.</summary>
public sealed record CalculadorasQuery(string? SilagemTarefas, string? SilagemPorTarefa, string? SilagemPerdas, string? SilagemKgDia, string? PalmaKgAnimal,
    string? PalmaAnimais, string? PalmaDias, string? PalmaPorTarefa, string? ProduzirCusto, string? ProduzirToneladas, string? ComprarPrecoKg)
    : IRequest<BaseResult<CalculadorasDto>>;
