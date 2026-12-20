using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>Grava a inscrição do navegador de quem entrou (o que <c>PushSubscription</c> dá: o endereço e as duas chaves).</summary>
public sealed record RegistrarAparelhoCommand(string? Endpoint, string? P256dh, string? Auth) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira a inscrição do navegador (desmarcou "Receber avisos do app no celular" ou saiu da conta).</summary>
public sealed record RemoverAparelhoCommand(string? Endpoint) : IRequest<BaseResult<AvisoDto>>;
