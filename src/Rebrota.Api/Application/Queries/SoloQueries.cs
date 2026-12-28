using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A terra de cada pasto da fazenda e os exames de solo guardados.</summary>
public sealed record SoloDaFazendaQuery : IRequest<BaseResult<SoloDaFazendaDto>>;

/// <summary>A foto ou o PDF do laudo de um exame.</summary>
public sealed record LaudoDoSoloQuery(long LaudoId) : IRequest<BaseResult<ArquivoDto>>;
