using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Queries;

/// <summary>"O que ele come" (<c>Trocar</c>: o registro que vai ser trocado; <c>Corrigir</c>: o que vai ser corrigido).</summary>
public sealed record RacaoQuery(Guid LoteId, long? Trocar, long? Corrigir) : IRequest<BaseResult<RacaoDto>>;

/// <summary>A nota do corpo do lote.</summary>
public sealed record EscoreQuery(Guid LoteId) : IRequest<BaseResult<EscoreDto>>;

/// <summary>A água do lote (<c>Nova</c>: a represa que acabou de ser cadastrada por esta tela).</summary>
public sealed record AguaDoLoteQuery(Guid LoteId, Guid? Nova) : IRequest<BaseResult<AguaDoLoteDto>>;

/// <summary>A cor do olho (Famacha) do lote, com o histórico.</summary>
public sealed record FamachaQuery(Guid LoteId) : IRequest<BaseResult<FamachaDto>>;

/// <summary>A folha da guia de trânsito para <c>Animais</c> do lote (todos, quando não vem), indo para <c>Finalidade</c>.</summary>
public sealed record GuiaQuery(Guid LoteId, int? Animais, FinalidadeGuia Finalidade) : IRequest<BaseResult<GuiaDto>>;

/// <summary>Raça, fase das fêmeas e descarte do lote.</summary>
public sealed record DetalheDoLoteQuery(Guid LoteId) : IRequest<BaseResult<DetalheDoLoteDto>>;

/// <summary>Os animais do lote pelo brinco.</summary>
public sealed record AnimaisDoLoteQuery(Guid LoteId) : IRequest<BaseResult<AnimaisDoLoteDto>>;
