using System.Globalization;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Regras da consulta pela localização: confere o ponto que chegou do celular, escolhe em que camadas do SICAR (uma por
/// UF) procurar, o raio da busca pela precisão do GPS e o que fazer com os CARs achados. Função pura.
/// </summary>
public sealed class ServicoConsultaLocal(Frases frases)
{
    /// <summary>
    /// Retângulo de cada UF (malha do IBGE, 2022, arredondado para fora). O ponto perto da divisa cai em mais de um e a
    /// busca vai a todos: o desenho do CAR decide.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, Retangulo> RetanguloDaUf = new Dictionary<string, Retangulo>(StringComparer.Ordinal)
    {
        ["RO"] = new(-66.81, -13.69, -59.78, -7.98), ["AC"] = new(-73.98, -11.15, -66.63, -7.11),
        ["AM"] = new(-73.80, -9.82, -56.10, 2.24), ["RR"] = new(-64.81, -1.58, -58.90, 5.27),
        ["PA"] = new(-58.90, -9.84, -46.06, 2.58), ["AP"] = new(-54.87, -1.22, -49.88, 4.51),
        ["TO"] = new(-50.74, -13.47, -45.70, -5.17), ["MA"] = new(-48.76, -10.26, -41.80, -1.05),
        ["PI"] = new(-46.01, -10.92, -40.37, -2.76), ["CE"] = new(-41.41, -7.86, -37.25, -2.80),
        ["RN"] = new(-38.57, -6.93, -34.97, -4.83), ["PB"] = new(-38.77, -8.30, -34.80, -6.03),
        ["PE"] = new(-41.36, -9.48, -34.83, -7.27), ["AL"] = new(-38.24, -10.50, -35.15, -8.82),
        ["SE"] = new(-38.24, -11.57, -36.40, -9.52), ["BA"] = new(-46.56, -18.34, -37.34, -8.55),
        ["MG"] = new(-51.04, -22.91, -39.86, -14.25), ["ES"] = new(-41.87, -21.30, -39.67, -17.89),
        ["RJ"] = new(-44.88, -23.37, -40.96, -20.77), ["SP"] = new(-53.11, -25.31, -44.17, -19.79),
        ["PR"] = new(-54.62, -26.72, -48.10, -22.53), ["SC"] = new(-53.84, -29.36, -48.37, -25.98),
        ["RS"] = new(-57.59, -33.74, -49.70, -27.09), ["MS"] = new(-58.17, -24.07, -50.93, -17.17),
        ["MT"] = new(-61.63, -18.04, -50.22, -7.36), ["GO"] = new(-53.24, -19.47, -45.91, -12.40),
        ["DF"] = new(-48.28, -16.05, -47.31, -15.50),
    };

    /// <summary>Folga em volta do retângulo de cada UF (~5 km): a malha arredondada não deixa ponto de fora.</summary>
    public const double FolgaUfGraus = 0.05;

    /// <summary>
    /// Raio da busca em volta do ponto: a precisão do GPS, nunca menos de 10 m nem mais de 500 m. CAR a até essa
    /// distância também aparece (o ponto pode ter caído um pouco fora do desenho certo).
    /// </summary>
    public const int RaioMinimoM = 10;
    public const int RaioMaximoM = 500;

    /// <summary>Precisão pior que esta o banco recusa (o celular sem GPS, só pela antena, erra quilômetros).</summary>
    public const int PrecisaoMaximaM = 5000;

    public const int NotaMaxima = 120;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly FrasesConsultaLocal _t = frases.ConsultaCar.Local;

    public FrasesConsultaLocal Textos => _t;

    /// <summary>As UFs em que procurar o CAR do ponto (vazio: fora do Brasil).</summary>
    public static IReadOnlyList<string> UfsDoPonto(Ponto p) =>
        [.. RetanguloDaUf.Where(r => p.Lon >= r.Value.MinLon - FolgaUfGraus && p.Lon <= r.Value.MaxLon + FolgaUfGraus
                                  && p.Lat >= r.Value.MinLat - FolgaUfGraus && p.Lat <= r.Value.MaxLat + FolgaUfGraus)
                         .Select(r => r.Key).Order(StringComparer.Ordinal)];

    public static int Raio(int precisaoM) => Math.Clamp(precisaoM, RaioMinimoM, RaioMaximoM);

    /// <summary>O retângulo em volta do ponto, do tamanho do raio, para pedir ao SICAR.</summary>
    public static Retangulo RetanguloDeBusca(Ponto p, int raioM) => new Retangulo(p.Lon, p.Lat, p.Lon, p.Lat).Ampliado(raioM);

    /// <summary>
    /// Lê o ponto como o formulário mandou (latitude e longitude com ponto decimal, precisão em metros, hora do GPS em
    /// milissegundos) e devolve o ponto ou os erros por campo. A hora do GPS depois de agora (relógio do celular adiantado)
    /// vira agora; sem ela, também.
    /// </summary>
    public (PontoMarcado? Ponto, IReadOnlyDictionary<string, string> Erros) Ler(string? lat, string? lon, string? precisao,
        string? marcadoEm, string? nota, Guid envio, DateTimeOffset agora)
    {
        var erros = new Dictionary<string, string>();
        static double? Numero(string? texto) =>
            double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
        var (la, lo, pr) = (Numero(lat), Numero(lon), Numero(precisao));
        if (la is null || lo is null || pr is null || pr < 0) erros["Local"] = _t.ErroLocal;
        else if (pr > PrecisaoMaximaM) erros["Local"] = Frases.Preencher(_t.ErroPrecisao, ("metros", Math.Round(pr.Value).ToString("#,##0", PtBr)));
        else if (UfsDoPonto(new Ponto(lo.Value, la.Value)).Count == 0) erros["Local"] = _t.ErroForaDoBrasil;
        var limpa = string.IsNullOrWhiteSpace(nota) ? null : nota.Trim();
        if (limpa is { Length: > NotaMaxima }) erros["Nota"] = Frases.Preencher(_t.ErroNota, ("letras", NotaMaxima));
        if (envio == Guid.Empty) erros["Local"] = _t.ErroLocal;
        if (erros.Count > 0) return (null, erros);

        var hora = long.TryParse(marcadoEm, NumberStyles.None, CultureInfo.InvariantCulture, out var ms) && ms > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(Math.Min(ms, agora.ToUnixTimeMilliseconds()))
            : agora;
        return (new PontoMarcado(Math.Round(la!.Value, 7), Math.Round(lo!.Value, 7), (int)Math.Ceiling(pr!.Value), hora, limpa, envio), erros);
    }

    /// <summary>
    /// Com os CARs achados e a distância de cada um até o ponto (0 = dentro): um só, com o ponto dentro, vira a consulta;
    /// nenhum a até o raio, "nenhum"; o resto o profissional escolhe (sobreposição, divisa, GPS impreciso). A lista vai
    /// do mais perto para o mais longe, o CAR ativo antes, e o mesmo código aparece uma vez.
    /// </summary>
    public static (SituacaoLocal Situacao, IReadOnlyList<CandidatoLocal> Candidatos) Decidir(IEnumerable<CandidatoLocal> achados, int raioM)
    {
        List<CandidatoLocal> lista = [.. achados.Where(c => c.DistanciaM <= raioM)
            .GroupBy(c => c.Codigo, StringComparer.Ordinal).Select(g => g.MinBy(c => c.DistanciaM)!)
            .OrderBy(c => c.DistanciaM).ThenBy(c => c.Status == "AT" ? 0 : 1).ThenBy(c => c.Codigo, StringComparer.Ordinal)];
        return lista switch
        {
            [] => (SituacaoLocal.Nenhum, lista),
            [{ Dentro: true }] => (SituacaoLocal.Consultado, lista),
            _ => (SituacaoLocal.Escolher, lista),
        };
    }

    /// <summary>"no imóvel" ou "a 40 m do ponto", ao lado de cada CAR para escolher.</summary>
    public string Distancia(CandidatoLocal c) => c.Dentro ? _t.Dentro
        : Frases.Preencher(_t.ADistancia, ("metros", c.DistanciaM.ToString("#,##0", PtBr)));

    /// <summary>"-12,3103; -45,5976" (latitude; longitude), como os aplicativos de mapa mostram.</summary>
    public static string Coordenadas(double lat, double lon) =>
        lat.ToString("0.000000", CultureInfo.InvariantCulture) + ", " + lon.ToString("0.000000", CultureInfo.InvariantCulture);

    public string NomeSituacao(SituacaoLocal s) => s switch
    {
        SituacaoLocal.Escolher => _t.SituacaoEscolher,
        SituacaoLocal.Nenhum => _t.SituacaoNenhum,
        SituacaoLocal.Consultado => _t.SituacaoConsultado,
        _ => _t.SituacaoEsperando,
    };
}
