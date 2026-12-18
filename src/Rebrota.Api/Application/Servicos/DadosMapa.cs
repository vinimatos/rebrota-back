using System.Text.Json.Nodes;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// O mapa como o front desenha (Leaflet): contorno da fazenda e o desenho de cada área em GeoJSON (EPSG:4674, direto do
/// PostGIS), pintado pela cor do selo, com o nome (o do produtor) e o selo por cima. Os links são as telas do front.
/// </summary>
public static class DadosMapa
{
    /// <summary>
    /// Cor de cada situação no mapa; a legenda sempre leva o texto. É a escala do selo (verde, normal, seco, muito seco)
    /// em tons que aparecem em cima da foto do satélite: o cinza e os marrons do selo somem na caatinga e na terra seca,
    /// e o cinza parece sombra de nuvem. Normal é branco (nada a fazer), seco é âmbar e muito seco é vermelho, cada um
    /// com claridade diferente (quem não distingue verde de vermelho também separa). Sem foto não tem cor de situação: o
    /// front desenha só o contorno tracejado (<see cref="CorSemFoto"/>).
    /// </summary>
    public static string CorMapa(Selo selo) => selo switch
    {
        Selo.Bom => "#16a34a",
        Selo.Normal => "#f5f5f4",
        Selo.Atencao => "#f59e0b",
        Selo.Critico => "#dc2626",
        _ => CorSemFoto,
    };

    /// <summary>Sem foto boa (ou sem o normal da época): o front desenha esta cor só como contorno tracejado, quase sem preenchimento.</summary>
    public const string CorSemFoto = "#57534e";

    /// <summary>Azul das represas no mapa (sky-500), com o rótulo da água por cima.</summary>
    public const string CorDaAgua = "#0ea5e9";

    /// <param name="fazendaId">Com ele, o toque na represa leva à ficha dela na tela Água.</param>
    /// <param name="tarefas">Tamanho de cada área, já em texto ("291 tarefas"), para o balão do toque.</param>
    /// <param name="dataLeitura">Data da foto do satélite em que as cores se baseiam ("8 de novembro"), mostrada no mapa.</param>
    /// <param name="marcadores">
    /// O que vai escrito em cima de cada área no lugar do nome e da situação (o número fixo do pasto em "Meus pastos"): curto,
    /// para as etiquetas não se cobrirem; o nome e a situação vão no balão do toque.
    /// </param>
    public static JsonObject Montar(string? contorno, IEnumerable<DesenhoArea> areas, IReadOnlyDictionary<Guid, Selo> selos, bool comLink,
        IReadOnlyDictionary<Guid, string>? rotulos = null, IEnumerable<(DesenhoArea Desenho, string Rotulo)>? represas = null,
        Guid? fazendaId = null, IReadOnlyDictionary<Guid, string>? tarefas = null, string? dataLeitura = null, bool renomear = false,
        IReadOnlyDictionary<Guid, string>? marcadores = null)
    {
        var lista = new JsonArray();
        var presentes = new SortedSet<Selo>();
        foreach (var area in areas)
        {
            var selo = selos.TryGetValue(area.Id, out var s) ? s : Selo.SemDados;
            presentes.Add(selo);
            lista.Add(new JsonObject
            {
                ["nome"] = area.Nome,
                ["tipo"] = "pasto",
                ["selo"] = rotulos is not null && rotulos.TryGetValue(area.Id, out var rotulo) ? rotulo : selo.Nome(),
                ["cor"] = CorMapa(selo),
                ["tamanho"] = tarefas?.GetValueOrDefault(area.Id),
                ["marcador"] = marcadores?.GetValueOrDefault(area.Id),
                ["link"] = comLink ? $"/area/{area.Id}" : null,
                // Toque no pasto: além do diagnóstico, o caminho para trocar o nome dele
                ["linkNome"] = renomear && fazendaId is { } dona ? $"/fazenda/{dona}/nomes?area={area.Id}" : null,
                ["geometria"] = JsonNode.Parse(area.GeoJson),
            });
        }
        var comAgua = false;
        foreach (var (desenho, rotulo) in represas ?? [])
        {
            comAgua = true;
            lista.Add(new JsonObject
            {
                ["nome"] = desenho.Nome,
                ["tipo"] = "agua",
                ["selo"] = rotulo,
                ["cor"] = CorDaAgua,
                ["link"] = !comLink ? null : fazendaId is { } f ? $"/fazenda/{f}/agua#represa-{desenho.Id}" : $"#represa-{desenho.Id}",
                ["geometria"] = JsonNode.Parse(desenho.GeoJson),
            });
        }
        // Legenda só com o que aparece no mapa, na ordem da escala (do melhor ao mais seco), e sempre com texto
        var legenda = new JsonArray();
        foreach (var selo in presentes)
            legenda.Add(new JsonObject { ["cor"] = CorMapa(selo), ["texto"] = selo.Nome() });
        if (comAgua) legenda.Add(new JsonObject { ["cor"] = CorDaAgua, ["texto"] = "Água (represa)" });
        var dados = new JsonObject
        {
            ["contorno"] = contorno is null ? null : JsonNode.Parse(contorno),
            ["areas"] = lista,
            ["legenda"] = legenda,
            ["dataLeitura"] = dataLeitura,
            ["camadas"] = fazendaId is not null,
        };
        return dados;
    }

