using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>Sair: encerra a sessão do aparelho e registra no histórico. Responde que saiu mesmo com token desconhecido.</summary>
public sealed class SairCommandHandler(RepositorioSessoesApi sessoes, RepositorioUsuarios usuarios, IUsuarioAtual atual, Relogio relogio)
    : IRequestHandler<SairCommand, BaseResult<bool>>
{
    public async Task<BaseResult<bool>> Handle(SairCommand request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.TokenRenovacao))
            await sessoes.EncerrarAsync(ServicoTokens.Hash(request.TokenRenovacao), relogio.Agora, cancellationToken);
        if (atual.Autenticado)
            await usuarios.RegistrarHistoricoAsync(ResultadoAcesso.Saiu, atual.Id, "", atual.Ip, atual.Aparelho);
        return BaseResult<bool>.CreateSuccess(true, "Saiu.");
    }
}
