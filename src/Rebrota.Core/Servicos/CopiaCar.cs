using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// A cópia dos perímetros do CAR em arquivos, um por município (gerada por <c>pipeline/gerar_copia_car.py</c> a partir dos
/// GeoPackage oficiais e guardada num bucket privado, lido com a chave da API: <see cref="AssinaturaS3"/>):
/// <c>{UF}/{ibge}.geojson.gz</c>, com os nomes de campo do serviço de mapas, e <c>{UF}/municipios.json</c> com o retângulo de
/// cada município. Só é usada quando o serviço de mapas não responde (<see cref="SicarComCopia"/>). Os arquivos baixados ficam
/// na memória por algumas horas, compactados.
/// </summary>
public sealed class CopiaCar(HttpClient http, ConfiguracaoConsultaCar configuracao)
{
    /// <summary>Quanto tempo um arquivo baixado vale na memória (a cópia muda uma vez por mês).</summary>
    public static readonly TimeSpan Validade = TimeSpan.FromHours(6);
    /// <summary>Arquivos guardados ao mesmo tempo (os de um município da Bahia têm de poucos KB a alguns MB).</summary>
    public const int MaximoNaMemoria = 40;

    private static readonly ConcurrentDictionary<string, (DateTimeOffset Ate, byte[]? Bytes)> Guardados = new();

    public bool Configurada => !string.IsNullOrWhiteSpace(configuracao.UrlCopiaCar);

    /// <summary>O imóvel pelo código, no arquivo do município que o código diz. Nulo: a cópia não tem o município ou o imóvel.</summary>
    public async Task<ImovelSicar?> BuscarAsync(string codigo, CancellationToken cancelamento = default)
    {
        if (!Configurada || codigo.Length < 10) return null;
        var arquivo = await ArquivoAsync($"{codigo[..2].ToUpperInvariant()}/{codigo[3..10]}.geojson.gz", cancelamento);
        if (arquivo is null) return null;
        var feicao = Feicoes(arquivo).FirstOrDefault(f =>
            string.Equals(f["properties"]?["cod_imovel"]?.GetValue<string>(), codigo, StringComparison.OrdinalIgnoreCase));
        if (feicao is null) return null;
        var lido = LeitorSicar.Ler(Colecao([feicao]), codigo);
        return lido.Situacao == SituacaoFonte.Ok ? lido.Valor : null;
    }