    /// <summary>Uma área do mapa de "O que mudou": cor e rótulo da mudança (ou da situação numa das fotos).</summary>
    /// <param name="Marcador">O que vai escrito no mapa ("1 ▲▲"): o número fixo do pasto e a seta da mudança (vazio: vai o nome).</param>
    /// <param name="CorAntes">Comparando as duas fotos: a cor na primeira (à esquerda da barra); <paramref name="Cor"/> é a da segunda.</param>
    public sealed record AreaPintada(DesenhoArea Desenho, string Rotulo, string Cor, string? Tamanho, string Marcador, string? CorAntes = null);

    /// <summary>
    /// Mapa de "O que mudou": cada pasto com a cor, o marcador curto e o rótulo do balão escolhidos pela tela. A
    /// legenda fica fora do mapa, na própria página, para não cobrir o desenho no celular. Com <paramref name="comparar"/>,
    /// o mapa ganha a barra de arrastar: à esquerda a primeira foto, à direita a segunda (mapa.js).
    /// </summary>
    public static JsonObject MontarPintado(string? contorno, IEnumerable<AreaPintada> areas, ComparacaoNoMapa? comparar = null)
    {
        var lista = new JsonArray();
        foreach (var area in areas)
        {
            lista.Add(new JsonObject
            {
                ["nome"] = area.Desenho.Nome,
                ["tipo"] = "pasto",
                ["selo"] = area.Rotulo,
                ["cor"] = area.Cor,
                ["tamanho"] = area.Tamanho,
                ["marcador"] = area.Marcador,
                ["corAntes"] = area.CorAntes,
                ["link"] = $"/area/{area.Desenho.Id}",
                ["geometria"] = JsonNode.Parse(area.Desenho.GeoJson),
            });
        }
        var dados = new JsonObject
        {
            ["contorno"] = contorno is null ? null : JsonNode.Parse(contorno),
            ["areas"] = lista,
        };
        if (comparar is { } c)
            dados["comparar"] = new JsonObject { ["antes"] = c.Antes, ["depois"] = c.Depois, ["arraste"] = c.Arraste };
        return dados;
    }

    /// <summary>A barra de comparar do mapa: as duas datas (curtas, nos lados da barra) e o texto para quem usa leitor de tela.</summary>
    public sealed record ComparacaoNoMapa(string Antes, string Depois, string Arraste);

    /// <summary>
    /// Uma área no mapa da divisão: cor e rótulo escolhidos pela tela, link opcional (com o texto dele no balão do
    /// toque) e se o mapa enquadra nela.
    /// </summary>
    public sealed record AreaNoMapa(string Nome, string Rotulo, string Cor, string GeoJson, string? Link = null, bool Foco = false,
        string? RotuloLink = null, Guid? Id = null);

    /// <summary>Amarelo da área que está sendo dividida e as cores das duas partes (com rótulo: a cor nunca é o único sinal).</summary>
    public const string CorAlvo = "#facc15";
    public const string CorParte1 = "#f59e0b";
    public const string CorParte2 = "#a855f7";
    /// <summary>Cinza das outras áreas, que ficam só de referência.</summary>
    public const string CorReferencia = "#e7e5e4";

    /// <summary>
    /// Mapa da divisão de área. <paramref name="marcar"/>: o toque no mapa marca os pontos da linha (o mapa.js grava
    /// no campo "Linha" do formulário). <paramref name="linha"/>: a linha já marcada, [[lon, lat], ...].
    /// </summary>
    /// <param name="escolher">
    /// "Tirar cerca" e "Mudar cerca de lugar": cada cerca de <paramref name="cercas"/> é uma linha para tocar, que marca a
    /// opção dela no formulário; tocar num pasto destaca as cercas dele.
    /// </param>
    /// <param name="cerca">GeoJSON da cerca que sai ao juntar dois pastos (vermelha, tracejada).</param>
    /// <param name="medir">"Medir": cada toque é um canto da área medida (nada é gravado).</param>
    public static JsonObject MontarDivisao(string? contorno, IEnumerable<AreaNoMapa> areas, string? linha, bool marcar, bool escolher = false,
        string? cerca = null, bool medir = false, IEnumerable<CercaEntrePastos>? cercas = null)
    {
        var lista = new JsonArray();
        foreach (var area in areas)
            lista.Add(new JsonObject
            {
                ["nome"] = area.Nome,
                ["selo"] = area.Rotulo,
                ["cor"] = area.Cor,
                ["link"] = area.Link,
                ["rotuloLink"] = area.RotuloLink,
                ["id"] = area.Id?.ToString(),
                ["foco"] = area.Foco,
                ["geometria"] = JsonNode.Parse(area.GeoJson),
            });
        var dados = new JsonObject
        {
            ["contorno"] = contorno is null ? null : JsonNode.Parse(contorno),
            ["areas"] = lista,
            ["linha"] = string.IsNullOrEmpty(linha) ? null : JsonNode.Parse(linha),
            ["marcar"] = marcar,
            ["escolher"] = escolher,
            ["medir"] = medir,
            ["cerca"] = string.IsNullOrEmpty(cerca) ? null : JsonNode.Parse(cerca),
            ["cercas"] = cercas is null ? null : new JsonArray([.. cercas.Select(c => (JsonNode)new JsonObject
            {
                ["par"] = c.Par,
                ["a"] = c.AreaA.ToString(),
                ["b"] = c.AreaB.ToString(),
                ["geometria"] = JsonNode.Parse(c.GeoJson),
            })]),
        };
        return dados;
    }
}
