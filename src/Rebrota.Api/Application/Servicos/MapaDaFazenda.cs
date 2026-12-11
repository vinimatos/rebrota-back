using System.Text.Json.Nodes;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// O mapa de marcar um ponto (represa, estrutura, consulta): o contorno da fazenda, os pastos e as represas com o nome e,
/// quando vem, as estruturas da manutenção com a situação de cada uma (porta do <c>Manutencao/Index.DadosDoMapa</c>).
/// </summary>
public static class MapaDaFazenda
{
    public sealed record DesenhoComTipo(DesenhoArea Desenho, TipoArea Tipo);

    public static async Task<IReadOnlyList<DesenhoComTipo>> DesenhosAsync(RepositorioAreas areas, Guid fazendaId, CancellationToken cancelamento)
    {
        var ativas = await areas.ListarDoProdutorAsync(fazendaId, cancelamento);
        var tipos = ativas.ToDictionary(a => a.Id, a => a.Tipo);
        return [.. (await areas.DesenhosAsync(tipos.Keys, cancelamento)).Where(d => !string.IsNullOrEmpty(d.GeoJson))
            .Select(d => new DesenhoComTipo(d, tipos[d.Id]))];
    }

    public static JsonObject Dados(string? contorno, IEnumerable<DesenhoComTipo> desenhos, IEnumerable<SituacaoEstrutura> situacoes, Guid fazendaId) => new()
    {
        ["contorno"] = contorno is null ? null : JsonNode.Parse(contorno),
        ["areas"] = new JsonArray([.. desenhos.Select(d => (JsonNode)new JsonObject
        {
            ["id"] = d.Desenho.Id.ToString(),
            ["nome"] = d.Desenho.Nome,
            ["agua"] = d.Tipo == TipoArea.Represa,
            ["geometria"] = JsonNode.Parse(d.Desenho.GeoJson),
        })]),
        ["estruturas"] = new JsonArray([.. situacoes.Where(s => s.Estrutura.Latitude is not null).Select(s => (JsonNode)new JsonObject
        {
            ["id"] = s.Estrutura.Id,
            ["nome"] = s.Estrutura.Nome,
            ["lat"] = s.Estrutura.Latitude,
            ["lon"] = s.Estrutura.Longitude,
            ["situacao"] = s.ProblemasAbertos.Count > 0 ? "problema" : s.RevisaoVencida ? "revisao" : "ok",
            ["link"] = $"/fazenda/{fazendaId}/manutencao/{s.Estrutura.Id}",
        })]),
    };

    public static async Task<JsonObject> MontarAsync(RepositorioFazendas fazendas, RepositorioAreas areas, Guid fazendaId,
        IEnumerable<SituacaoEstrutura> situacoes, CancellationToken cancelamento) =>
        Dados(await fazendas.ContornoAsync(fazendaId, cancelamento), await DesenhosAsync(areas, fazendaId, cancelamento), situacoes, fazendaId);
}
