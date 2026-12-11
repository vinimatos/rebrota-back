using System.Text.Json;
using System.Text.Json.Nodes;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// JSON do mapa-car.js: o contorno do imóvel, a parte de dentro de cada ocorrência (como saíram do PostGIS) e os pontos
/// (autos de infração e focos de queimada). Os rótulos mudam com quem vê: o profissional (siglas e hectares) ou o
/// produtor (linguagem de campo e tarefas). Para o produtor, o alerta do MapBiomas entra como mata tirada (antes ou depois
/// do marco) e os processos minerários e as parcelas do INCRA ficam de fora (<paramref name="produtor"/>).
/// </summary>
public static class MapaConsultaCar
{
    public static string Montar(ConsultaCar consulta, IEnumerable<OcorrenciaCar> ocorrencias, IEnumerable<PontoCar> pontos,
        Func<OcorrenciaCar, string?> rotuloArea, Func<PontoCar, string> rotuloPonto,
        IEnumerable<(double Lat, double Lon, string Rotulo)>? locais = null, bool produtor = false)
    {
        var lista = new JsonArray();
        foreach (var o in ocorrencias.Where(o => o.GeoJsonDentro.Length > 0))
        {
            if (produtor && o.Fonte is FonteOcorrencia.Mineracao or FonteOcorrencia.Sigef or FonteOcorrencia.Snci) continue;
            lista.Add(new JsonObject
            {
                ["tipo"] = o.Fonte switch
                {
                    FonteOcorrencia.Prodes => ServicoConsultaCar.DepoisDoMarco(o) ? "depois" : "antes",
                    FonteOcorrencia.AlertaMapbiomas when produtor => ServicoConsultaCar.DepoisDoMarco(o) ? "depois" : "antes",
                    FonteOcorrencia.AlertaMapbiomas => "alerta",
                    FonteOcorrencia.Mineracao => "mineracao",
                    FonteOcorrencia.Sigef or FonteOcorrencia.Snci => "certificada",
                    FonteOcorrencia.UnidadeConservacao => "uc",
                    FonteOcorrencia.TerraIndigena => "ti",
                    _ => "embargo",
                },
                ["rotulo"] = rotuloArea(o),
                ["geometria"] = JsonNode.Parse(o.GeoJsonDentro),
            });
        }
        var marcas = new JsonArray();
        foreach (var p in pontos)
        {
            marcas.Add(new JsonObject
            {
                ["tipo"] = p.Fonte == FontePonto.AutoInfracao ? "auto" : "foco",
                ["lon"] = p.Lon,
                ["lat"] = p.Lat,
                ["rotulo"] = rotuloPonto(p),
            });
        }
        // Pontos marcados no local pelo profissional (consulta pela localização)
        foreach (var (lat, lon, rotulo) in locais ?? [])
            marcas.Add(new JsonObject { ["tipo"] = "local", ["lon"] = lon, ["lat"] = lat, ["rotulo"] = rotulo });
        return new JsonObject { ["imovel"] = JsonNode.Parse(consulta.GeoJson), ["ocorrencias"] = lista, ["pontos"] = marcas }
            .ToJsonString(JsonSerializerOptions.Web);
    }

    /// <summary>
    /// Mapa de classes de uma seção (o que o CAR declara, uso do solo, declividade): o contorno e cada classe com a cor
    /// da legenda e o rótulo (nome e área). Nulo quando não há classe com desenho.
    /// </summary>
    public static string? Classes(ConsultaCar consulta, IEnumerable<(CamadaCar Camada, ClasseArea Classe)> classes)
    {
        var lista = new JsonArray();
        foreach (var (camada, classe) in classes.Where(c => c.Camada.GeoJson.Length > 0))
            lista.Add(new JsonObject
            {
                ["cor"] = classe.Cor,
                ["rotulo"] = $"{classe.Nome} · {ServicoConsultaCar.Hectares(classe.AreaHa)}",
                ["geometria"] = JsonNode.Parse(camada.GeoJson),
            });
        return lista.Count == 0 ? null
            : new JsonObject { ["imovel"] = JsonNode.Parse(consulta.GeoJson), ["ocorrencias"] = new JsonArray(), ["pontos"] = new JsonArray(), ["classes"] = lista }
                .ToJsonString(JsonSerializerOptions.Web);
    }
}
