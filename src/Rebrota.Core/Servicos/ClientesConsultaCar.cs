using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Números da consulta por CAR: seção "ConsultaCar" do appsettings, com estes padrões.</summary>
public sealed class ConfiguracaoConsultaCar
{
    /// <summary>
    /// WFS público do CAR com os imóveis. Desde dez/2026 é o GeoServer da consulta pública (consulta.car.gov.br): o antigo
    /// (geoserver.car.gov.br/geoserver/sicar/wfs, camadas <c>sicar:sicar_imoveis_{uf}</c> e desenho em <c>geo_area_imovel</c>)
    /// parou de responder. Para voltar a ele, basta trocar as três configurações.
    /// </summary>
    public string UrlSicar { get; init; } = "https://consulta.car.gov.br/geoserver/consulta_publica/wfs";
    /// <summary>
    /// Camadas dos imóveis, separadas por vírgula; <c>{uf}</c> vira a sigla em minúsculas. Na consulta pública, uma camada por
    /// tipo de imóvel (rural, assentamento, povos e comunidades tradicionais), o Brasil inteiro em cada uma; as <c>mv_</c> trazem
    /// a área declarada, os módulos fiscais com as casas decimais, o código do município e a data de inscrição.
    /// </summary>
    public string CamadasSicar { get; init; } = "consulta_publica:mv_iru,consulta_publica:mv_ast,consulta_publica:mv_pct";
    /// <summary>O campo do desenho nas camadas dos imóveis (usado no filtro pelo retângulo).</summary>
    public string CampoDesenhoSicar { get; init; } = "geom";
    /// <summary>
    /// Endereço da cópia dos perímetros do CAR por município (o bucket onde o <c>pipeline/gerar_copia_car.py</c> envia os
    /// arquivos), usada só quando o serviço de mapas não responde. Vazio: sem cópia, a falha do serviço vale como antes.
    /// </summary>
    public string? UrlCopiaCar { get; init; }
    /// <summary>
    /// Chave de acesso do bucket privado da cópia (o "Access key ID" do Lightsail): só por variável de ambiente
    /// (<c>ConsultaCar__ChaveCopiaCar</c> e <c>ConsultaCar__SegredoCopiaCar</c>), nunca no appsettings. Com as duas, cada
    /// pedido vai assinado (<see cref="AssinaturaS3"/>); sem elas, o pedido vai sem assinatura (bucket público).
    /// </summary>
    public string? ChaveCopiaCar { get; init; }
    public string? SegredoCopiaCar { get; init; }
    /// <summary>A região do bucket da cópia (entra na assinatura).</summary>
    public string RegiaoCopiaCar { get; init; } = "sa-east-1";
    /// <summary>Se os pedidos à cópia vão assinados (a chave e o segredo estão configurados).</summary>
    public bool CopiaCarPrivada => !string.IsNullOrWhiteSpace(ChaveCopiaCar) && !string.IsNullOrWhiteSpace(SegredoCopiaCar);
    /// <summary>Um arquivo de município tem de poucos KB a alguns MB.</summary>
    public int SegundosCopiaCar { get; init; } = 20;
    public string UrlInpe { get; init; } = "https://terrabrasilis.dpi.inpe.br/geoserver/ows";
    /// <summary>O SICAR responde em menos de 1 s; mais que isso é serviço com problema.</summary>
    public int SegundosSicar { get; init; } = 10;
    /// <summary>
    /// Os serviços do CAR (SICAR e consulta pública) às vezes derrubam a conexão sem responder: quantas vezes pedir ao todo
    /// antes de desistir. Só a conexão derrubada é repetida; demora e erro do servidor, não.
    /// </summary>
    public int TentativasCar { get; init; } = 3;
    /// <summary>A pausa antes da 2ª tentativa; a da 3ª é o dobro.</summary>
    public double SegundosEntreTentativas { get; init; } = 1;
    /// <summary>O INPE responde em ~1 s, mas a primeira busca numa camada já levou 13 s.</summary>
    public int SegundosInpe { get; init; } = 20;
    /// <summary>Consultas novas por pessoa por hora (as reaproveitadas não contam).</summary>
    public int LimitePorHora { get; init; } = 30;
    /// <summary>Relatórios enviados ao produtor e pedidos para ver os dados da fazenda, somados, por pessoa por hora.</summary>
    public int LimiteEnviosPorHora { get; init; } = 30;
    /// <summary>O mesmo CAR consultado há menos que isso abre a consulta já feita.</summary>
    public int HorasParaReaproveitar { get; init; } = 24;
    /// <summary>Serviço de mapas do IBAMA (ArcGIS): embargos do IBAMA e do ICMBio e autos de infração.</summary>
    public string UrlIbama { get; init; } = "https://pamgia.ibama.gov.br/server/rest/services";
    /// <summary>O IBAMA respondeu em menos de 1 s nos testes.</summary>
    public int SegundosIbama { get; init; } = 20;
    /// <summary>WFS do Programa Queimadas do INPE (uma camada por ano).</summary>
    public string UrlQueimadas { get; init; } = "https://terrabrasilis.dpi.inpe.br/queimadas/geoserver/ows";
    /// <summary>Cada ano responde em ~1 s; a camada de todos os anos juntos levou 38 s e por isso não é usada.</summary>
    public int SegundosQueimadas { get; init; } = 20;
    /// <summary>Primeiro ano de focos de queimada no relatório (o do marco do desmatamento).</summary>
    public int QueimadasDesde { get; init; } = 2019;

    /// <summary>API GraphQL do MapBiomas Alerta (exige cadastro gratuito na plataforma).</summary>
    public string UrlAlerta { get; init; } = "https://plataforma.alerta.mapbiomas.org/api/v2/graphql";
    /// <summary>
    /// E-mail e senha do cadastro no MapBiomas Alerta: só por variável de ambiente (<c>ConsultaCar__AlertaEmail</c> e
    /// <c>ConsultaCar__AlertaSenha</c>), nunca no appsettings. Sem eles a seção diz que não foi possível consultar.
    /// </summary>
    public string? AlertaEmail { get; init; }
    public string? AlertaSenha { get; init; }
    public int SegundosAlerta { get; init; } = 20;

