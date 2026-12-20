using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Handlers.CommandHandlers;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Handlers.QueryHandlers;

public sealed class ObterEuQueryHandler(RepositorioUsuarios usuarios, SessoesDaConta sessoes, IUsuarioAtual atual)
    : IRequestHandler<ObterEuQuery, BaseResult<UsuarioDto>>
{
    public async Task<BaseResult<UsuarioDto>> Handle(ObterEuQuery request, CancellationToken cancellationToken) =>
        await usuarios.ObterAsync(atual.Id, cancellationToken) is { } usuario
            ? BaseResult<UsuarioDto>.CreateSuccess(await sessoes.DtoAsync(usuario, cancellationToken), "Conta.")
            : BaseResult<UsuarioDto>.CreateFailure("Entre de novo.", Shared.TipoErro.NaoAutenticado);
}
