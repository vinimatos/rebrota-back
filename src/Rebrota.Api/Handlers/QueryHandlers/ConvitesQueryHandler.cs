using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// A tela "Convidar fazendeiros": se a pessoa pode mandar um convite agora (e a frase de por que não), o limite e
/// quantos cabem, as fazendas de que é dona e os convites que mandou.
/// </summary>
public sealed class ConvitesQueryHandler(RepositorioConvites convites, ConvitesDaPessoa regras, IUsuarioAtual atual)
    : IRequestHandler<ConvitesQuery, BaseResult<ConvitesDto>>
{
    public async Task<BaseResult<ConvitesDto>> Handle(ConvitesQuery request, CancellationToken cancellationToken)
    {
        if (await regras.AvaliarAsync(atual.Id, cancellationToken) is not { } a) return BaseResult<ConvitesDto>.NaoEncontrado("Acesso não encontrado.");
        var lista = a.Convida ? await convites.ListarDaPessoaAsync(atual.Id, ConvitesDaPessoa.NaLista, cancellationToken) : [];
        return BaseResult<ConvitesDto>.CreateSuccess(new ConvitesDto(a.Convida, a.Bloqueio is null,
            a.Bloqueio is { } b ? regras.Recusa(b, a.Limite) : null,
            a.Limite, LimiteDeConvites.Restantes(a.Limite, a.Contagem.Ocupados), RegrasConvite.DiasPadrao,
            [.. a.Fazendas.Select(f => new FazendaParaConvidarDto(f.Id, f.Nome))], a.FazendaObrigatoria,
            [.. lista.Select(regras.Dto)]));
    }
}