    /// <summary>WFS da consulta pública do CAR (camadas temáticas declaradas: APP, reserva legal, vegetação nativa...).</summary>
    public string UrlCarTemas { get; init; } = "https://consulta.car.gov.br/geoserver/consulta_publica/wfs";
    /// <summary>API da consulta pública do CAR (dados do imóvel, com a data da última retificação).</summary>
    public string UrlCarApi { get; init; } = "https://consulta.car.gov.br/api";
    /// <summary>A consulta das camadas temáticas respondeu em ~1 s nos testes.</summary>
    public int SegundosCarTemas { get; init; } = 20;

    /// <summary>
    /// WFS do GeoPortal do INCRA (GeoServer): parcelas certificadas do SIGEF, o Brasil numa camada só. O acervo fundiário
    /// antigo (acervofundiario.incra.gov.br, com o SNCI) saiu do ar.
    /// </summary>
    public string UrlIncra { get; init; } = "https://geoportal.incra.gov.br/geoserver/wfs";
    /// <summary>Camadas do SIGEF, separadas por vírgula; <c>{uf}</c> vira a sigla em minúsculas.</summary>
    public string CamadasSigef { get; init; } = "geonode:sigef_geo";
    /// <summary>
    /// Camadas do SNCI (certificação antiga), separadas por vírgula. Vazio: o SNCI não é consultado e o relatório diz
    /// isso (o GeoPortal do INCRA só tem o SIGEF).
    /// </summary>
    public string CamadasSnci { get; init; } = "";
    public int SegundosIncra { get; init; } = 20;
    /// <summary>Se o SNCI entra na consulta (há camada configurada).</summary>
    public bool ConsultaSnci => !string.IsNullOrWhiteSpace(CamadasSnci);

    /// <summary>
    /// Serviço de recortes do Rebrota (pipeline/servico_recortes.py): relevo, uso do solo e pastagem pelo contorno do
    /// imóvel. Vazio: as três seções dizem que não foi possível consultar.
    /// </summary>
    public string? UrlRecortes { get; init; }
    /// <summary>Chave do serviço de recortes (cabeçalho X-Chave): por variável de ambiente (<c>ConsultaCar__ChaveRecortes</c>).</summary>
    public string? ChaveRecortes { get; init; }
    /// <summary>O relevo de um imóvel de 130 ha levou ~2 s; o primeiro pedido de um quadro novo do DEM leva mais.</summary>
    public int SegundosRecortes { get; init; } = 30;
}

/// <summary>
/// Busca o imóvel no SICAR (o WFS público do CAR) pelo código já normalizado ou os imóveis em volta de um ponto (consulta pela
/// localização).
/// </summary>
public interface IClienteSicar
{
    Task<ResultadoFonte<ImovelSicar>> BuscarAsync(string codigo, CancellationToken cancelamento = default);

    /// <summary>Os imóveis da camada da UF cujo desenho toca o retângulo (no máximo <see cref="ClienteSicar.MaximoNoRetangulo"/>).</summary>
    Task<ResultadoFonte<IReadOnlyList<ImovelSicar>>> BuscarNoRetanguloAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default);
}

/// <summary>Busca no INPE o bioma do ponto e os polígonos perto do imóvel.</summary>
public interface IClienteInpe
{
    /// <summary>O bioma que contém o ponto, entre os candidatos (nulo na situação Ok quando nenhum contém).</summary>
    Task<ResultadoFonte<Bioma?>> BiomaAsync(Ponto ponto, IReadOnlyList<Bioma> candidatos, CancellationToken cancelamento = default);
    Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> DesmatamentoAsync(Bioma bioma, Retangulo retangulo, CancellationToken cancelamento = default);
    /// <summary>Unidades de conservação e terras indígenas.</summary>
    Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> AreasProtegidasAsync(Bioma bioma, Retangulo retangulo, CancellationToken cancelamento = default);
}

/// <summary>Busca no IBAMA os embargos (IBAMA e ICMBio) e os autos de infração perto do imóvel.</summary>
public interface IClienteIbama
{
    /// <summary>Embargos do IBAMA e do ICMBio que tocam o retângulo (polígonos em EPSG:4674).</summary>
    Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> EmbargosAsync(Retangulo retangulo, CancellationToken cancelamento = default);
    /// <summary>Autos de infração do IBAMA não cancelados dentro do retângulo (pontos).</summary>
    Task<ResultadoFonte<IReadOnlyList<PontoFonte>>> AutosAsync(Retangulo retangulo, CancellationToken cancelamento = default);
}

/// <summary>Busca no INPE os focos de queimada dentro do retângulo, de um ano até o atual.</summary>
public interface IClienteQueimadas
{
    Task<ResultadoFonte<IReadOnlyList<PontoFonte>>> FocosAsync(Retangulo retangulo, int desde, int anoAtual, CancellationToken cancelamento = default);
}

/// <summary>Busca no MapBiomas Alerta os alertas de desmatamento ligados ao imóvel.</summary>
public interface IClienteAlerta
{
    Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> AlertasAsync(string codigo, CancellationToken cancelamento = default);
}

/// <summary>Busca na consulta pública do CAR o que o imóvel declara (camadas temáticas) e as retificações.</summary>
public interface IClienteCarTemas
{
    Task<ResultadoFonte<TemasCar>> TemasAsync(string codigo, CancellationToken cancelamento = default);
}

/// <summary>Busca no INCRA as parcelas certificadas (SIGEF; SNCI se configurado) que tocam o retângulo do imóvel.</summary>
public interface IClienteIncra
{
    Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> CertificadasAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default);
}

/// <summary>Serviço de recortes: relevo, uso e cobertura do solo e pastagem pelo contorno do imóvel (GeoJSON em EPSG:4674).</summary>
public interface IClienteRecortes
{
    Task<ResultadoFonte<RelevoImovel>> RelevoAsync(string geometria, string uf, CancellationToken cancelamento = default);
    Task<ResultadoFonte<MapaClasses>> CoberturaAsync(string geometria, string uf, CancellationToken cancelamento = default);
    Task<ResultadoFonte<MapaClasses>> PastagemAsync(string geometria, string uf, CancellationToken cancelamento = default);
}

