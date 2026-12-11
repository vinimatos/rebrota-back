using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>Manejo e protocolos: os protocolos da fazenda, o catálogo recortado pelo que o dono cria e as correções.</summary>
public sealed record ProtocolosQuery : IRequest<BaseResult<ProtocolosDto>>;

/// <summary>Um protocolo: novo (<c>Protocolo</c> nulo) ou aberto para corrigir ou excluir.</summary>
public sealed record ProtocoloQuery(long? Protocolo) : IRequest<BaseResult<ProtocoloFormDto>>;
