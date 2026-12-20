using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.QueryHandlers;

public sealed class ListarFazendasQueryHandler(RepositorioFazendas fazendas, IUsuarioAtual usuario)
    : IRequestHandler<ListarFazendasQuery, BaseResult<IReadOnlyList<FazendaResumoDto>>>
{
    public async Task<BaseResult<IReadOnlyList<FazendaResumoDto>>> Handle(ListarFazendasQuery request, CancellationToken cancellationToken)
    {
        // O administrador (e o suporte) vê todas; os outros, as próprias e as da equipe
        var lista = await fazendas.ListarAsync(usuario.Admin || usuario.Suporte ? null : usuario.Id, cancellationToken);
        var quem = usuario.QuemPede;
        IReadOnlyList<FazendaResumoDto> dto = [.. lista.Select(f =>
        {
            var acesso = RegrasDeAcesso.Na(f, quem);
            return new FazendaResumoDto(f.Id, f.Nome, f.Municipio, f.Uf, acesso.Dono, acesso.Papel?.Banco(), f.TarefasNaTela, f.AConferir);
        })];
        return BaseResult<IReadOnlyList<FazendaResumoDto>>.CreateSuccess(dto, "Fazendas.");
    }
}