/// <summary>Camadas do INPE (TerraBrasilis) de cada bioma: espaço de trabalho e nome de cada camada.</summary>
public sealed record CamadasInpe(string Espaco, string Desmatamento, string Limite, string Unidades, string TerrasIndigenas)
{
    public static CamadasInpe Do(Bioma bioma) => bioma switch
    {
        Bioma.Amazonia => new("prodes-amazon-nb", "yearly_deforestation_biome", "amazon_biome_border", "conservation_units_amazon_biome", "indigenous_area_amazon_biome"),
        _ => Padrao(bioma switch
        {
            Bioma.Caatinga => ("caatinga", "caatinga"),
            Bioma.Cerrado => ("cerrado", "cerrado"),
            Bioma.MataAtlantica => ("mata-atlantica", "mata_atlantica"),
            Bioma.Pampa => ("pampa", "pampa"),
            _ => ("pantanal", "pantanal"),
        }),
    };

    private static CamadasInpe Padrao((string Espaco, string Nome) b) =>
        new($"prodes-{b.Espaco}-nb", "yearly_deforestation", "biome_border", $"conservation_units_{b.Nome}_biome", $"indigenous_area_{b.Nome}_biome");
}

/// <summary>
/// Base dos clientes: tempo limite curto por pedido e o motivo da falha em palavras. Com <c>tentativas</c>, a conexão
/// derrubada sem resposta (o que os serviços do CAR fazem quando estão instáveis) é pedida de novo, com pausa crescente.
/// Toda falha vai para o log com o motivo técnico (a tela só mostra o motivo em palavras).
/// </summary>
public abstract class ClienteFonte(HttpClient http, ILogger? logger = null)
{
    /// <summary>Motivo da conexão derrubada sem resposta (sem código HTTP).</summary>
    public const string SemConexao = "não foi possível falar com o serviço";

    private static readonly Action<ILogger, string, int, string, Exception?> LogFalha = LoggerMessage.Define<string, int, string>(
        LogLevel.Warning, new EventId(4101, "FonteFalhou"), "Fonte {Servico} falhou na tentativa {Tentativa}: {Motivo}");

