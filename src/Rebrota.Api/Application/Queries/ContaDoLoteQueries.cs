using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>
/// A compra e as metas do lote. Na primeira vez, os números da calculadora "É uma boa compra?" vêm com ponto decimal
/// (<c>Valor</c>, <c>Animais</c>...); <c>RecriaEnviada</c>: a calculadora mandou a meta da recria (mesmo vazia).
/// </summary>
public sealed record ContaDoLoteQuery(Guid LoteId, string? Valor, string? Animais, string? Peso, string? Recria, bool RecriaEnviada, string? Venda,
    string? Ganho, string? GanhoEngorda, string? Suplemento, string? Custo) : IRequest<BaseResult<ContaDoLoteFormDto>>;

/// <summary>"É uma boa compra?": os números como digitados (em branco: não informado).</summary>
public sealed record CompraQuery(string? Categoria, string? Animais, string? Preco, string? Peso, string? Ganho, string? Venda, string? Recria,
    string? GanhoEngorda, string? Suplemento, string? Custo, string? Arroba) : IRequest<BaseResult<CompraDto>>;
