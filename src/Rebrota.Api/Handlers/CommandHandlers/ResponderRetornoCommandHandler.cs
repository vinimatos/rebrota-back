using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>"Isso bate?": a área tem de ser ativa e desta fazenda (área de outra fazenda responde 404).</summary>
public sealed class ResponderRetornoCommandHandler(RepositorioAreas areas, RepositorioRetornos retornos, ContextoDaFazenda contexto,
    IUsuarioAtual usuario, Relogio relogio) : IRequestHandler<ResponderRetornoCommand, BaseResult<RetornoDto>>
{
    public async Task<BaseResult<RetornoDto>> Handle(ResponderRetornoCommand request, CancellationToken cancellationToken)
    {
        if (await areas.ObterAsync(request.AreaId, cancellationToken) is not { Ativa: true } area || area.FazendaId != contexto.Fazenda.Id)
            return BaseResult<RetornoDto>.NaoEncontrado("Área não encontrada.");
        if (!ValoresBanco.TentarDoBanco<RespostaRetorno>(request.Resposta ?? "", out var resposta))
            return BaseResult<RetornoDto>.CreateFailure(new Dictionary<string, string> { ["resposta"] = "Escolha bate, nao_bate ou nao_sei." });

        var hoje = relogio.Hoje;
        var id = await retornos.ResponderAsync(area.Id, usuario.Id, hoje, resposta, cancellationToken);
        return BaseResult<RetornoDto>.CreateSuccess(new RetornoDto(id, hoje, resposta.Banco()), "Recebemos a sua resposta.");
    }
}
