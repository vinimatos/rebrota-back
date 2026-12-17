using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Authorization;

/// <summary>
/// Item da fazenda vindo da rota ou do corpo (área, represa, lote): só vale se for desta fazenda, a já conferida pelo
/// <see cref="AcessoFazendaAttribute"/>. Nulo: não existe ou é de outra fazenda, e o handler responde 404 do mesmo jeito.
/// </summary>
public sealed class ItensDaFazenda(ContextoDaFazenda contexto, RepositorioAreas areas, RepositorioGado gado, RepositorioAnimais animais)
{
    /// <summary>Uma área ativa desta fazenda (pasto, caatinga, piquete ou represa).</summary>
    public async Task<Area?> AreaAsync(Guid areaId, CancellationToken cancelamento) =>
        await areas.ObterAsync(areaId, cancelamento) is { Ativa: true } area && area.FazendaId == contexto.Id ? area : null;

    /// <summary>Uma área desta fazenda, ativa ou não (o histórico de uma área que saiu).</summary>
    public async Task<Area?> AreaMesmoInativaAsync(Guid areaId, CancellationToken cancelamento) =>
        await areas.ObterAsync(areaId, cancelamento) is { } area && area.FazendaId == contexto.Id ? area : null;

    /// <summary>
    /// A mensagem do 404 de uma área. A que saiu da lista desta fazenda (dividida, juntada, cerca mudada ou represa
    /// tirada) diz para onde a tela vai: a lista de agora (<c>/fazenda/{id}/pastos</c> ou, a represa, <c>/agua</c>). O
    /// celular pode ter guardado a lista de antes e abrir a área que já saiu. A que não existe ou é de outra fazenda
    /// fica só com a <paramref name="mensagem"/>.
    /// </summary>
    public async Task<string> NaoEncontradaAsync(Guid areaId, string mensagem, CancellationToken cancelamento) =>
        await AreaMesmoInativaAsync(areaId, cancelamento) is { Ativa: false } area
            ? area.Tipo == TipoArea.Represa
                ? $"Esta represa saiu da lista: /fazenda/{contexto.Id}/agua"
                : $"Este pasto mudou: /fazenda/{contexto.Id}/pastos"
            : mensagem;

    /// <summary>Uma represa ativa desta fazenda.</summary>
    public async Task<Area?> RepresaAsync(Guid areaId, CancellationToken cancelamento) =>
        await AreaAsync(areaId, cancelamento) is { Tipo: TipoArea.Represa } represa ? represa : null;

    /// <summary>Um lote desta fazenda; o encerrado só quando pedido (o detalhe abre, os formulários não).</summary>
    public async Task<Lote?> LoteAsync(Guid loteId, CancellationToken cancelamento, bool incluirEncerrados = false) =>
        await gado.ObterAsync(loteId, cancelamento) is { } lote && lote.FazendaId == contexto.Id && (lote.Ativo || incluirEncerrados) ? lote : null;

    /// <summary>Um animal desta fazenda, ativo ou já tirado do cadastro (a ficha abre só para consulta).</summary>
    public async Task<Animal?> AnimalAsync(Guid animalId, CancellationToken cancelamento) =>
        await animais.ObterAsync(animalId, cancelamento) is { } animal && animal.FazendaId == contexto.Id ? animal : null;
}