    protected async Task<(string? Corpo, string? Falha)> BaixarAsync(string url, int segundos, CancellationToken cancelamento,
        int tentativas = 1, double segundosEntreTentativas = 0)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            var (corpo, falha, caiu) = await BaixarUmaVezAsync(url, segundos, tentativa, cancelamento);
            if (!caiu || tentativa >= tentativas)
                return (corpo, caiu && tentativas > 1 ? $"o serviço do governo derrubou a conexão {tentativas} vezes seguidas" : falha);
            await Task.Delay(TimeSpan.FromSeconds(segundosEntreTentativas * Math.Pow(2, tentativa - 1)), cancelamento);
        }
    }

    private async Task<(string? Corpo, string? Falha, bool Caiu)> BaixarUmaVezAsync(string url, int segundos, int tentativa, CancellationToken cancelamento)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
        limite.CancelAfter(TimeSpan.FromSeconds(segundos));
        try
        {
            using var resposta = await http.GetAsync(url, HttpCompletionOption.ResponseContentRead, limite.Token);
            if (!resposta.IsSuccessStatusCode)
                return (null, Registrar(url, tentativa, $"respondeu com erro {(int)resposta.StatusCode}", null), false);
            return (await resposta.Content.ReadAsStringAsync(limite.Token), null, false);
        }
        catch (OperationCanceledException) when (!cancelamento.IsCancellationRequested)
        {
            return (null, Registrar(url, tentativa, $"não respondeu em {segundos} segundos", null), false);
        }
        catch (HttpRequestException erro)
        {
            return erro.StatusCode is HttpStatusCode codigo
                ? (null, Registrar(url, tentativa, $"respondeu com erro {(int)codigo}", erro), false)
                : (null, Registrar(url, tentativa, SemConexao, erro), true);
        }
    }

    /// <summary>Grava a falha no log (o serviço sem o endereço inteiro, que leva o filtro) e devolve o motivo.</summary>
    private string Registrar(string url, int tentativa, string motivo, Exception? erro)
    {
        if (logger is not null)
            LogFalha(logger, Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host + u.AbsolutePath : "?", tentativa, motivo, erro);
        return motivo;
    }

    /// <summary>
    /// POST com tempo limite. Resposta de erro com <c>{"erro": "motivo"}</c> (serviço de recortes) leva o motivo junto;
    /// <paramref name="codigo"/> é o código HTTP da resposta (0 sem resposta).
    /// </summary>
    protected async Task<(string? Corpo, string? Falha, int Codigo)> PostarAsync(string url, HttpContent conteudo, int segundos,
        CancellationToken cancelamento, params (string Nome, string Valor)[] cabecalhos)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
        limite.CancelAfter(TimeSpan.FromSeconds(segundos));
        try
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Post, url) { Content = conteudo };
            foreach (var (nome, valor) in cabecalhos) pedido.Headers.TryAddWithoutValidation(nome, valor);
            using var resposta = await http.SendAsync(pedido, HttpCompletionOption.ResponseContentRead, limite.Token);
            var corpo = await resposta.Content.ReadAsStringAsync(limite.Token);
            if (resposta.IsSuccessStatusCode) return (corpo, null, (int)resposta.StatusCode);
            var motivo = MotivoDoErro(corpo);
            return (null, motivo ?? $"respondeu com erro {(int)resposta.StatusCode}", (int)resposta.StatusCode);
        }
        catch (OperationCanceledException) when (!cancelamento.IsCancellationRequested)
        {
            return (null, $"não respondeu em {segundos} segundos", 0);
        }
        catch (HttpRequestException erro)
        {
            return (null, erro.StatusCode is HttpStatusCode codigo ? $"respondeu com erro {(int)codigo}" : SemConexao,
                erro.StatusCode is HttpStatusCode c ? (int)c : 0);
        }
    }

    private static string? MotivoDoErro(string corpo)
    {
        try
        {
            return JsonNode.Parse(corpo) is JsonObject o && LeitorSicar.Texto(o, "erro") is { } motivo ? LeitorIbama.Limitar(motivo, 200) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    protected static string Montar(string baseUrl, params (string Nome, string Valor)[] parametros) =>
        baseUrl + "?" + string.Join("&", parametros.Select(p => $"{p.Nome}={Uri.EscapeDataString(p.Valor)}"));

    protected static string Numero(double valor) => valor.ToString("0.########", CultureInfo.InvariantCulture);

    /// <summary>
    /// Junta as partes de uma fonte que vem de mais de um pedido. Se uma falhou, o que veio fica e a situação diz que
    /// faltou (com o motivo da primeira que falhou).
    /// </summary>
    protected static ResultadoFonte<IReadOnlyList<T>> Juntar<T>(IReadOnlyList<ResultadoFonte<IReadOnlyList<T>>> partes)
    {
        IReadOnlyList<T> juntos = [.. partes.SelectMany(l => l.Valor ?? [])];
        return partes.FirstOrDefault(l => l.Situacao != SituacaoFonte.Ok) is { } falhou
            ? new ResultadoFonte<IReadOnlyList<T>>(falhou.Situacao, juntos, falhou.Motivo)
            : Fonte.Certo(juntos);
    }
}

/// <summary>
/// WFS público do GeoServer do CAR. Uma camada por UF (<c>sicar:sicar_imoveis_ba</c>), filtro pelo código. Sem
/// documentação oficial nem garantia: queda, demora e mudança de formato voltam como "fora do ar" com o motivo.
/// </summary>
public sealed class ClienteSicar(HttpClient http, ConfiguracaoConsultaCar configuracao, ILogger<ClienteSicar>? logger = null) : ClienteFonte(http, logger), IClienteSicar
{
    /// <summary>
    /// O servidor do CAR só aceita TLS 1.2 com troca de chave RSA (AES256-GCM-SHA384, sem sigilo futuro), que o .NET no
    /// Linux recusa por padrão ("handshake failure"). Só para este cliente, a lista aceita também essas duas cifras, depois
    /// das modernas (o servidor escolhe a melhor que tem). Windows e macOS já aceitam pelo sistema. Dado público, só leitura.
    /// </summary>
    public static SocketsHttpHandler Manipulador()
    {
        var manipulador = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
        if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
            manipulador.SslOptions.CipherSuitesPolicy = new CipherSuitesPolicy([
                TlsCipherSuite.TLS_AES_256_GCM_SHA384, TlsCipherSuite.TLS_AES_128_GCM_SHA256, TlsCipherSuite.TLS_CHACHA20_POLY1305_SHA256,
                TlsCipherSuite.TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384, TlsCipherSuite.TLS_ECDHE_ECDSA_WITH_AES_128_GCM_SHA256,
                TlsCipherSuite.TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384, TlsCipherSuite.TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256,
                TlsCipherSuite.TLS_ECDHE_ECDSA_WITH_CHACHA20_POLY1305_SHA256, TlsCipherSuite.TLS_ECDHE_RSA_WITH_CHACHA20_POLY1305_SHA256,
                TlsCipherSuite.TLS_RSA_WITH_AES_256_GCM_SHA384, TlsCipherSuite.TLS_RSA_WITH_AES_128_GCM_SHA256]);
        return manipulador;
    }

    public async Task<ResultadoFonte<ImovelSicar>> BuscarAsync(string codigo, CancellationToken cancelamento = default)
    {
        var (corpo, falha) = await BaixarAsync(Url(codigo[..2], $"cod_imovel='{codigo}'"),
            configuracao.SegundosSicar, cancelamento, configuracao.TentativasCar, configuracao.SegundosEntreTentativas);
        return corpo is null ? Fonte.ForaDoAr<ImovelSicar>(falha!) : LeitorSicar.Ler(corpo, codigo);
    }

    /// <summary>Teto de imóveis por busca no retângulo (o raio é de no máximo 500 m: passar disso é cidade ou erro).</summary>
    public const int MaximoNoRetangulo = 50;

    /// <summary>
    /// Pelo retângulo em volta do ponto, só os imóveis da UF (a camada da consulta pública é do Brasil inteiro). No WFS 1.1.0
    /// com EPSG:4674 o BBOX vai com a latitude primeiro (com a longitude primeiro o serviço volta vazio). O ponto dentro do
    /// desenho é conferido no PostGIS.
    /// </summary>
    public async Task<ResultadoFonte<IReadOnlyList<ImovelSicar>>> BuscarNoRetanguloAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default)
    {
        var r = retangulo;
        var filtro = $"BBOX({configuracao.CampoDesenhoSicar},{Numero(r.MinLat)},{Numero(r.MinLon)},{Numero(r.MaxLat)},{Numero(r.MaxLon)})"
            + $" AND uf='{uf.ToUpperInvariant()}'";
        var (corpo, falha) = await BaixarAsync(Url(uf, filtro, MaximoNoRetangulo),
            configuracao.SegundosSicar, cancelamento, configuracao.TentativasCar, configuracao.SegundosEntreTentativas);
        return corpo is null ? Fonte.ForaDoAr<IReadOnlyList<ImovelSicar>>(falha!) : LeitorSicar.LerVarios(corpo);
    }

    /// <summary>O mesmo filtro em cada camada (no WFS, os filtros de várias camadas vão separados por ponto e vírgula).</summary>
    private string Url(string uf, string filtro, int? maximo = null)
    {
        var camadas = configuracao.CamadasSicar.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => c.Replace("{uf}", uf.ToLowerInvariant(), StringComparison.Ordinal)).ToList();
        var parametros = new List<(string, string)>
        {
            ("service", "WFS"), ("version", "1.1.0"), ("request", "GetFeature"), ("typeName", string.Join(",", camadas)),
            ("outputFormat", "application/json"), ("srsName", "EPSG:4674"),
        };
        if (maximo is { } m) parametros.Add(("maxFeatures", m.ToString(CultureInfo.InvariantCulture)));
        parametros.Add(("CQL_FILTER", string.Join(";", camadas.Select(_ => filtro))));
        return Montar(configuracao.UrlSicar, [.. parametros]);
    }
}

