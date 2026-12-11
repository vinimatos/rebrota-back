using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>O detalhe de uma área (pasto, caatinga ou piquete; a represa fica na tela Água).</summary>
public sealed record AreaDetalheQuery(Guid AreaId) : IRequest<BaseResult<AreaDetalheDto>>;

/// <summary>A foto de um retorno de campo da área.</summary>
public sealed record FotoDoRetornoQuery(Guid AreaId, long RetornoId) : IRequest<BaseResult<ArquivoDto>>;

/// <summary>A foto de uma medida ("medida") ou de um corte ("corte") do capim da área.</summary>
public sealed record FotoDoCapimQuery(Guid AreaId, string De, long FotoId) : IRequest<BaseResult<ArquivoDto>>;

/// <summary>"Quando você tirou o gado deste pasto?", já preenchido.</summary>
public sealed record SaidasQuery(Guid AreaId) : IRequest<BaseResult<SaidasDto>>;
