using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Lê a resposta do WFS do SICAR (GeoJSON em EPSG:4674): o da consulta pública (camadas <c>mv_iru</c>, <c>mv_ast</c> e
/// <c>mv_pct</c>) e o antigo (<c>sicar:sicar_imoveis_{uf}</c>), que dão nomes diferentes aos mesmos campos.
/// O serviço não tem documentação oficial: resposta fora do formato vira "fora do ar" com o motivo, nunca erro na tela.
/// </summary>
public static partial class LeitorSicar
{
    public const string FormatoMudou = "a resposta veio num formato diferente do esperado";

    public static ResultadoFonte<ImovelSicar> Ler(string json, string codigo)
    {
        JsonNode? raiz;
        try { raiz = JsonNode.Parse(json); }
        catch (JsonException) { return Fonte.ForaDoAr<ImovelSicar>(FormatoMudou); }
        if (raiz?["features"] is not JsonArray feicoes) return Fonte.ForaDoAr<ImovelSicar>(FormatoMudou);

        foreach (var feicao in feicoes)
        {
            if (feicao?["properties"] is not JsonObject p || !string.Equals(Texto(p, "cod_imovel"), codigo, StringComparison.OrdinalIgnoreCase))
                continue;
            if (feicao["geometry"] is not JsonObject geometria || Texto(geometria, "type") is not ("Polygon" or "MultiPolygon"))
                return Fonte.SemDado<ImovelSicar>("o imóvel veio sem o desenho");
            return Fonte.Certo(Imovel(codigo, p, geometria));
        }
        return Fonte.SemDado<ImovelSicar>();
    }

    /// <summary>
    /// Os imóveis da busca pelo retângulo (consulta pela localização). Imóvel sem código válido ou sem desenho fica de
    /// fora; o código vem em maiúsculas.
    /// </summary>
    public static ResultadoFonte<IReadOnlyList<ImovelSicar>> LerVarios(string json)
    {
        JsonNode? raiz;
        try { raiz = JsonNode.Parse(json); }
        catch (JsonException) { return Fonte.ForaDoAr<IReadOnlyList<ImovelSicar>>(FormatoMudou); }
        if (raiz?["features"] is not JsonArray feicoes) return Fonte.ForaDoAr<IReadOnlyList<ImovelSicar>>(FormatoMudou);

        var lista = new List<ImovelSicar>();
        foreach (var feicao in feicoes)
        {
            if (feicao?["properties"] is not JsonObject p || Texto(p, "cod_imovel")?.ToUpperInvariant() is not { } codigo
                || !CodigoValido().IsMatch(codigo)) continue;
            if (feicao["geometry"] is not JsonObject geometria || Texto(geometria, "type") is not ("Polygon" or "MultiPolygon")) continue;
            lista.Add(Imovel(codigo, p, geometria));
        }
        return Fonte.Certo<IReadOnlyList<ImovelSicar>>(lista);
    }

    [System.Text.RegularExpressions.GeneratedRegex("^[A-Z]{2}-[0-9]{7}-[0-9A-F]{32}$")]
    private static partial System.Text.RegularExpressions.Regex CodigoValido();

    /// <summary>Cada campo pelo nome da consulta pública ou pelo do WFS antigo (o primeiro que vier).</summary>
    private static ImovelSicar Imovel(string codigo, JsonObject p, JsonObject geometria) => new(
        codigo,
        Texto(p, "status_imovel"),
        Texto(p, "situacao_analise") ?? Texto(p, "condicao"),
        Decimal(p, "nu_area_imovel") ?? Decimal(p, "area"),
        Texto(p, "municipio"),
        (Decimal(p, "idt_municipio") ?? Decimal(p, "cod_municipio_ibge")) is { } ibge && ibge is >= 1_000_000 and <= 9_999_999 ? (int)ibge : null,
        Decimal(p, "modulos_rurais") ?? Decimal(p, "m_fiscal"),
        Texto(p, "tipo_imovel"),
        Instante(p, "dat_criacao"),
        Instante(p, "dat_atualizacao") ?? Instante(p, "data_atualizacao"),
        geometria.ToJsonString(),
        p.ToJsonString());

    internal static string? Texto(JsonObject o, string campo) =>
        o[campo] is JsonValue v ? (v.TryGetValue<string>(out var s) ? (string.IsNullOrWhiteSpace(s) ? null : s.Trim()) : v.ToJsonString()) : null;

    internal static decimal? Decimal(JsonObject o, string campo) => o[campo] switch
    {
        JsonValue v when v.TryGetValue<decimal>(out var d) => d,
        JsonValue v when v.TryGetValue<string>(out var s) && decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
        _ => null,
    };

    internal static DateTimeOffset? Instante(JsonObject o, string campo) =>
        Texto(o, campo) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
}

/// <summary>
/// Lê as respostas do WFS do INPE (TerraBrasilis): desmatamento anual do PRODES, unidades de conservação e terras
/// indígenas (GeoJSON em EPSG:4326, pedido pelo retângulo do imóvel) e a contagem do limite do bioma (<c>resultType=hits</c>).
/// </summary>
public static class LeitorInpe
{
    /// <summary>Polígonos de desmatamento do PRODES (<c>main_class</c> = desmatamento; as outras classes ficam de fora).</summary>
    public static ResultadoFonte<IReadOnlyList<PoligonoFonte>> LerDesmatamento(string json, Bioma bioma) =>
        Ler(json, p =>
        {
            if (LeitorSicar.Texto(p, "main_class") is { } classe && !classe.Equals("desmatamento", StringComparison.OrdinalIgnoreCase)) return null;
            var ano = LeitorSicar.Decimal(p, "year") is { } a ? (int?)a : AnoDaClasse(LeitorSicar.Texto(p, "class_name"));
            if (ano is null || LeitorSicar.Texto(p, "uuid") is not { } uuid) return null;
            var data = LeitorSicar.Texto(p, "image_date") is { } d && DateOnly.TryParse(d.Length >= 10 ? d[..10] : d, CultureInfo.InvariantCulture, out var dia) ? dia : (DateOnly?)null;
            return (FonteOcorrencia.Prodes, uuid, null, ano, data, LeitorSicar.Texto(p, "satellite"), LeitorSicar.Texto(p, "sensor"));
        }, bioma);

    public static ResultadoFonte<IReadOnlyList<PoligonoFonte>> LerUnidades(string json, Bioma bioma) =>
        Ler(json, p => LeitorSicar.Texto(p, "id") is { } id
            ? (FonteOcorrencia.UnidadeConservacao, $"uc-{id}", Juntar(LeitorSicar.Texto(p, "nome"), LeitorSicar.Texto(p, "categoria"), LeitorSicar.Texto(p, "esfera")),
                null, null, null, null)
            : null, bioma);

    public static ResultadoFonte<IReadOnlyList<PoligonoFonte>> LerTerrasIndigenas(string json, Bioma bioma) =>
        Ler(json, p => (LeitorSicar.Texto(p, "terrai_cod") ?? LeitorSicar.Texto(p, "id")) is { } id
            ? (FonteOcorrencia.TerraIndigena, $"ti-{id}", Juntar(LeitorSicar.Texto(p, "terrai_nom"), LeitorSicar.Texto(p, "etnia_nome"), LeitorSicar.Texto(p, "fase_ti")),
                null, null, null, null)
            : null, bioma);

    /// <summary>Quantas feições a consulta acharia (<c>numberOfFeatures</c> da resposta com <c>resultType=hits</c>); nulo se o formato mudou.</summary>
    public static int? LerContagem(string xml)
    {
        try
        {
            var raiz = XDocument.Parse(xml).Root;
            var atributo = raiz?.Attribute("numberOfFeatures") ?? raiz?.Attribute("numberMatched");
            return atributo is not null && int.TryParse(atributo.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    /// <summary>"d2004" → 2004.</summary>
    internal static int? AnoDaClasse(string? classe) =>
        classe is { Length: 5 } c && c[0] == 'd' && int.TryParse(c[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var ano) ? ano : null;

    private static string? Juntar(string? nome, params string?[] detalhes)
    {
        if (nome is null) return null;
        var resto = detalhes.Where(d => d is not null).ToList();
        return resto.Count == 0 ? nome : $"{nome} ({string.Join(", ", resto)})";
    }

    private static ResultadoFonte<IReadOnlyList<PoligonoFonte>> Ler(string json, Func<JsonObject,
        (FonteOcorrencia Fonte, string Id, string? Nome, int? Ano, DateOnly? Data, string? Satelite, string? Sensor)?> converter, Bioma bioma)
    {
        JsonNode? raiz;
        try { raiz = JsonNode.Parse(json); }
        catch (JsonException) { return Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(LeitorSicar.FormatoMudou); }
        if (raiz?["features"] is not JsonArray feicoes) return Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(LeitorSicar.FormatoMudou);

        var lista = new List<PoligonoFonte>();
        foreach (var feicao in feicoes)
        {
            if (feicao?["properties"] is not JsonObject p || feicao["geometry"] is not JsonObject geometria
                || LeitorSicar.Texto(geometria, "type") is not ("Polygon" or "MultiPolygon")
                || converter(p) is not { } c)
                continue;
            lista.Add(new PoligonoFonte(c.Fonte, bioma, c.Id, geometria.ToJsonString(), c.Nome, c.Ano, c.Data, c.Satelite, c.Sensor));
        }
        return Fonte.Certo<IReadOnlyList<PoligonoFonte>>(lista);
    }
}

/// <summary>Datas das fontes oficiais, que registram no horário de Brasília (com o horário de verão de antes de 2019).</summary>
public static class HorarioOficial
{
    public static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static DateOnly Dia(DateTimeOffset instante) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instante, Fuso).DateTime);

    /// <summary>
    /// Data do ArcGIS do IBAMA (milissegundos desde 1970). As bases do IBAMA gravam no horário de Brasília; a do ICMBio
    /// grava só o dia, à meia-noite UTC (<paramref name="diaEmUtc"/>), que no horário de Brasília cairia no dia anterior.
    /// </summary>
    internal static DateOnly? DoArcGis(JsonObject p, string campo, bool diaEmUtc = false) =>
        LeitorSicar.Decimal(p, campo) is { } ms && ms is > -2_000_000_000_000m and < 5_000_000_000_000m
            ? diaEmUtc ? DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds((long)ms).UtcDateTime)
                : Dia(DateTimeOffset.FromUnixTimeMilliseconds((long)ms))
            : null;
}

/// <summary>
/// Lê as respostas do serviço de mapas do IBAMA (ArcGIS, <c>f=geojson</c>, EPSG:4674): embargos do IBAMA e do ICMBio
/// (polígonos) e autos de infração do IBAMA (pontos). O pedido já vem só com os campos usados: nome, CPF e CNPJ de quem
/// foi autuado ou embargado nunca são pedidos. Resposta cortada pelo limite do serviço vira "fora do ar" com o que veio.
/// </summary>
public static class LeitorIbama
{
    public const string Cortada = "a resposta veio cortada pelo limite do serviço";

    public static ResultadoFonte<IReadOnlyList<PoligonoFonte>> LerEmbargosIbama(string json) =>
        LerPoligonos(json, p => LeitorSicar.Texto(p, "seq_tad") is { } seq
            ? new PoligonoFonte(FonteOcorrencia.EmbargoIbama, null, $"ibama-{seq}", "",
                Numero: Numero(LeitorSicar.Texto(p, "num_tad"), LeitorSicar.Texto(p, "serie_tad")),
                DataEvento: HorarioOficial.DoArcGis(p, "dat_embargo"),
                Descricao: Limitar(LeitorSicar.Texto(p, "des_tad"), 1000),
                LocalAproximado: string.Equals(LeitorSicar.Texto(p, "origem_geom"), "Ponto", StringComparison.OrdinalIgnoreCase),
                Srid: 4674)
            : null);

    public static ResultadoFonte<IReadOnlyList<PoligonoFonte>> LerEmbargosIcmbio(string json) =>
        LerPoligonos(json, p => (LeitorSicar.Texto(p, "vw_pk") ?? LeitorSicar.Texto(p, "objectid")) is { } id
            ? new PoligonoFonte(FonteOcorrencia.EmbargoIcmbio, null, $"icmbio-{id}", "",
                Nome: Limitar(LeitorSicar.Texto(p, "nome_uc"), 300),
                Numero: Numero(LeitorSicar.Texto(p, "numero_ai"), LeitorSicar.Texto(p, "serie")),
                DataEvento: HorarioOficial.DoArcGis(p, "data_auto", diaEmUtc: true),
                Descricao: Limitar(LeitorSicar.Texto(p, "desc_infra"), 1000),
                Srid: 4674)
            : null);

    public static ResultadoFonte<IReadOnlyList<PontoFonte>> LerAutos(string json) =>
        LeitorPontos.Ler(json, (p, lon, lat) => LeitorSicar.Texto(p, "seq_auto_infracao") is { } seq
            ? new PontoFonte(FontePonto.AutoInfracao, $"ai-{seq}", lon, lat,
                Data: HorarioOficial.DoArcGis(p, "dat_hora_auto_infracao"),
                Numero: Numero(LeitorSicar.Texto(p, "num_auto_infracao"), LeitorSicar.Texto(p, "ser_auto_infracao")),
                Descricao: Limitar(LeitorSicar.Texto(p, "des_auto_infracao") ?? LeitorSicar.Texto(p, "des_infracao"), 1000),
                Tipo: Limitar(LeitorSicar.Texto(p, "tipo_infracao"), 120),
                Situacao: Limitar(LeitorSicar.Texto(p, "ds_sit_auto_aie") ?? LeitorSicar.Texto(p, "des_status_formulario"), 120),
                Valor: LeitorSicar.Decimal(p, "val_auto_infracao") is { } v && v >= 0 ? Math.Round(v, 2) : null)
            : null);

    private static string? Numero(string? numero, string? serie) =>
        numero is null ? null : Limitar(serie is null ? numero : $"{numero}-{serie}", 40);

    internal static string? Limitar(string? texto, int tamanho) => texto is { } t && t.Length > tamanho ? t[..tamanho] : texto;

    private static ResultadoFonte<IReadOnlyList<PoligonoFonte>> LerPoligonos(string json, Func<JsonObject, PoligonoFonte?> converter)
    {
        var (feicoes, cortada, falha) = LeitorPontos.Feicoes(json);
        if (feicoes is null) return Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(falha!);
        var lista = new List<PoligonoFonte>();
        foreach (var feicao in feicoes)
        {
            if (feicao?["properties"] is not JsonObject p || feicao["geometry"] is not JsonObject geometria
                || LeitorSicar.Texto(geometria, "type") is not ("Polygon" or "MultiPolygon")
                || converter(p) is not { } poligono)
                continue;
            lista.Add(poligono with { GeometriaGeoJson = geometria.ToJsonString() });
        }
        return cortada
            ? new ResultadoFonte<IReadOnlyList<PoligonoFonte>>(SituacaoFonte.ForaDoAr, lista, Cortada)
            : Fonte.Certo<IReadOnlyList<PoligonoFonte>>(lista);
    }
}

/// <summary>
/// Lê os focos de queimada do INPE (WFS do Programa Queimadas, camadas <c>focos_{ano}_br_satref</c>, só o satélite de
/// referência, que permite comparar os anos). O dia é o da passagem do satélite no horário de Brasília.
/// </summary>
public static class LeitorQueimadas
{
    public static ResultadoFonte<IReadOnlyList<PontoFonte>> LerFocos(string json) =>
        LeitorPontos.Ler(json, (p, lon, lat) => (LeitorSicar.Texto(p, "foco_id") ?? LeitorSicar.Texto(p, "id_foco_bdq")) is { } id
            ? new PontoFonte(FontePonto.FocoQueimada, id, lon, lat,
                Data: LeitorSicar.Instante(p, "data_hora_gmt") is { } quando ? HorarioOficial.Dia(quando)
                    : LeitorSicar.Texto(p, "data_pas") is { } dia && DateOnly.TryParse(dia, CultureInfo.InvariantCulture, out var d) ? d : null,
                Satelite: LeitorIbama.Limitar(LeitorSicar.Texto(p, "satelite"), 60))
            : null);
}

/// <summary>GeoJSON de pontos (IBAMA e INPE) e a leitura comum das feições.</summary>
internal static class LeitorPontos
{
    /// <summary>As feições, se a resposta cortou pelo limite e, se não deu para ler, o motivo.</summary>
    public static (JsonArray? Feicoes, bool Cortada, string? Falha) Feicoes(string json)
    {
        JsonNode? raiz;
        try { raiz = JsonNode.Parse(json); }
        catch (JsonException) { return (null, false, LeitorSicar.FormatoMudou); }
        // O ArcGIS responde erro com HTTP 200 e um objeto "error"
        if (raiz?["error"] is JsonObject erro)
            return (null, false, LeitorSicar.Decimal(erro, "code") is { } codigo ? $"respondeu com erro {codigo}" : LeitorSicar.FormatoMudou);
        if (raiz?["features"] is not JsonArray feicoes) return (null, false, LeitorSicar.FormatoMudou);
        var cortada = raiz["exceededTransferLimit"] is JsonValue v1 && v1.TryGetValue<bool>(out var c1) && c1
            || raiz["properties"]?["exceededTransferLimit"] is JsonValue v2 && v2.TryGetValue<bool>(out var c2) && c2;
        return (feicoes, cortada, null);
    }

    public static ResultadoFonte<IReadOnlyList<PontoFonte>> Ler(string json, Func<JsonObject, double, double, PontoFonte?> converter)
    {
        var (feicoes, cortada, falha) = Feicoes(json);
        if (feicoes is null) return Fonte.ForaDoAr<IReadOnlyList<PontoFonte>>(falha!);
        var lista = new List<PontoFonte>();
        foreach (var feicao in feicoes)
        {
            if (feicao?["properties"] is not JsonObject p || feicao["geometry"] is not JsonObject geometria
                || LeitorSicar.Texto(geometria, "type") != "Point" || geometria["coordinates"] is not JsonArray { Count: >= 2 } xy
                || xy[0] is not JsonValue x || !x.TryGetValue<double>(out var lon) || xy[1] is not JsonValue y || !y.TryGetValue<double>(out var lat)
                || lon is < -180 or > 180 || lat is < -90 or > 90
                || converter(p, lon, lat) is not { } ponto)
                continue;
            lista.Add(ponto);
        }
        return cortada
            ? new ResultadoFonte<IReadOnlyList<PontoFonte>>(SituacaoFonte.ForaDoAr, lista, LeitorIbama.Cortada)
            : Fonte.Certo<IReadOnlyList<PontoFonte>>(lista);
    }
}

/// <summary>Uma página de alertas do MapBiomas Alerta: os alertas, quantas páginas há e se o token foi recusado.</summary>
public sealed record LeituraAlertas(IReadOnlyList<PoligonoFonte> Alertas, int Paginas, bool TokenRecusado = false, string? Falha = null);

/// <summary>
/// Lê as respostas da API GraphQL do MapBiomas Alerta: o token da entrada e os alertas (código, área, detecção,
/// publicação, classes, biomas e o desenho em WKT). Erro do GraphQL vem com HTTP 200 e uma lista "errors".
/// </summary>
public static class LeitorAlerta
{
    public static string? LerToken(string json)
    {
        try
        {
            return JsonNode.Parse(json)?["data"]?["signIn"] is JsonObject entrada ? LeitorSicar.Texto(entrada, "token") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A mensagem do primeiro erro da resposta GraphQL (ex.: e-mail e senha recusados), curta; nula sem erro.</summary>
    public static string? Erro(string json)
    {
        try
        {
            return JsonNode.Parse(json)?["errors"] is JsonArray { Count: > 0 } erros && erros[0] is JsonObject e
                ? LeitorIbama.Limitar(LeitorSicar.Texto(e, "message"), 120)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static LeituraAlertas Ler(string json)
    {
        JsonNode? raiz;
        try { raiz = JsonNode.Parse(json); }
        catch (JsonException) { return new([], 0, Falha: LeitorSicar.FormatoMudou); }
        if (raiz?["errors"] is JsonArray { Count: > 0 } erros)
        {
            var mensagem = erros[0] is JsonObject e ? LeitorSicar.Texto(e, "message") ?? "" : "";
            var codigo = erros[0]?["extensions"] is JsonObject x ? LeitorSicar.Texto(x, "code") ?? "" : "";
            var recusado = mensagem.Contains("token", StringComparison.OrdinalIgnoreCase)
                || codigo.Contains("UNAUTHENTICATED", StringComparison.OrdinalIgnoreCase);
            return new([], 0, recusado, recusado ? "a plataforma recusou o acesso" : $"a plataforma respondeu com erro ({LeitorIbama.Limitar(mensagem, 120)})");
        }
        if (raiz?["data"]?["alerts"] is not JsonObject alertas || alertas["collection"] is not JsonArray colecao)
            return new([], 0, Falha: LeitorSicar.FormatoMudou);

        var lista = new List<PoligonoFonte>();
        foreach (var item in colecao)
        {
            if (item is not JsonObject a || LeitorSicar.Texto(a, "alertCode") is not { } codigo
                || LeitorSicar.Texto(a, "geometryWkt") is not { } wkt || Dia(LeitorSicar.Texto(a, "detectedAt")) is not { } detectado)
                continue;
            var biomas = Textos(a["crossedBiomes"]);
            lista.Add(new PoligonoFonte(FonteOcorrencia.AlertaMapbiomas, biomas.Select(BiomaPeloNome).FirstOrDefault(b => b is not null),
                $"alerta-{codigo}", wkt,
                Nome: LeitorIbama.Limitar(biomas.Count == 0 ? null : string.Join(", ", biomas), 300),
                Numero: LeitorIbama.Limitar(codigo, 40),
                DataEvento: detectado,
                Descricao: LeitorIbama.Limitar(Textos(a["deforestationClasses"]) is { Count: > 0 } classes ? string.Join(", ", classes) : null, 1000),
                Srid: 4326, GeometriaWkt: true,
                DataPublicacao: Dia(LeitorSicar.Texto(a, "publishedAt"))));
        }
        var paginas = alertas["metadata"] is JsonObject m && LeitorSicar.Decimal(m, "totalPages") is { } p ? (int)p : 1;
        return new(lista, Math.Max(1, paginas));
    }

    /// <summary>"Mata Atlântica" → <see cref="Bioma.MataAtlantica"/>.</summary>
    public static Bioma? BiomaPeloNome(string nome) => SemAcento(nome).Replace(" ", "", StringComparison.Ordinal) switch
    {
        "amazonia" => Bioma.Amazonia,
        "caatinga" => Bioma.Caatinga,
        "cerrado" => Bioma.Cerrado,
        "mataatlantica" => Bioma.MataAtlantica,
        "pampa" => Bioma.Pampa,
        "pantanal" => Bioma.Pantanal,
        _ => null,
    };

    internal static string SemAcento(string texto)
    {
        var decomposto = texto.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string([.. decomposto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);
    }

    internal static DateOnly? Dia(string? texto) =>
        texto is { Length: >= 10 } t && DateOnly.TryParseExact(t[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
        : texto is { Length: >= 10 } b && DateOnly.TryParseExact(b[..10], "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var br) ? br
        : null;

    private static List<string> Textos(JsonNode? no) =>
        no is JsonArray lista ? [.. lista.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var s) ? s.Trim() : null)
            .Where(s => !string.IsNullOrEmpty(s)).Select(s => s!).Distinct()] : [];
}

/// <summary>
/// Lê as camadas temáticas da consulta pública do CAR (GeoJSON em EPSG:4674; o nome da camada vem no começo do id de cada
/// feição: <c>arl_proposta.uuid</c>) e os dados do imóvel na API (<c>lastRectification</c> em dd/mm/aaaa).
/// </summary>
public static class LeitorCarTemas
{
    /// <summary>A classe gravada para cada camada do CAR (todas as APP viram "app"); nula para camada que não entra.</summary>
    public static string? Classe(string camada) => camada switch
    {
        _ when camada.StartsWith("app_", StringComparison.Ordinal) => "app",
        "arl_proposta" => "rl_proposta",
        "arl_averbada" => "rl_averbada",
        "arl_aprovada_nao_averbada" => "rl_aprovada",
        "vegetacao_nativa" or "area_consolidada" or "area_pousio" => camada,
        _ when camada.StartsWith("area_uso_restrito", StringComparison.Ordinal) => "uso_restrito",
        "area_servidao_administrativa_total" => "servidao",
        _ => null,
    };

    public static ResultadoFonte<TemasCar> Ler(string json, string? detalhe)
    {
        JsonNode? raiz;
        try { raiz = JsonNode.Parse(json); }
        catch (JsonException) { return Fonte.ForaDoAr<TemasCar>(LeitorSicar.FormatoMudou); }
        if (raiz?["features"] is not JsonArray feicoes) return Fonte.ForaDoAr<TemasCar>(LeitorSicar.FormatoMudou);

        var porClasse = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        int? retificacoes = null;
        DateOnly? atualizado = null;
        foreach (var feicao in feicoes)
        {
            if (feicao is not JsonObject f || LeitorSicar.Texto(f, "id") is not { } id || id.IndexOf('.', StringComparison.Ordinal) is var ponto && ponto <= 0
                || Classe(id[..ponto]) is not { } classe
                || f["geometry"] is not JsonObject geometria || LeitorSicar.Texto(geometria, "type") is not ("Polygon" or "MultiPolygon"))
                continue;
            if (!porClasse.TryGetValue(classe, out var lista)) porClasse[classe] = lista = [];
            lista.Add(geometria.ToJsonString());
            if (f["properties"] is JsonObject p)
            {
                if (LeitorSicar.Decimal(p, "nu_retificacao") is { } n && n >= 0) retificacoes = Math.Max(retificacoes ?? 0, (int)n);
                if (LeitorAlerta.Dia(LeitorSicar.Texto(p, "dt_atualizacao")) is { } d && (atualizado is null || d > atualizado)) atualizado = d;
            }
        }
        DateOnly? ultima = null;
        if (detalhe is not null)
        {
            try
            {
                if (JsonNode.Parse(detalhe) is JsonObject d) ultima = LeitorAlerta.Dia(LeitorSicar.Texto(d, "lastRectification"));
            }
            catch (JsonException)
            {
                // A API dos dados do imóvel é só para a data: sem ela, vale a das camadas
            }
        }
        if (ultima is null && retificacoes > 0) ultima = atualizado;
        return Fonte.Certo(new TemasCar([.. porClasse.Select(c => new CamadaFonte(CamadaMapa.CarTema, c.Key, c.Value))], retificacoes, ultima));
    }
}

/// <summary>
/// Lê o WFS do acervo fundiário do INCRA (GeoJSON). Guarda só o código da parcela ou do certificado e a data: nome do
/// imóvel e do detentor ficam de fora.
/// </summary>
public static class LeitorIncra
{
    private static readonly string[] Codigos = ["parcela_co", "parcela_codigo", "codigo_imo", "num_certif", "cod_imovel", "id"];
    private static readonly string[] Datas = ["data_aprovacao", "data_aprov", "data_certi", "data_certif", "data_submi"];

    public static ResultadoFonte<IReadOnlyList<PoligonoFonte>> Ler(string json, FonteOcorrencia fonte, string camada)
    {
        JsonNode? raiz;
        try { raiz = JsonNode.Parse(json); }
        catch (JsonException) { return Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(LeitorSicar.FormatoMudou); }
        if (raiz?["features"] is not JsonArray feicoes) return Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>(LeitorSicar.FormatoMudou);
        var lista = new List<PoligonoFonte>();
        var ordem = 0;
        foreach (var feicao in feicoes)
        {
            ordem++;
            if (feicao?["properties"] is not JsonObject p || feicao["geometry"] is not JsonObject geometria
                || LeitorSicar.Texto(geometria, "type") is not ("Polygon" or "MultiPolygon"))
                continue;
            var campos = p.ToDictionary(c => c.Key.ToLowerInvariant(), c => c.Value);
            var minusculas = new JsonObject(campos.Select(c => KeyValuePair.Create(c.Key, c.Value?.DeepClone())));
            var codigo = Codigos.Select(c => LeitorSicar.Texto(minusculas, c)).FirstOrDefault(c => c is not null)
                ?? (feicao["id"] is JsonValue v ? v.ToString() : null) ?? ordem.ToString(CultureInfo.InvariantCulture);
            lista.Add(new PoligonoFonte(fonte, null, LeitorIbama.Limitar($"{camada}-{codigo}", 200)!, geometria.ToJsonString(),
                Numero: LeitorIbama.Limitar(codigo, 40),
                DataEvento: Datas.Select(c => LeitorAlerta.Dia(LeitorSicar.Texto(minusculas, c))).FirstOrDefault(d => d is not null),
                Srid: 4674));
        }
        return Fonte.Certo<IReadOnlyList<PoligonoFonte>>(lista);
    }
}

/// <summary>Lê as respostas do serviço de recortes (pipeline/servico_recortes.py): GeoJSON em EPSG:4674 por classe.</summary>
public static class LeitorRecortes
{
    /// <summary>Classes de declividade da Embrapa, do plano ao escarpado, com o limite de cima em %.</summary>
    public static readonly IReadOnlyList<(string Classe, double Ate)> ClassesRelevo =
    [
        ("plano", 3), ("suave_ondulado", 8), ("ondulado", 20), ("forte_ondulado", 45), ("montanhoso", 75), ("escarpado", double.PositiveInfinity),
    ];

    public static ResultadoFonte<RelevoImovel> LerRelevo(string json)
    {
        if (Raiz(json) is not { } r || LeitorSicar.Decimal(r, "altitude_minima_m") is not { } minima || LeitorSicar.Decimal(r, "altitude_maxima_m") is not { } maxima
            || LeitorSicar.Decimal(r, "altitude_media_m") is not { } media || LeitorSicar.Decimal(r, "declividade_media_pct") is not { } declividade
            || minima > maxima || declividade < 0 || r["classes"] is not JsonArray)
            return Fonte.ForaDoAr<RelevoImovel>(LeitorSicar.FormatoMudou);
        var classes = Classes(r["classes"], CamadaMapa.Declividade, c => ClassesRelevo.Any(x => x.Classe == c));
        return Fonte.Certo(new RelevoImovel(Referencia(r, "Copernicus DEM GLO-30"), minima, maxima, media, declividade, classes));
    }

    public static ResultadoFonte<MapaClasses> LerCobertura(string json) =>
        Raiz(json) is { } r && r["classes"] is JsonArray
            ? Fonte.Certo(new MapaClasses(Referencia(r, "MapBiomas"), Ano(r), Classes(r["classes"], CamadaMapa.Cobertura, Inteira)))
            : Fonte.ForaDoAr<MapaClasses>(LeitorSicar.FormatoMudou);

    public static ResultadoFonte<MapaClasses> LerPastagem(string json) =>
        Raiz(json) is { } r && r["idade"] is JsonArray && r["vigor"] is JsonArray
            ? Fonte.Certo(new MapaClasses(Referencia(r, "MapBiomas Pastagem"), Ano(r),
                [.. Classes(r["idade"], CamadaMapa.PastagemIdade, Inteira), .. Classes(r["vigor"], CamadaMapa.PastagemVigor, c => c is "1" or "2" or "3")]))
            : Fonte.ForaDoAr<MapaClasses>(LeitorSicar.FormatoMudou);

    private static bool Inteira(string classe) => int.TryParse(classe, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 1000;

    private static JsonObject? Raiz(string json)
    {
        try { return JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { return null; }
    }

    private static string Referencia(JsonObject r, string padrao) => LeitorIbama.Limitar(LeitorSicar.Texto(r, "referencia"), 200) ?? padrao;

    private static int? Ano(JsonObject r) => LeitorSicar.Decimal(r, "ano") is { } a && a is >= 1985 and <= 2100 ? (int)a : null;

    private static List<CamadaFonte> Classes(JsonNode? lista, CamadaMapa camada, Func<string, bool> valida) =>
        lista is not JsonArray itens ? [] :
        [.. itens.OfType<JsonObject>()
            .Select(i => (Classe: LeitorSicar.Texto(i, "classe"), Geometria: i["geometria"] as JsonObject))
            .Where(i => i.Classe is not null && valida(i.Classe) && i.Geometria is not null
                && LeitorSicar.Texto(i.Geometria, "type") is "Polygon" or "MultiPolygon")
            .GroupBy(i => i.Classe!)
            .Select(g => new CamadaFonte(camada, g.Key, [.. g.Select(i => i.Geometria!.ToJsonString())]))];
}