/// <summary>
/// WFS público do INPE (TerraBrasilis). O bioma sai do limite do bioma com o ponto (só a contagem, sem baixar o desenho,
/// que tem vários MB); o resto, pelo retângulo do imóvel em EPSG:4326, e a interseção exata é feita no PostGIS (o filtro
/// INTERSECTS com o polígono não funcionou nos testes).
/// </summary>
public sealed class ClienteInpe(HttpClient http, ConfiguracaoConsultaCar configuracao) : ClienteFonte(http), IClienteInpe
{
    public async Task<ResultadoFonte<Bioma?>> BiomaAsync(Ponto ponto, IReadOnlyList<Bioma> candidatos, CancellationToken cancelamento = default)
    {
        var respostas = await Task.WhenAll(candidatos.Select(async bioma =>
        {
            var camadas = CamadasInpe.Do(bioma);
            var url = Montar(configuracao.UrlInpe,
                ("service", "WFS"), ("version", "1.1.0"), ("request", "GetFeature"),
                ("typeName", $"{camadas.Espaco}:{camadas.Limite}"), ("resultType", "hits"),
                ("CQL_FILTER", $"INTERSECTS(geom,SRID=4326;POINT({Numero(ponto.Lon)} {Numero(ponto.Lat)}))"));
            var (corpo, falha) = await BaixarAsync(url, configuracao.SegundosInpe, cancelamento);
            return (Bioma: bioma, Contagem: corpo is null ? null : LeitorInpe.LerContagem(corpo), Falha: falha);
        }));
        foreach (var r in respostas)
            if (r.Contagem > 0) return Fonte.Certo<Bioma?>(r.Bioma);
        // Algum não respondeu: não dá para dizer que o ponto está fora de todos
        foreach (var r in respostas)
            if (r.Contagem is null) return Fonte.ForaDoAr<Bioma?>(r.Falha ?? LeitorSicar.FormatoMudou);
        return Fonte.Certo<Bioma?>(null);
    }

    public async Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> DesmatamentoAsync(Bioma bioma, Retangulo retangulo, CancellationToken cancelamento = default)
    {
        var camadas = CamadasInpe.Do(bioma);
        var (corpo, falha) = await BaixarAsync(UrlRetangulo($"{camadas.Espaco}:{camadas.Desmatamento}", retangulo), configuracao.SegundosInpe, cancelamento);
        return corpo is null ? Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(falha!) : LeitorInpe.LerDesmatamento(corpo, bioma);
    }

    public async Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> AreasProtegidasAsync(Bioma bioma, Retangulo retangulo, CancellationToken cancelamento = default)
    {
        var camadas = CamadasInpe.Do(bioma);
        var unidades = BaixarAsync(UrlRetangulo($"{camadas.Espaco}:{camadas.Unidades}", retangulo), configuracao.SegundosInpe, cancelamento);
        var terras = BaixarAsync(UrlRetangulo($"{camadas.Espaco}:{camadas.TerrasIndigenas}", retangulo), configuracao.SegundosInpe, cancelamento);
        var (corpoUc, falhaUc) = await unidades;
        var (corpoTi, falhaTi) = await terras;
        return Juntar([
            corpoUc is null ? Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(falhaUc!) : LeitorInpe.LerUnidades(corpoUc, bioma),
            corpoTi is null ? Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(falhaTi!) : LeitorInpe.LerTerrasIndigenas(corpoTi, bioma),
        ]);
    }

    private string UrlRetangulo(string camada, Retangulo r) => Montar(configuracao.UrlInpe,
        ("service", "WFS"), ("version", "1.1.0"), ("request", "GetFeature"), ("typeName", camada),
        ("outputFormat", "application/json"), ("srsName", "EPSG:4326"),
        ("bbox", $"{Numero(r.MinLon)},{Numero(r.MinLat)},{Numero(r.MaxLon)},{Numero(r.MaxLat)},EPSG:4326"));
}

/// <summary>
/// Serviço de mapas público do IBAMA (ArcGIS em pamgia.ibama.gov.br, consulta pelo retângulo em SIRGAS 2000, resposta em
/// GeoJSON). Embargos do IBAMA (atualizados todo dia), embargos do ICMBio (base de 2022 publicada pelo IBAMA) e autos de
/// infração do IBAMA. Só os campos usados são pedidos: nome, CPF e CNPJ de quem foi autuado ou embargado ficam de fora.
/// </summary>
public sealed class ClienteIbama(HttpClient http, ConfiguracaoConsultaCar configuracao) : ClienteFonte(http), IClienteIbama
{
    public const string CamadaEmbargosIbama = "01_Publicacoes_Bases/adm_embargos_ibama_a/FeatureServer/0";
    public const string CamadaEmbargosIcmbio = "01_Publicacoes_Bases/adm_embargo_icmbio_a/FeatureServer/0";
    public const string CamadaAutos = "app_dadosabertos/adm_auto_infracao_p/FeatureServer/0";

    public async Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> EmbargosAsync(Retangulo retangulo, CancellationToken cancelamento = default)
    {
        // Embargo "Sem Geometria" tem um desenho genérico, que não diz onde fica
        var ibama = BaixarAsync(Url(CamadaEmbargosIbama, "origem_geom IS NULL OR origem_geom <> 'Sem Geometria'",
            "seq_tad,num_tad,serie_tad,dat_embargo,des_tad,origem_geom", retangulo), configuracao.SegundosIbama, cancelamento);
        var icmbio = BaixarAsync(Url(CamadaEmbargosIcmbio, "1=1", "vw_pk,objectid,numero_ai,serie,data_auto,desc_infra,nome_uc", retangulo),
            configuracao.SegundosIbama, cancelamento);
        var (corpoIbama, falhaIbama) = await ibama;
        var (corpoIcmbio, falhaIcmbio) = await icmbio;
        return Juntar([
            corpoIbama is null ? Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(falhaIbama!) : LeitorIbama.LerEmbargosIbama(corpoIbama),
            corpoIcmbio is null ? Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(falhaIcmbio!) : LeitorIbama.LerEmbargosIcmbio(corpoIcmbio),
        ]);
    }

