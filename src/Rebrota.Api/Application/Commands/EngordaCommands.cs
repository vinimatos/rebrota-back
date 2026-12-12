using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Planeja (<paramref name="CicloId"/> nulo, com <c>envio</c>) ou corrige uma engorda planejada (com a <c>versao</c>: 409
/// se outra pessoa corrigiu). Números como digitados; <paramref name="Objetivo"/>: "peso" ou "data"; a dieta final é a
/// parte de cada alimento na matéria seca (id do alimento → texto). As fases da adaptação saem da dieta final.
/// </summary>
public sealed record EngordaCommand(Guid? CicloId, string? Nome, ModalidadeCiclo? Modalidade, CategoriaCotacao? Categoria, Guid? Lote, Guid? Curral,
    string? Cabecas, string? PesoEntrada, DateOnly? DataEntrada, string? Gmd, string? Objetivo, string? PesoAlvo, DateOnly? DataSaida, string? Praca,
    string? Consumo, string? Reposicao, string? Diaria, IReadOnlyDictionary<long, string?>? Partes, Guid? Envio, DateTimeOffset? Versao)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui uma engorda (sai das telas, fica guardada).</summary>
public sealed record ExcluirEngordaCommand(Guid CicloId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>O preço da arroba que ofereceram ao produtor: entra nas cotações da fazenda, na categoria de venda da engorda (com <c>envio</c>).</summary>
public sealed record PrecoOferecidoCommand(Guid CicloId, string? PrecoArroba, DateOnly? Data, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>O que já foi feito na entrada do lote (engorda em andamento): a lista inteira, o que não vier fica por fazer.</summary>
public sealed record EntradaDaEngordaCommand(Guid CicloId, IReadOnlyList<ItemEntrada>? Feito) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Começa a engorda planejada: o lote vai inteiro para o curral no dia, com o peso de entrada e o que já foi feito na entrada.</summary>
public sealed record ComecarEngordaCommand(Guid CicloId, Guid? Lote, Guid? Curral, DateOnly? Data, string? PesoEntrada, IReadOnlyList<ItemEntrada>? Entrada)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// Lança (com <c>envio</c>) ou corrige (com a <c>versao</c>) o trato de um dia: a leitura do cocho (0 a 4) e das fezes, os
/// doentes, o bebedouro, a sobra e, se não foi o que o app falou, o quilo de cada alimento para o lote (id → texto).
/// </summary>
public sealed record TratoCommand(Guid CicloId, DateOnly? Data, int? Cocho, int? Fezes, string? Doentes, bool? Bebedouro, string? Sobra,
    IReadOnlyDictionary<long, string?>? Kg, Guid? Envio, DateTimeOffset? Versao) : IRequest<BaseResult<AvisoDto>>;
