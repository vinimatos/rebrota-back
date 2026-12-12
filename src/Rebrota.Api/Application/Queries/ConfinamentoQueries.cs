using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Queries;

/// <summary>O confinamento: os currais, as engordas no curral (todos veem) e as planejadas (o vaqueiro não vê).</summary>
public sealed record ConfinamentoQuery : IRequest<BaseResult<ConfinamentoDto>>;

/// <summary>O formulário do curral: novo (<paramref name="CurralId"/> nulo) ou preenchido para corrigir.</summary>
public sealed record CurralQuery(Guid? CurralId) : IRequest<BaseResult<CurralFormDto>>;

/// <summary>Os números do confinamento da fazenda; <paramref name="Editar"/>: a chave do número aberto para mudar, com o histórico.</summary>
public sealed record NumerosDoConfinamentoQuery(string? Editar) : IRequest<BaseResult<NumerosDoConfinamentoDto>>;

/// <summary>Os alimentos do confinamento, com o preço em uso, e os do catálogo que a fazenda ainda não tem.</summary>
public sealed record AlimentosQuery : IRequest<BaseResult<AlimentosDto>>;

/// <summary>Um alimento: novo (<paramref name="AlimentoId"/> nulo) ou o da fazenda, com os preços e o histórico.</summary>
public sealed record AlimentoQuery(long? AlimentoId) : IRequest<BaseResult<AlimentoDto>>;

/// <summary>
/// Conferir uma dieta: o peso vivo, as cabeças, o modo e a parte de cada alimento na matéria seca (o id do alimento e o
/// texto digitado; no endereço do protótipo, <c>p{id}</c>). Sem o peso, só o formulário. Não grava nada.
/// </summary>
public sealed record DietaQuery(string? Peso, string? Cabecas, ModoConferencia? Modo, IReadOnlyDictionary<long, string> Partes, bool Conferir)
    : IRequest<BaseResult<DietaDto>>;
