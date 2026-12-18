using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>Mandar um convite: o e-mail de quem recebe, o nome (opcional, para a saudação) e a fazenda em nome da qual vai.</summary>
public sealed record ConvidarCommand(string? Email, string? Nome, Guid? FazendaId) : IRequest<BaseResult<ConviteEnviadoDto>>;

/// <summary>Reenviar: código novo para o mesmo e-mail, o antigo deixa de valer.</summary>
public sealed record ReenviarConviteCommand(long Id) : IRequest<BaseResult<ConviteEnviadoDto>>;

/// <summary>Cancelar um convite que ainda não foi usado: o link deixa de valer e a vaga volta.</summary>
public sealed record CancelarConviteCommand(long Id) : IRequest<BaseResult<AvisoDto>>;
