using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using Xunit;

namespace Rebrota.Core.Tests;

/// <summary>O plano B da busca do imóvel: a cópia dos perímetros do CAR por município, só quando o serviço de mapas não responde.</summary>
public class CopiaCarTestes
{
    private const string Codigo = "BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63";
    private const string Vizinho = "BA-2905800-DA38A5B92ECB4390B67BD5981D806BA6";

    private static string Amostra(string nome) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Dados", nome));

    /// <summary>Responde pelo caminho; o que não está no mapa é 403, como o bucket responde para arquivo que não existe.</summary>
    private sealed class Servidor(Func<Uri, HttpResponseMessage?> responder) : HttpMessageHandler
    {
        public List<Uri> Pedidos { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedidos.Add(request.RequestUri!);
            return Task.FromResult(responder(request.RequestUri!) ?? new HttpResponseMessage(HttpStatusCode.Forbidden));
        }
    }

    /// <summary>O arquivo do município como o script gera: a feição da amostra real, com o bbox, e um vizinho mais a leste.</summary>
    private static byte[] ArquivoDeCamamu()
    {
        var feicao = JsonNode.Parse(Amostra("car_sicar_consulta_publica_camamu.json"))!["features"]![0]!.DeepClone();
        feicao["bbox"] = new JsonArray(-39.3571, -14.0272, -39.3379, -14.0148);
        var vizinho = feicao.DeepClone();
        vizinho["properties"]!["cod_imovel"] = Vizinho;
        vizinho["bbox"] = new JsonArray(-39.30, -14.03, -39.29, -14.02);
        var colecao = new JsonObject { ["type"] = "FeatureCollection", ["features"] = new JsonArray(feicao, vizinho) };
        using var saida = new MemoryStream();
        using (var gz = new GZipStream(saida, CompressionLevel.Optimal, leaveOpen: true))
            gz.Write(Encoding.UTF8.GetBytes(colecao.ToJsonString()));
        return saida.ToArray();
    }

    private const string Indice = """
        {"uf":"BA","municipios":[
          {"ibge":2900405,"nome":"Água Fria","bbox":[-38.9,-12.2,-38.4,-11.7],"imoveis":10,"bytes":100},
          {"ibge":2905800,"nome":"Camamu","bbox":[-39.5,-14.2,-39.0,-13.8],"imoveis":2,"bytes":100}]}
        """;