    /// <summary>
    /// Os imóveis da UF cujo retângulo toca o da busca (no máximo <see cref="ClienteSicar.MaximoNoRetangulo"/>); o ponto dentro
    /// do desenho é conferido no PostGIS, como na busca pelo serviço de mapas. Nulo: a cópia não tem a UF.
    /// </summary>
    public async Task<IReadOnlyList<ImovelSicar>?> BuscarNoRetanguloAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default)
    {
        if (!Configurada) return null;
        uf = uf.ToUpperInvariant();
        var indice = await ArquivoAsync($"{uf}/municipios.json", cancelamento);
        if (indice is null || JsonNode.Parse(indice)?["municipios"] is not JsonArray municipios) return null;

        var achados = new List<JsonNode>();
        foreach (var municipio in municipios)
        {
            if (municipio?["ibge"]?.GetValue<int>() is not { } ibge || !Toca(municipio["bbox"], retangulo)) continue;
            var arquivo = await ArquivoAsync($"{uf}/{ibge.ToString(CultureInfo.InvariantCulture)}.geojson.gz", cancelamento);
            if (arquivo is null) return null;
            achados.AddRange(Feicoes(arquivo).Where(f => Toca(f["bbox"], retangulo)));
            if (achados.Count >= ClienteSicar.MaximoNoRetangulo) break;
        }
        var lidos = LeitorSicar.LerVarios(Colecao([.. achados.Take(ClienteSicar.MaximoNoRetangulo)]));
        return lidos.Valor;
    }

    /// <summary>O arquivo (descompactado, se for .gz), da memória ou do bucket. Nulo se não existe ou não veio.</summary>
    private async Task<byte[]?> ArquivoAsync(string caminho, CancellationToken cancelamento)
    {
        var url = $"{configuracao.UrlCopiaCar!.TrimEnd('/')}/{caminho}";
        if (Guardados.TryGetValue(url, out var guardado) && guardado.Ate > DateTimeOffset.UtcNow) return guardado.Bytes;

        byte[]? bytes = null;
        using (var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelamento))
        {
            limite.CancelAfter(TimeSpan.FromSeconds(configuracao.SegundosCopiaCar));
            try
            {
                using var pedido = new HttpRequestMessage(HttpMethod.Get, url);
                if (configuracao.CopiaCarPrivada)
                    AssinaturaS3.Assinar(pedido, configuracao.ChaveCopiaCar!, configuracao.SegredoCopiaCar!, configuracao.RegiaoCopiaCar,
                        DateTimeOffset.UtcNow);
                using var resposta = await http.SendAsync(pedido, HttpCompletionOption.ResponseContentRead, limite.Token);
                // O bucket responde 404 para o arquivo que não existe (ou 403, se quem pede não pode listar): a cópia não tem
                if (resposta.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
                {
                    // 403 com a chave configurada pode ser chave errada ou vencida: não guarda, para valer assim que for trocada
                    if (resposta.StatusCode == HttpStatusCode.NotFound || !configuracao.CopiaCarPrivada) Guardar(url, null);
                    return null;
                }
                if (!resposta.IsSuccessStatusCode) return null;
                bytes = await resposta.Content.ReadAsByteArrayAsync(limite.Token);
            }
            catch (OperationCanceledException) when (!cancelamento.IsCancellationRequested)
            {
                return null;
            }
            catch (HttpRequestException)
            {
                return null;
            }
        }

        if (bytes is null) return null;
        if (caminho.EndsWith(".gz", StringComparison.Ordinal))
        {
            try
            {
                using var entrada = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
                using var saida = new MemoryStream();
                await entrada.CopyToAsync(saida, cancelamento);
                bytes = saida.ToArray();
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }
        Guardar(url, bytes);
        return bytes;
    }

    private static void Guardar(string url, byte[]? bytes)
    {
        if (Guardados.Count >= MaximoNaMemoria)
        {
            var agora = DateTimeOffset.UtcNow;
            foreach (var vencido in Guardados.Where(g => g.Value.Ate <= agora).Select(g => g.Key).ToList()) Guardados.TryRemove(vencido, out _);
            if (Guardados.Count >= MaximoNaMemoria && Guardados.OrderBy(g => g.Value.Ate).FirstOrDefault() is { Key: { } maisVelho })
                Guardados.TryRemove(maisVelho, out _);
        }
        Guardados[url] = (DateTimeOffset.UtcNow.Add(Validade), bytes);
    }

    /// <summary>Esquece os arquivos guardados (para os testes).</summary>
    public static void Esquecer() => Guardados.Clear();

    private static IEnumerable<JsonNode> Feicoes(byte[] arquivo)
    {
        JsonNode? raiz;
        try { raiz = JsonNode.Parse(arquivo); }
        catch (JsonException) { yield break; }
        if (raiz?["features"] is not JsonArray feicoes) yield break;
        foreach (var f in feicoes)
            if (f is not null) yield return f;
    }

    private static string Colecao(IEnumerable<JsonNode> feicoes) =>
        new JsonObject { ["type"] = "FeatureCollection", ["features"] = new JsonArray([.. feicoes.Select(f => f.DeepClone())]) }.ToJsonString();

    /// <summary>[x mínimo, y mínimo, x máximo, y máximo] toca o retângulo da busca.</summary>
    private static bool Toca(JsonNode? bbox, Retangulo r) =>
        bbox is JsonArray { Count: 4 } b
        && b[0]!.GetValue<double>() <= r.MaxLon && b[2]!.GetValue<double>() >= r.MinLon
        && b[1]!.GetValue<double>() <= r.MaxLat && b[3]!.GetValue<double>() >= r.MinLat;
}

/// <summary>
/// O SICAR com plano B: pergunta ao serviço de mapas do CAR e, só quando ele não responde (fora do ar, demora ou erro), procura
/// na cópia por município (<see cref="CopiaCar"/>). Se a cópia também não tem o imóvel ou a UF, vale a falha do serviço de mapas:
/// a cópia pode ser mais velha que um CAR novo, então não serve para dizer "não achamos este CAR".
/// </summary>
public sealed class SicarComCopia(ClienteSicar sicar, CopiaCar copia, ILogger<SicarComCopia>? logger = null) : IClienteSicar
{
    private static readonly Action<ILogger, string, string, Exception?> LogCopia = LoggerMessage.Define<string, string>(
        LogLevel.Warning, new EventId(4102, "SicarPelaCopia"), "SICAR fora do ar ({Motivo}): {Busca} achado na cópia do CAR");

    public async Task<ResultadoFonte<ImovelSicar>> BuscarAsync(string codigo, CancellationToken cancelamento = default)
    {
        var resultado = await sicar.BuscarAsync(codigo, cancelamento);
        if (resultado.Situacao != SituacaoFonte.ForaDoAr || !copia.Configurada) return resultado;
        if (await copia.BuscarAsync(codigo, cancelamento) is not { } imovel) return resultado;
        if (logger is not null) LogCopia(logger, resultado.Motivo ?? "", "imóvel pelo número", null);
        return Fonte.Certo(imovel);
    }

    public async Task<ResultadoFonte<IReadOnlyList<ImovelSicar>>> BuscarNoRetanguloAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default)
    {
        var resultado = await sicar.BuscarNoRetanguloAsync(uf, retangulo, cancelamento);
        if (resultado.Situacao != SituacaoFonte.ForaDoAr || !copia.Configurada) return resultado;
        if (await copia.BuscarNoRetanguloAsync(uf, retangulo, cancelamento) is not { } imoveis) return resultado;
        if (logger is not null) LogCopia(logger, resultado.Motivo ?? "", "imóveis pela localização", null);
        return Fonte.Certo(imoveis);
    }
}