    public async Task<ResultadoFonte<IReadOnlyList<PontoFonte>>> AutosAsync(Retangulo retangulo, CancellationToken cancelamento = default)
    {
        var (corpo, falha) = await BaixarAsync(Url(CamadaAutos, "sit_cancelado IS NULL OR sit_cancelado <> 'S'",
            "seq_auto_infracao,num_auto_infracao,ser_auto_infracao,dat_hora_auto_infracao,des_auto_infracao,des_infracao,tipo_infracao,"
            + "val_auto_infracao,ds_sit_auto_aie,des_status_formulario", retangulo), configuracao.SegundosIbama, cancelamento);
        return corpo is null ? Fonte.ForaDoAr<IReadOnlyList<PontoFonte>>(falha!) : LeitorIbama.LerAutos(corpo);
    }

    private string Url(string camada, string onde, string campos, Retangulo r) => Montar($"{configuracao.UrlIbama}/{camada}/query",
        ("where", onde), ("geometry", $"{Numero(r.MinLon)},{Numero(r.MinLat)},{Numero(r.MaxLon)},{Numero(r.MaxLat)}"),
        ("geometryType", "esriGeometryEnvelope"), ("inSR", "4674"), ("outSR", "4674"), ("spatialRel", "esriSpatialRelIntersects"),
        ("outFields", campos), ("returnGeometry", "true"), ("f", "geojson"));
}

/// <summary>
/// WFS do Programa Queimadas do INPE: uma camada por ano (<c>focos_{ano}_br_satref</c>) e a do ano atual, só com o
/// satélite de referência. O filtro é pela longitude e latitude do foco: o filtro espacial dessas camadas voltou vazio
/// nos testes, mesmo com focos a 3 km. Até 4 pedidos ao mesmo tempo; um ano que falha não apaga os outros.
/// </summary>
public sealed class ClienteQueimadas(HttpClient http, ConfiguracaoConsultaCar configuracao) : ClienteFonte(http), IClienteQueimadas
{
    public async Task<ResultadoFonte<IReadOnlyList<PontoFonte>>> FocosAsync(Retangulo retangulo, int desde, int anoAtual,
        CancellationToken cancelamento = default)
    {
        var camadas = Enumerable.Range(desde, Math.Max(0, anoAtual - desde)).Select(ano => $"dados_abertos:focos_{ano}_br_satref")
            .Append("dados_abertos:focos_ano_atual_br_satref").ToList();
        using var vez = new SemaphoreSlim(4);
        var partes = await Task.WhenAll(camadas.Select(async camada =>
        {
            await vez.WaitAsync(cancelamento);
            try
            {
                var (corpo, falha) = await BaixarAsync(Montar(configuracao.UrlQueimadas,
                    ("service", "WFS"), ("version", "1.1.0"), ("request", "GetFeature"), ("typeName", camada),
                    ("outputFormat", "application/json"), ("srsName", "EPSG:4326"),
                    ("propertyName", "foco_id,id_foco_bdq,data_hora_gmt,satelite,geometria"),
                    ("CQL_FILTER", $"longitude BETWEEN {Numero(retangulo.MinLon)} AND {Numero(retangulo.MaxLon)} "
                        + $"AND latitude BETWEEN {Numero(retangulo.MinLat)} AND {Numero(retangulo.MaxLat)}")),
                    configuracao.SegundosQueimadas, cancelamento);
                return corpo is null ? Fonte.ForaDoAr<IReadOnlyList<PontoFonte>>(falha!) : LeitorQueimadas.LerFocos(corpo);
            }
            finally
            {
                vez.Release();
            }
        }));
        return Juntar(partes);
    }
}