    private static (SicarComCopia Sicar, Servidor Servidor) Montar(string bucket, HttpStatusCode sicar, bool comCopia = true,
        string? corpoSicar = null)
    {
        var servidor = new Servidor(u => u.Host switch
        {
            "consulta.car.gov.br" => new HttpResponseMessage(sicar) { Content = new StringContent(corpoSicar ?? "") },
            _ when u.AbsolutePath.EndsWith("/BA/2905800.geojson.gz", StringComparison.Ordinal) =>
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ArquivoDeCamamu()) },
            _ when u.AbsolutePath.EndsWith("/BA/municipios.json", StringComparison.Ordinal) =>
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Indice) },
            _ => null,
        });
        var configuracao = new ConfiguracaoConsultaCar { UrlCopiaCar = comCopia ? $"https://{bucket}.s3.sa-east-1.amazonaws.com/" : null };
        var http = new HttpClient(servidor);
        return (new SicarComCopia(new ClienteSicar(http, configuracao), new CopiaCar(http, configuracao)), servidor);
    }

    private static List<string> DoBucket(Servidor s) => [.. s.Pedidos.Where(u => u.Host != "consulta.car.gov.br").Select(u => u.AbsolutePath)];

    [Fact]
    public async Task SicarRespondendo_ACopiaNemEConsultada()
    {
        var (sicar, servidor) = Montar("copia-a", HttpStatusCode.OK, corpoSicar: Amostra("car_sicar_consulta_publica_camamu.json"));
        Assert.Equal(SituacaoFonte.Ok, (await sicar.BuscarAsync(Codigo)).Situacao);

        // "Não achado" no serviço de mapas também não vai para a cópia
        var (vazio, servidorVazio) = Montar("copia-a2", HttpStatusCode.OK, corpoSicar: """{"type":"FeatureCollection","features":[]}""");
        Assert.Equal(SituacaoFonte.SemDado, (await vazio.BuscarAsync(Codigo)).Situacao);
        Assert.Empty(DoBucket(servidor));
        Assert.Empty(DoBucket(servidorVazio));
    }

    [Fact]
    public async Task SicarFora_AchaNaCopiaPeloNumero_EGuardaOArquivo()
    {
        var (sicar, servidor) = Montar("copia-b", HttpStatusCode.ServiceUnavailable);
        var achado = await sicar.BuscarAsync(Codigo);
        Assert.Equal(SituacaoFonte.Ok, achado.Situacao);
        var i = achado.Valor!;
        Assert.Equal(128.7496m, i.AreaHa);
        Assert.Equal(2905800, i.CodMunicipioIbge);
        Assert.Equal(6.7m, i.ModulosFiscais);
        Assert.Equal("Aguardando análise", i.Condicao);
        Assert.Contains("MultiPolygon", i.GeometriaGeoJson, StringComparison.Ordinal);
        Assert.Equal(["/BA/2905800.geojson.gz"], DoBucket(servidor));

        // O vizinho sai do mesmo arquivo, sem baixar de novo
        Assert.Equal(Vizinho, (await sicar.BuscarAsync(Vizinho)).Valor!.Codigo);
        Assert.Single(DoBucket(servidor));
    }

    [Fact]
    public async Task SicarFora_ECopiaSemOMunicipioOuSemOImovel_ValeAFalhaDoSicar()
    {
        var (sicar, _) = Montar("copia-c", HttpStatusCode.ServiceUnavailable);
        // Município que a cópia não tem (o bucket responde 403)
        var semMunicipio = await sicar.BuscarAsync("BA-2900405-1B3C401CD1D6486C8CBBDEC3AAF58966");
        Assert.Equal(SituacaoFonte.ForaDoAr, semMunicipio.Situacao);
        Assert.Contains("503", semMunicipio.Motivo, StringComparison.Ordinal);
        // CAR mais novo que a cópia: não dá para dizer "não achado"
        Assert.Equal(SituacaoFonte.ForaDoAr, (await sicar.BuscarAsync("BA-2905800-00000000000000000000000000000000")).Situacao);

        // Sem a cópia configurada, nada muda
        var (semCopia, servidor) = Montar("copia-d", HttpStatusCode.ServiceUnavailable, comCopia: false);
        Assert.Equal(SituacaoFonte.ForaDoAr, (await semCopia.BuscarAsync(Codigo)).Situacao);
        Assert.Empty(DoBucket(servidor));
    }

    [Fact]
    public async Task SicarFora_PeloGps_SoOsMunicipiosEImoveisQueTocamORetangulo()
    {
        var (sicar, servidor) = Montar("copia-e", HttpStatusCode.BadGateway);
        var achados = await sicar.BuscarNoRetanguloAsync("BA", new Retangulo(-39.348, -14.022, -39.346, -14.020));
        Assert.Equal(SituacaoFonte.Ok, achados.Situacao);
        Assert.Equal([Codigo], achados.Valor!.Select(i => i.Codigo));
        // Água Fria fica longe: o arquivo dela nem é pedido
        Assert.Equal(["/BA/municipios.json", "/BA/2905800.geojson.gz"], DoBucket(servidor));

        // UF que a cópia não tem: vale a falha do serviço de mapas
        var semUf = await sicar.BuscarNoRetanguloAsync("SE", new Retangulo(-37.1, -10.9, -37.0, -10.8));
        Assert.Equal(SituacaoFonte.ForaDoAr, semUf.Situacao);
    }
}
