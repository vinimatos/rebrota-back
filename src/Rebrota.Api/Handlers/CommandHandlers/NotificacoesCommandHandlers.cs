using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>O sino (porta de <c>OnGetAbrir</c> e <c>OnPostTodas</c> de <c>Notificacoes/Index</c>): abrir uma (marca como lida) e marcar todas como vistas.</summary>
public sealed class NotificacoesCommandHandlers(RepositorioNotificacoes notificacoes, IUsuarioAtual usuario) :
    IRequestHandler<AbrirNotificacaoCommand, BaseResult<NotificacaoAbertaDto>>,
    IRequestHandler<MarcarNotificacoesCommand, BaseResult<AvisoDto>>
{
    /// <summary>Só caminho do próprio sistema ("/fazenda/..."): nunca endereço de fora nem "//outro.site".</summary>
    public static bool Local(string? link) =>
        link is { Length: > 0 } && link[0] == '/' && (link.Length == 1 || (link[1] != '/' && link[1] != '\\'));

    public async Task<BaseResult<NotificacaoAbertaDto>> Handle(AbrirNotificacaoCommand q, CancellationToken cancelamento)
    {
        var (existe, link) = await notificacoes.AbrirAsync(q.Notificacao, usuario.Id, cancelamento);
        if (!existe) return BaseResult<NotificacaoAbertaDto>.NaoEncontrado("Notificação não encontrada.");
        return BaseResult<NotificacaoAbertaDto>.CreateSuccess(new(Local(link) ? link! : "/notificacoes"));
    }

    public async Task<BaseResult<AvisoDto>> Handle(MarcarNotificacoesCommand q, CancellationToken cancelamento)
    {
        await notificacoes.MarcarTodasAsync(usuario.Id, cancelamento);
        const string titulo = "Todas as notificações foram marcadas como vistas.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo), titulo);
    }
}