/// <summary>
/// API GraphQL do MapBiomas Alerta. Entra com o e-mail e a senha do cadastro (variáveis de ambiente) e guarda o token
/// enquanto ele vale; token recusado faz entrar de novo uma vez. Busca os alertas pelo código do CAR (a plataforma liga
/// cada alerta aos imóveis do CAR que ele cruza), em páginas; a interseção exata com o contorno de agora é feita no PostGIS.
/// Toda falha vai para o log com o motivo (sem acesso configurado, e-mail e senha recusados, erro da plataforma): a tela só
/// diz "não foi possível consultar".
/// </summary>
public sealed class ClienteAlerta(HttpClient http, ConfiguracaoConsultaCar configuracao, ILogger<ClienteAlerta>? logger = null)
    : ClienteFonte(http, logger), IClienteAlerta
{
    private static readonly Action<ILogger, string, Exception?> LogFalha = LoggerMessage.Define<string>(
        LogLevel.Warning, new EventId(4102, "MapBiomasAlertaFalhou"), "MapBiomas Alerta não respondeu: {Motivo}");

    public const string SemCredencial = "o acesso à plataforma não está configurado no Rebrota";
    public const int PorPagina = 50;
    public const int MaximoDePaginas = 10;

    private static readonly SemaphoreSlim Vez = new(1, 1);
    private static (string Token, DateTimeOffset Ate)? _sessao;

    private const string Entrar = "mutation($email:String!,$password:String!){signIn(email:$email,password:$password){token}}";
    private const string Buscar = "query($codigos:[ID!],$pagina:Int,$limite:Int){alerts(propertyCodes:$codigos,page:$pagina,limit:$limite)"
        + "{collection{alertCode areaHa detectedAt publishedAt deforestationClasses crossedBiomes geometryWkt}"
        + " metadata{currentPage totalPages totalCount}}}";

    public async Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> AlertasAsync(string codigo, CancellationToken cancelamento = default)
    {
        var resultado = await BuscarAsync(codigo, cancelamento);
        if (resultado.Situacao != SituacaoFonte.Ok && logger is not null) LogFalha(logger, resultado.Motivo ?? "sem motivo", null);
        return resultado;
    }

    private async Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> BuscarAsync(string codigo, CancellationToken cancelamento)
    {
        if (string.IsNullOrWhiteSpace(configuracao.AlertaEmail) || string.IsNullOrWhiteSpace(configuracao.AlertaSenha))
            return Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(SemCredencial);

        var lista = new List<PoligonoFonte>();
        for (var pagina = 1; pagina <= MaximoDePaginas; pagina++)
        {
            var (leitura, falha) = await PaginaAsync(codigo, pagina, cancelamento);
            if (leitura is null) return new(SituacaoFonte.ForaDoAr, lista, falha);
            lista.AddRange(leitura.Alertas);
            if (pagina >= leitura.Paginas) return Fonte.Certo<IReadOnlyList<PoligonoFonte>>(lista);
        }
        return new(SituacaoFonte.ForaDoAr, lista, LeitorIbama.Cortada);
    }

    private async Task<(LeituraAlertas? Leitura, string? Falha)> PaginaAsync(string codigo, int pagina, CancellationToken cancelamento)
    {
        for (var tentativa = 0; tentativa < 2; tentativa++)
        {
            var (token, falhaEntrar) = await TokenAsync(renovar: tentativa > 0, cancelamento);
            if (token is null) return (null, falhaEntrar);
            var (corpo, falha, _) = await PostarAsync(configuracao.UrlAlerta, Corpo(Buscar, new JsonObject
            {
                ["codigos"] = new JsonArray(codigo), ["pagina"] = pagina, ["limite"] = PorPagina,
            }), configuracao.SegundosAlerta, cancelamento, ("Authorization", $"Bearer {token}"));
            if (corpo is null) return (null, falha);
            var leitura = LeitorAlerta.Ler(corpo);
            if (leitura.TokenRecusado && tentativa == 0) continue;
            return leitura.Falha is null ? (leitura, null) : (null, leitura.Falha);
        }
        return (null, "a plataforma recusou o acesso");
    }

    private async Task<(string? Token, string? Falha)> TokenAsync(bool renovar, CancellationToken cancelamento)
    {
        await Vez.WaitAsync(cancelamento);
        try
        {
            if (!renovar && _sessao is { } s && s.Ate > DateTimeOffset.UtcNow) return (s.Token, null);
            var (corpo, falha, _) = await PostarAsync(configuracao.UrlAlerta, Corpo(Entrar, new JsonObject
            {
                ["email"] = configuracao.AlertaEmail, ["password"] = configuracao.AlertaSenha,
            }), configuracao.SegundosAlerta, cancelamento);
            if (corpo is null) return (null, falha);
            if (LeitorAlerta.LerToken(corpo) is not { } token)
                return (null, LeitorAlerta.Erro(corpo) is { } erro
                    ? $"a plataforma não aceitou o e-mail e a senha configurados ({erro})"
                    : "a plataforma não aceitou o e-mail e a senha configurados");
            // A validade do token não vem na resposta: renova a cada 6 horas ou quando a plataforma recusar
            _sessao = (token, DateTimeOffset.UtcNow.AddHours(6));
            return (token, null);
        }
        finally
        {
            Vez.Release();
        }
    }

    private static StringContent Corpo(string consulta, JsonObject variaveis) =>
        new(new JsonObject { ["query"] = consulta, ["variables"] = variaveis }.ToJsonString(), Encoding.UTF8, "application/json");
}

/// <summary>
/// Consulta pública do CAR (consulta.car.gov.br, sem captcha): as camadas temáticas declaradas do imóvel, num pedido WFS
/// com todas as camadas filtradas pelo código, e os dados do imóvel na API (data da última retificação), ao mesmo tempo.
/// A API falhar não derruba as camadas (fica sem a data).
/// </summary>
public sealed class ClienteCarTemas(HttpClient http, ConfiguracaoConsultaCar configuracao, ILogger<ClienteCarTemas>? logger = null) : ClienteFonte(http, logger), IClienteCarTemas
{
    /// <summary>Camadas temáticas da consulta pública (as <c>mv_</c> são cópias para o mapa e ficam de fora).</summary>
    public static readonly string[] Camadas =
    [
        "app_area_altitude_superior_1800", "app_area_declividade_maior_45", "app_area_topo_morro", "app_banhado", "app_borda_chapada",
        "app_escadinha_lago_natural", "app_escadinha_nascente_olho_dagua", "app_escadinha_rio_10_a_50", "app_escadinha_rio_200_a_600",
        "app_escadinha_rio_50_a_200", "app_escadinha_rio_acima_600", "app_escadinha_rio_ate_10", "app_escadinha_vereda",
        "app_lago_natural", "app_manguezal", "app_nascente_olho_dagua", "app_reservatorio_artificial_decorrente_barramento",
        "app_reservatorio_geracao_energia_ate_24_08_2001", "app_restinga", "app_rio_10_a_50", "app_rio_200_a_600", "app_rio_50_a_200",
        "app_rio_acima_600", "app_rio_ate_10", "app_vereda",
        "arl_proposta", "arl_averbada", "arl_aprovada_nao_averbada",
        "vegetacao_nativa", "area_consolidada", "area_pousio",
        "area_uso_restrito_declividade_25_a_45", "area_uso_restrito_pantaneira", "area_servidao_administrativa_total",
    ];

    public async Task<ResultadoFonte<TemasCar>> TemasAsync(string codigo, CancellationToken cancelamento = default)
    {
        var filtro = $"cod_imovel='{codigo}'";
        var url = Montar(configuracao.UrlCarTemas,
            ("service", "WFS"), ("version", "1.1.0"), ("request", "GetFeature"),
            ("typeName", string.Join(",", Camadas.Select(c => $"consulta_publica:{c}"))),
            ("propertyName", "nu_retificacao,dt_atualizacao,geom"),
            ("CQL_FILTER", string.Join(";", Camadas.Select(_ => filtro))),
            ("outputFormat", "application/json"), ("srsName", "EPSG:4674"));
        var temas = BaixarAsync(url, configuracao.SegundosCarTemas, cancelamento, configuracao.TentativasCar, configuracao.SegundosEntreTentativas);
        var detalhe = BaixarAsync($"{configuracao.UrlCarApi.TrimEnd('/')}/totalizer/getDeatilsByIdentifier/{Uri.EscapeDataString(codigo)}",
            configuracao.SegundosCarTemas, cancelamento);
        var (corpo, falha) = await temas;
        var (corpoDetalhe, _) = await detalhe;
        if (corpo is null) return Fonte.ForaDoAr<TemasCar>(falha!);
        return LeitorCarTemas.Ler(corpo, corpoDetalhe);
    }
}

