using System.Text.Json.Nodes;
using Rebrota.Api.Application.Dto;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>O que as telas da manutenção dividem: o mapa, a estrutura em palavras e as ocorrências (o custo só para quem vê dinheiro).</summary>
public static class ManutencaoNaTela
{
    /// <summary>O mapa: o contorno, as áreas ativas desenhadas (pastos e represas) e as estruturas com ponto.</summary>
    public static async Task<MapaDaManutencaoDto> MapaAsync(Guid fazendaId, RepositorioFazendas fazendas, RepositorioAreas areas,
        IEnumerable<SituacaoEstrutura> situacoes, CancellationToken cancelamento)
    {
        var contorno = await fazendas.ContornoAsync(fazendaId, cancelamento);
        var ativas = await areas.ListarDoProdutorAsync(fazendaId, cancelamento);
        var tipos = ativas.ToDictionary(a => a.Id, a => a.Tipo);
        var desenhos = (await areas.DesenhosAsync(tipos.Keys, cancelamento)).Where(d => !string.IsNullOrEmpty(d.GeoJson))
            .Select(d => new DesenhoNoMapaDto(d.Id, d.Nome, tipos[d.Id] == TipoArea.Represa, JsonNode.Parse(d.GeoJson))).ToList();
        var estruturas = situacoes.Where(s => s.Estrutura.Latitude is not null && s.Estrutura.Longitude is not null)
            .Select(s => new EstruturaNoMapaDto(s.Estrutura.Nome, s.Estrutura.Latitude!.Value, s.Estrutura.Longitude!.Value,
                s.ProblemasAbertos.Count > 0 ? "problema" : s.RevisaoVencida ? "revisao" : "ok", Link(fazendaId, s.Estrutura.Id))).ToList();
        return new(contorno is null ? null : JsonNode.Parse(contorno), desenhos, estruturas);
    }

    public static string Link(Guid fazendaId, long estrutura) => $"/fazenda/{fazendaId}/manutencao/{estrutura}";

    /// <summary>A medida quando ela já diz o tipo ("34 cochos de 0,85 m"); senão o tipo, com a medida depois ("Bebedouro · 1.000 litros").</summary>
    public static string OQueE(ServicoManutencao regras, Estrutura e) => regras.Medida(e) switch
    {
        null => e.Tipo.Nome(),
        var medida when e.Tipo == TipoEstrutura.Bebedouro && e.Quantidade == 1 => $"{e.Tipo.Nome()} · {medida}",
        var medida => medida,
    };

    public static OcorrenciaDto Ocorrencia(Guid fazendaId, Ocorrencia o, bool veDinheiro) => new(o.Id, o.Tipo, o.Tipo.Nome(), o.Data, o.Descricao,
        veDinheiro ? o.Custo : null, o.ProximaRevisao, o.Quantidade,
        o.TemFoto ? $"/api/v1/fazendas/{fazendaId}/manutencao/{o.EstruturaId}/ocorrencias/{o.Id}/foto" : null);

    public static SituacaoDaEstruturaDto Situacao(Guid fazendaId, SituacaoEstrutura s, ServicoManutencao regras, bool veDinheiro) => new(s.Estrutura,
        OQueE(regras, s.Estrutura), regras.Medida(s.Estrutura), [.. s.ProblemasAbertos.Select(o => Ocorrencia(fazendaId, o, veDinheiro))], s.ProximaRevisao,
        s.RevisaoVencida, s.EmOrdem, s.Afetados, s.EmUso, s.Ultima is { } u ? Ocorrencia(fazendaId, u, veDinheiro) : null, Link(fazendaId, s.Estrutura.Id),
        s.Estrutura.Tipo.Nome());
}
