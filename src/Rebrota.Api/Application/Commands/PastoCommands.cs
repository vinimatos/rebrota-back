using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// "Isso bate?" de uma área: <c>bate</c>, <c>nao_bate</c> ou <c>nao_sei</c>. Um por pessoa, área e dia: responder de
/// novo no mesmo dia troca a resposta (o reenvio do celular sem sinal não duplica).
/// </summary>
public sealed record ResponderRetornoCommand(Guid AreaId, string? Resposta) : IRequest<BaseResult<RetornoDto>>;