/// <summary>
/// WFS do GeoPortal do INCRA (GeoServer): parcelas certificadas no SIGEF (e no SNCI, se houver camada configurada), pelo
/// retângulo do imóvel. As camadas são configuráveis (o INCRA já trocou os nomes e o endereço). Só se pedem o código, a
/// data e a situação da parcela: nome do imóvel, matrícula e detentor não são buscados nem gravados.
/// </summary>
public sealed class ClienteIncra(HttpClient http, ConfiguracaoConsultaCar configuracao) : ClienteFonte(http), IClienteIncra
{
    public async Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> CertificadasAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default)
    {
        var pedidos = Nomes(configuracao.CamadasSigef, uf).Select(c => (Fonte: FonteOcorrencia.Sigef, Camada: c))
            .Concat(Nomes(configuracao.CamadasSnci, uf).Select(c => (Fonte: FonteOcorrencia.Snci, Camada: c))).ToList();
        var partes = await Task.WhenAll(pedidos.Select(async p =>
        {
            var r = retangulo;
            var (corpo, falha) = await BaixarAsync(Montar(configuracao.UrlIncra,
                ("service", "WFS"), ("version", "1.0.0"), ("request", "GetFeature"), ("typeName", p.Camada),
                ("srsName", "EPSG:4674"), ("outputFormat", "application/json"), ("propertyName", CamposIncra),
                ("bbox", $"{Numero(r.MinLon)},{Numero(r.MinLat)},{Numero(r.MaxLon)},{Numero(r.MaxLat)}")),
                configuracao.SegundosIncra, cancelamento);
            return corpo is null ? Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(falha!) : LeitorIncra.Ler(corpo, p.Fonte, p.Camada);
        }));
        return Juntar(partes);
    }

    /// <summary>Os campos pedidos ao GeoPortal: o código, a data e a situação da parcela e o desenho (nada de nome nem matrícula).</summary>
    public const string CamposIncra = "parcela_codigo,data_aprovacao,status,geometry";

    private static IEnumerable<string> Nomes(string lista, string uf) =>
        lista.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => c.Replace("{uf}", uf.ToLowerInvariant(), StringComparison.Ordinal));
}

/// <summary>
/// Serviço de recortes do Rebrota (Python, rasterio; sem banco). Recebe o contorno do imóvel e devolve, por classe, o
/// desenho dos quadrados do mapa que tocam o imóvel; o recorte exato e a área saem do PostGIS. Erro 422 é mapa que não
/// cobre o local; o resto é "fora do ar" com o motivo que o serviço mandou.
/// </summary>
public sealed class ClienteRecortes(HttpClient http, ConfiguracaoConsultaCar configuracao) : ClienteFonte(http), IClienteRecortes
{
    public const string NaoConfigurado = "o serviço de recortes não está configurado no Rebrota";

    public async Task<ResultadoFonte<RelevoImovel>> RelevoAsync(string geometria, string uf, CancellationToken cancelamento = default)
    {
        var (corpo, falha, codigo) = await PedirAsync("relevo", geometria, uf, cancelamento);
        return corpo is null ? Falhou<RelevoImovel>(falha!, codigo) : LeitorRecortes.LerRelevo(corpo);
    }

    public async Task<ResultadoFonte<MapaClasses>> CoberturaAsync(string geometria, string uf, CancellationToken cancelamento = default)
    {
        var (corpo, falha, codigo) = await PedirAsync("cobertura", geometria, uf, cancelamento);
        return corpo is null ? Falhou<MapaClasses>(falha!, codigo) : LeitorRecortes.LerCobertura(corpo);
    }

    public async Task<ResultadoFonte<MapaClasses>> PastagemAsync(string geometria, string uf, CancellationToken cancelamento = default)
    {
        var (corpo, falha, codigo) = await PedirAsync("pastagem", geometria, uf, cancelamento);
        return corpo is null ? Falhou<MapaClasses>(falha!, codigo) : LeitorRecortes.LerPastagem(corpo);
    }

    private async Task<(string? Corpo, string? Falha, int Codigo)> PedirAsync(string camada, string geometria, string uf, CancellationToken cancelamento)
    {
        if (string.IsNullOrWhiteSpace(configuracao.UrlRecortes)) return (null, NaoConfigurado, 0);
        JsonNode? desenho;
        try { desenho = JsonNode.Parse(geometria); }
        catch (JsonException) { return (null, "o contorno do imóvel não pôde ser lido", 0); }
        var corpo = new StringContent(new JsonObject { ["geometria"] = desenho, ["uf"] = uf }.ToJsonString(), Encoding.UTF8, "application/json");
        var cabecalhos = string.IsNullOrWhiteSpace(configuracao.ChaveRecortes) ? [] : new[] { ("X-Chave", configuracao.ChaveRecortes!) };
        // Na rede privada do Render o endereço vem como "servico:porta", sem o http://
        var endereco = configuracao.UrlRecortes!.Trim().TrimEnd('/');
        if (!endereco.Contains("://", StringComparison.Ordinal)) endereco = $"http://{endereco}";
        return await PostarAsync($"{endereco}/{camada}", corpo, configuracao.SegundosRecortes, cancelamento, cabecalhos);
    }

    private static ResultadoFonte<T> Falhou<T>(string falha, int codigo) =>
        codigo == 422 ? Fonte.SemDado<T>(falha) : Fonte.ForaDoAr<T>(falha);
}
