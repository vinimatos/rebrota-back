using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// A fazenda de uma área, lote ou animal, com a regra de acesso da tela para onde a pessoa vai: quem não abriria a tela
/// recebe 404, como se o item não existisse. A área segue as telas do pasto (só quem é da fazenda); a represa, a tela
/// Água (quem vê a fazenda); o lote e o animal, os dados do produtor (o administrador comum não vê).
/// </summary>
public sealed class OndeFicaQueryHandlers(RepositorioFazendas fazendas, RepositorioAreas areas, RepositorioGado gado, RepositorioAnimais animais,
    IUsuarioAtual usuario)
    : IRequestHandler<FazendaDaAreaQuery, BaseResult<OndeFicaDto>>,
      IRequestHandler<FazendaDoLoteQuery, BaseResult<OndeFicaDto>>,
      IRequestHandler<FazendaDoAnimalQuery, BaseResult<OndeFicaDto>>
{
    public async Task<BaseResult<OndeFicaDto>> Handle(FazendaDaAreaQuery request, CancellationToken cancelamento)
    {
        if (await areas.ObterAsync(request.AreaId, cancelamento) is not { } area)
            return BaseResult<OndeFicaDto>.NaoEncontrado("Área não encontrada.");
        var represa = area.Tipo == TipoArea.Represa;
        // A área que saiu da lista (dividida, juntada) também responde: a tela dela diz para onde ir
        return await AcessoAsync(area.FazendaId, cancelamento) is { } acesso
               && RegrasDeAcesso.Decidir(acesso, UsoDaFazenda.Ler) == DecisaoDeAcesso.Liberado && (represa || acesso.DaFazenda)
            ? BaseResult<OndeFicaDto>.CreateSuccess(new(area.FazendaId, represa))
            : BaseResult<OndeFicaDto>.NaoEncontrado("Área não encontrada.");
    }

    public async Task<BaseResult<OndeFicaDto>> Handle(FazendaDoLoteQuery request, CancellationToken cancelamento) =>
        await gado.ObterAsync(request.LoteId, cancelamento) is { } lote && await VeOGadoAsync(lote.FazendaId, cancelamento)
            ? BaseResult<OndeFicaDto>.CreateSuccess(new(lote.FazendaId, false))
            : BaseResult<OndeFicaDto>.NaoEncontrado("Lote não encontrado.");

    public async Task<BaseResult<OndeFicaDto>> Handle(FazendaDoAnimalQuery request, CancellationToken cancelamento) =>
        await animais.ObterAsync(request.AnimalId, cancelamento) is { } animal && await VeOGadoAsync(animal.FazendaId, cancelamento)
            ? BaseResult<OndeFicaDto>.CreateSuccess(new(animal.FazendaId, false))
            : BaseResult<OndeFicaDto>.NaoEncontrado("Animal não encontrado.");

    private async Task<AcessoNaFazenda?> AcessoAsync(Guid fazendaId, CancellationToken cancelamento) =>
        await fazendas.ObterAsync(fazendaId, cancelamento) is { } fazenda ? RegrasDeAcesso.Na(fazenda, usuario.QuemPede) : null;

    private async Task<bool> VeOGadoAsync(Guid fazendaId, CancellationToken cancelamento) =>
        await AcessoAsync(fazendaId, cancelamento) is { } acesso
        && RegrasDeAcesso.Decidir(acesso, UsoDaFazenda.Ler, dadosDoProdutor: true) == DecisaoDeAcesso.Liberado;
}
