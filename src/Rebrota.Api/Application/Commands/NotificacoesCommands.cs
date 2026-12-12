using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>Abre a notificação: marca como lida e devolve a tela dela.</summary>
public sealed record AbrirNotificacaoCommand(long Notificacao) : IRequest<BaseResult<NotificacaoAbertaDto>>;

/// <summary>Marca todas as notificações como vistas.</summary>
public sealed record MarcarNotificacoesCommand : IRequest<BaseResult<AvisoDto>>;
