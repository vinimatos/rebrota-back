using System.Text.Json.Nodes;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using static Rebrota.Api.Application.Servicos.DadosMapa;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// O que "Separar pastos", "Tirar cerca" e "Mudar cerca de lugar" têm em comum (porta das partes repetidas de
/// <c>Fazenda/Dividir</c>, <c>Juntar</c> e <c>MudarCerca</c>): os pastos que entram, os mapas de cada passo, os lotes dos
/// pastos que mudam e a escolha dos dois pastos ("idA,idB").
/// </summary>
public sealed class CercasDaFazenda(ContextoDaFazenda contexto, RepositorioFazendas fazendas, RepositorioAreas areas, RepositorioDivisao divisao,
    RepositorioGado gado, Relogio relogio)
{
    /// <summary>Pastos que podem ser separados ou juntados (pasto, caatinga e piquete ativos), pelo nome.</summary>
    public async Task<IReadOnlyList<Area>> PastosAsync(CancellationToken cancelamento) =>
        [.. (await areas.ListarDoProdutorAsync(contexto.Id, cancelamento)).Where(a => a.Tipo != TipoArea.Represa)
            .OrderBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase)];

    public static PastoDaCercaDto Pasto(Area area) => new(area.Id, area.Nome, Formatos.Tarefas(area.TarefasNaTela), area.Tipo, area.ReservaLegal);

    public static DivisaoFeitaDto Divisao(DivisaoArea d) =>
        new(d.Id, d.AreaOriginalId, d.OriginalNome, d.AreaAId, d.NomeA, d.AreaBId, d.NomeB, d.Data, d.Aprovada,
            Formatos.Tarefas(d.TarefasA), Formatos.Tarefas(d.TarefasB));

    /// <summary>O dia de um momento, no fuso da fazenda.</summary>
    public DateOnly Dia(DateTimeOffset momento) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(momento, relogio.Fuso).DateTime);

    /// <summary>Um momento por extenso, para as frases ("17 de novembro").</summary>
    public string Quando(DateTimeOffset momento) => Formatos.Data(Dia(momento), relogio.Hoje);

    /// <summary>Os lotes que estão nas áreas dadas (só para quem vê o gado; vazio para os outros).</summary>
    public async Task<IReadOnlyList<LoteNaCercaDto>> LotesAsync(IReadOnlyCollection<Guid> naAreas, CancellationToken cancelamento)
    {
        if (!contexto.VeGado) return [];
        return [.. (await gado.ListarDaFazendaAsync(contexto.Id, cancelamento))
            .Where(l => l.AreaId is { } a && naAreas.Contains(a))
            .Select(l => new LoteNaCercaDto(l.Id, l.Nome, l.Quantidade, l.AreaId, l.AreaNome, l.Categoria))];
    }

    /// <summary>O mapa com o contorno da fazenda.</summary>
    public async Task<JsonObject> MapaAsync(IEnumerable<AreaNoMapa> lista, string? linha, bool marcar, bool escolher = false, string? cerca = null,
        IEnumerable<CercaEntrePastos>? cercas = null, CancellationToken cancelamento = default) =>
        MontarDivisao(await fazendas.ContornoAsync(contexto.Id, cancelamento), lista, linha, marcar, escolher, cerca, cercas: cercas);

    /// <summary>As áreas dadas em cinza, só de referência.</summary>
    public async Task<List<AreaNoMapa>> ReferenciaAsync(IEnumerable<Guid> ids, CancellationToken cancelamento) =>
        [.. (await areas.DesenhosAsync(ids, cancelamento)).Select(d => new AreaNoMapa(d.Nome, "", CorReferencia, d.GeoJson))];

    /// <summary>
    /// A área de "Separar pastos": ativa, desta fazenda, não represa e ainda não dividida; com <paramref name="refazer"/>
    /// ("mudar a linha"), a divisão tem de valer hoje e ser desta área. Nulo: 404.
    /// </summary>
    public async Task<(Area Alvo, DivisaoArea? Substituida)?> AlvoDaDivisaoAsync(Guid areaId, Guid? refazer, CancellationToken cancelamento)
    {
        if (refazer is { } id)
        {
            if (await divisao.EditavelAsync(contexto.Id, id, cancelamento) is not { } substituida || substituida.AreaOriginalId != areaId) return null;
            return await areas.ObterAsync(areaId, cancelamento) is { } original ? (original, substituida) : null;
        }
        return await divisao.AreaParaDividirAsync(contexto.Id, areaId, cancelamento) is { } alvo ? (alvo, null) : null;
    }

    /// <summary>
    /// A área que está sendo separada em destaque e as outras em cinza, só de referência. Na troca da divisão, a área
    /// inteira (desativada) entra no lugar das partes antigas.
    /// </summary>
    public async Task<List<AreaNoMapa>> ReferenciaDaDivisaoAsync(Area alvo, DivisaoArea? substituida, CancellationToken cancelamento)
    {
        var ativas = await areas.ListarDoProdutorAsync(contexto.Id, cancelamento);
        var ids = ativas.Select(a => a.Id).Where(i => substituida is not { } s || (i != s.AreaAId && i != s.AreaBId)).Append(alvo.Id).Distinct();
        var desenhos = await areas.DesenhosAsync(ids, cancelamento);
        return [.. desenhos.OrderBy(d => d.Id == alvo.Id).Select(d => d.Id == alvo.Id
            ? new AreaNoMapa(d.Nome, Formatos.Tarefas(alvo.TarefasNaTela), CorAlvo, d.GeoJson, Foco: true)
            : new AreaNoMapa(d.Nome, "", CorReferencia, d.GeoJson))];
    }

    /// <summary>Os lotes da área que está sendo separada (na troca da divisão, eles estão nas partes antigas).</summary>
    public Task<IReadOnlyList<LoteNaCercaDto>> LotesDaDivisaoAsync(Area alvo, DivisaoArea? substituida, CancellationToken cancelamento) =>
        LotesAsync(substituida is { } s ? [alvo.Id, s.AreaAId, s.AreaBId] : [alvo.Id], cancelamento);

    /// <summary>
    /// A escolha de "Tirar cerca" e "Mudar cerca de lugar": cada pasto só com o nome (o tamanho fica na lista, e o rótulo
    /// menor deixa as cercas à vista) e as cercas entre vizinhos para tocar.
    /// </summary>
    public async Task<EscolherCercaDto> EscolhaAsync(IReadOnlyList<Area> pastos, IReadOnlyList<Guid> escolhidos, decimal tarefasMinimas,
        CancellationToken cancelamento)
    {
        var cercas = await divisao.CercasEntreVizinhosAsync(contexto.Id, cancelamento);
        var desenhos = await areas.DesenhosAsync(pastos.Select(a => a.Id), cancelamento);
        var mapa = await MapaAsync(desenhos.Select(d => new AreaNoMapa(d.Nome, "", CorParte1, d.GeoJson, Id: d.Id)), linha: null, marcar: false,
            escolher: true, cercas: cercas, cancelamento: cancelamento);
        return new([.. pastos.Select(Pasto)], [.. cercas.Select(c => new CercaEntrePastosDto(c.Par, c.AreaA, c.NomeA, c.AreaB, c.NomeB))],
            [.. escolhidos.Where(e => pastos.Any(p => p.Id == e)).Distinct().Take(2)], mapa, tarefasMinimas, contexto.EmNomeDe);
    }

    /// <summary>
    /// Os dois pastos escolhidos: a cerca ("idA,idB", tocada no mapa ou escolhida na lista) vale mais que a lista de
    /// áreas. Nulo quando não são dois pastos diferentes desta fazenda.
    /// </summary>
    public static (Area A, Area B)? Escolhidos(IReadOnlyList<Area> pastos, IReadOnlyList<Guid>? areasEscolhidas, string? cerca)
    {
        var ids = LerPar(cerca) ?? [.. (areasEscolhidas ?? []).Distinct()];
        if (ids.Count != 2) return null;
        var a = pastos.FirstOrDefault(p => p.Id == ids[0]);
        var b = pastos.FirstOrDefault(p => p.Id == ids[1]);
        return a is null || b is null ? null : (a, b);
    }

    /// <summary>Os dois pastos do valor da escolha ("idA,idB"); nulo quando não vem uma cerca válida.</summary>
    public static List<Guid>? LerPar(string? par)
    {
        var partes = (par ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return partes.Length == 2 && Guid.TryParse(partes[0], out var a) && Guid.TryParse(partes[1], out var b) && a != b ? [a, b] : null;
    }

    /// <summary>O motivo que o mapa manda quando barra o "Terminar cerca" (a medição dos erros da marcação).</summary>
    public static ResultadoTentativa? ResultadoBarrada(string? motivo) => motivo switch
    {
        "poucos" => ResultadoTentativa.BarradaPoucos,
        "no" => ResultadoTentativa.BarradaNo,
        "inicio" => ResultadoTentativa.BarradaInicio,
        "fim" => ResultadoTentativa.BarradaFim,
        _ => null,
    };

    public static IReadOnlyList<ParteDaCercaDto> Partes(IReadOnlyList<ParteDaArea> partes) =>
        [.. partes.Select((p, i) => new ParteDaCercaDto(i + 1, Formatos.Tarefas(p.Tarefas)))];
}
