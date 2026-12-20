using MediatR;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>A equipe e os dados da fazenda (porta do <c>Fazenda/Equipe</c>; só o dono e o suporte).</summary>
public sealed class EquipeQueryHandlers(ContextoDaFazenda contexto, RepositorioEquipe equipe, RepositorioPrivacidade privacidade) :
    IRequestHandler<EquipeQuery, BaseResult<EquipeDto>>,
    IRequestHandler<DadosDaFazendaQuery, BaseResult<string>>
{
    public async Task<BaseResult<EquipeDto>> Handle(EquipeQuery request, CancellationToken cancelamento) =>
        BaseResult<EquipeDto>.CreateSuccess(new EquipeDto(await equipe.ListarAsync(contexto.Id, cancelamento), contexto.EmNomeDe,
            contexto.Fazenda.DonoNome), "Equipe.");

    public async Task<BaseResult<string>> Handle(DadosDaFazendaQuery request, CancellationToken cancelamento) =>
        BaseResult<string>.CreateSuccess(await privacidade.ExportarAsync(contexto.Id, cancelamento), "Dados da fazenda.");
}

/// <summary>Os primeiros passos (porta do <c>Fazenda/PrimeirosPassos</c>): cada passo com o que fazer e o botão da tela certa.</summary>
public sealed class PrimeirosPassosQueryHandler(ContextoDaFazenda contexto, PrimeirosPassosDaFazenda passos)
    : IRequestHandler<PrimeirosPassosQuery, BaseResult<PrimeirosPassosCompletoDto>>
{
    public async Task<BaseResult<PrimeirosPassosCompletoDto>> Handle(PrimeirosPassosQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var guia = await passos.MontarAsync(contexto.Fazenda, contexto.Acesso, cancelamento);
        return BaseResult<PrimeirosPassosCompletoDto>.CreateSuccess(new PrimeirosPassosCompletoDto(guia,
            [.. guia.Passos.Select(p => new PassoCompletoDto(p, PrimeirosPassosDaFazenda.Link(id, p),
                [.. p.Pendentes.Select(i => new ItemDoPassoDto(i, PrimeirosPassosDaFazenda.LinkDoItem(id, p.Tipo, i)))]))],
            contexto.EmNomeDe), "Primeiros passos.");
    }
}
