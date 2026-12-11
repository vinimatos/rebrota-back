using System.Globalization;
using System.Text;
using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Melhorias e obras, sem banco e sem tela: lê o desenho que vem do editor do mapa (GeoJSON), põe a lista na ordem do
/// que pede atenção e diz as medidas do desenho em palavras. Os metros e a área vêm do banco (geography); aqui só se
/// escrevem.
/// </summary>
public static class ServicoMelhorias
{
    /// <summary>Peças num desenho (as duas camadas juntas).</summary>
    public const int MaximoPecas = 300;
    /// <summary>Pontos de uma cerca ou de uma área.</summary>
    public const int MaximoPontos = 500;
    /// <summary>Fotos que valem numa obra.</summary>
    public const int MaximoFotos = 12;
    /// <summary>Linhas do orçamento.</summary>
    public const int MaximoItens = 100;
    /// <summary>O motivo do <see cref="LerDesenho"/> quando uma área tem as linhas cruzadas (os cantos fora de ordem).</summary>
    public const string ErroCruzada = "cruzada";

    /// <summary>
    /// Lê o desenho do editor: um FeatureCollection em que cada peça diz a camada ("hoje" ou "plano"), o modelo e, nas
    /// peças de ponto, a largura, o comprimento e o giro. A geometria sai reescrita (só os números), nunca o texto que
    /// chegou. Nulo com o motivo quando algo não confere: o desenho não se grava pela metade.
    /// </summary>
    public static (IReadOnlyList<PecaNova>? Pecas, string? Erro) LerDesenho(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return ([], null);
        try
        {
            using var documento = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            var raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("features", out var feicoes) || feicoes.ValueKind != JsonValueKind.Array)
                return (null, "sem features");
            if (feicoes.GetArrayLength() > MaximoPecas) return (null, "peças demais");
            var pecas = new List<PecaNova>();
            foreach (var feicao in feicoes.EnumerateArray())
            {
                var (peca, erro) = LerPeca(feicao);
                if (peca is null) return (null, erro);
                pecas.Add(peca);
            }
            return (pecas, null);
        }
        catch (JsonException)
        {
            return (null, "json inválido");
        }
    }

    private static (PecaNova? Peca, string? Erro) LerPeca(JsonElement feicao)
    {
        if (feicao.ValueKind != JsonValueKind.Object
            || !feicao.TryGetProperty("properties", out var p) || p.ValueKind != JsonValueKind.Object
            || !feicao.TryGetProperty("geometry", out var g) || g.ValueKind != JsonValueKind.Object)
            return (null, "peça sem dados");
        if (Texto(p, "camada") is not { } c || !ValoresBanco.TentarDoBanco<CamadaPeca>(c, out var camada)) return (null, "camada");
        if (Texto(p, "modelo") is not { } m || !ValoresBanco.TentarDoBanco<ModeloPeca>(m, out var modelo)) return (null, "modelo");
        var rotulo = Texto(p, "rotulo")?.Trim();
        if (rotulo is { Length: 0 }) rotulo = null;
        if (rotulo is { Length: > 40 }) rotulo = rotulo[..40].TrimEnd();
        var altura = Numero(p, "altura");
        if (altura is { } a && (a < 0.1m || a > 20)) return (null, "altura");

        var tipo = Texto(g, "type");
        if (!g.TryGetProperty("coordinates", out var coordenadas)) return (null, "sem coordenadas");
        var padrao = modelo.Padrao();
        switch (modelo.Forma())
        {
            case FormaPeca.Ponto:
            {
                if (tipo != "Point" || Ponto(coordenadas) is not { } ponto) return (null, "ponto");
                var largura = Numero(p, "largura") ?? padrao.LarguraM;
                var comprimento = Numero(p, "comprimento") ?? padrao.ComprimentoM;
                if (largura is < 0.1m or > 200 || comprimento is < 0.1m or > 200) return (null, "medidas");
                var giro = Numero(p, "rotacao") ?? 0;
                giro = Math.Round(((giro % 360) + 360) % 360, 1);
                if (giro >= 360) giro = 0;
                return (new PecaNova(camada, modelo, GeoJsonPonto(ponto), rotulo, Math.Round(largura, 2), Math.Round(comprimento, 2), giro, altura), null);
            }
            case FormaPeca.Linha:
            {
                if (tipo != "LineString" || Linha(coordenadas) is not { Count: >= 2 and <= MaximoPontos } linha) return (null, "linha");
                return (new PecaNova(camada, modelo, GeoJson("LineString", "[" + Pontos(linha) + "]"), rotulo, null, null, null, altura), null);
            }
            default:
            {
                if (tipo != "Polygon" || coordenadas.ValueKind != JsonValueKind.Array || coordenadas.GetArrayLength() != 1
                    || Linha(coordenadas[0]) is not { Count: >= 3 } anel) return (null, "área");
                if (anel[0] != anel[^1]) anel.Add(anel[0]);
                if (anel.Count < 4 || anel.Count > MaximoPontos + 1) return (null, "área");
                if (AnelSeCruza(anel)) return (null, ErroCruzada);
                return (new PecaNova(camada, modelo, GeoJson("Polygon", "[[" + Pontos(anel) + "]]"), rotulo, null, null, null, altura), null);
            }
        }
    }

    /// <summary>
    /// Se a área tem as linhas cruzadas (o "laço" de quem tocou os cantos fora de ordem) ou não tem tamanho (os cantos
    /// em fila). O banco recusaria a forma (ST_IsValid); aqui o produtor recebe o motivo certo.
    /// </summary>
    /// <param name="anel">Os cantos, com o primeiro repetido no fim.</param>
    public static bool AnelSeCruza(IReadOnlyList<(double Lon, double Lat)> anel)
    {
        var n = anel.Count - 1;
        if (n < 3) return true;
        // Sem tamanho: a área (fórmula do laço) praticamente zero
        var dobro = 0.0;
        for (var i = 0; i < n; i++) dobro += anel[i].Lon * anel[i + 1].Lat - anel[i + 1].Lon * anel[i].Lat;
        if (Math.Abs(dobro) < 1e-14) return true;
        for (var i = 0; i < n; i++)
            for (var j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue; // o primeiro e o último lado se encontram no primeiro canto
                if (SeTocam(anel[i], anel[i + 1], anel[j], anel[j + 1])) return true;
            }
        return false;
    }

    private static bool SeTocam((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d)
    {
        static double Lado((double X, double Y) p, (double X, double Y) q, (double X, double Y) r) =>
            (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
        static bool Entre((double X, double Y) p, (double X, double Y) q, (double X, double Y) r) =>
            Math.Min(p.X, q.X) <= r.X && r.X <= Math.Max(p.X, q.X) && Math.Min(p.Y, q.Y) <= r.Y && r.Y <= Math.Max(p.Y, q.Y);
        var (d1, d2, d3, d4) = (Lado(c, d, a), Lado(c, d, b), Lado(a, b, c), Lado(a, b, d));
        if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0))) return true;
        return (d1 == 0 && Entre(c, d, a)) || (d2 == 0 && Entre(c, d, b)) || (d3 == 0 && Entre(a, b, c)) || (d4 == 0 && Entre(a, b, d));
    }

    // Brasil com folga (o banco confere depois que a peça fica na fazenda)
    private static (double Lon, double Lat)? Ponto(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() < 2) return null;
        if (e[0].ValueKind != JsonValueKind.Number || e[1].ValueKind != JsonValueKind.Number) return null;
        var (lon, lat) = (e[0].GetDouble(), e[1].GetDouble());
        if (!double.IsFinite(lon) || !double.IsFinite(lat) || lon is < -75 or > -28 || lat is < -35 or > 7) return null;
        return (Math.Round(lon, 8), Math.Round(lat, 8));
    }

    private static List<(double Lon, double Lat)>? Linha(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() > MaximoPontos + 1) return null;
        var pontos = new List<(double, double)>();
        foreach (var item in e.EnumerateArray())
        {
            if (Ponto(item) is not { } ponto) return null;
            // Toque repetido no mesmo lugar não vira ponto
            if (pontos.Count > 0 && pontos[^1] == ponto) continue;
            pontos.Add(ponto);
        }
        return pontos;
    }

    private static string Pontos(IEnumerable<(double Lon, double Lat)> pontos) =>
        string.Join(",", pontos.Select(x => $"[{x.Lon.ToString("R", CultureInfo.InvariantCulture)},{x.Lat.ToString("R", CultureInfo.InvariantCulture)}]"));

    private static string GeoJsonPonto((double Lon, double Lat) p) => GeoJson("Point", Pontos([p]));

    private static string GeoJson(string tipo, string coordenadas) => $$"""{"type":"{{tipo}}","coordinates":{{coordenadas}}}""";

    private static string? Texto(JsonElement objeto, string nome) =>
        objeto.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static decimal? Numero(JsonElement objeto, string nome)
    {
        if (!objeto.TryGetProperty(nome, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var n)) return n;
        return v.ValueKind == JsonValueKind.String ? Numeros.Ler(v.GetString()) : null;
    }

    /// <summary>
    /// A lista na ordem do que pede atenção: em obra, orçadas, ideias e prontas por último; dentro de cada uma, a
    /// previsão mais perto primeiro (sem previsão depois) e o nome.
    /// </summary>
    public static IReadOnlyList<Melhoria> Ordenar(IEnumerable<Melhoria> melhorias) =>
    [
        .. melhorias.OrderBy(m => m.Situacao switch
            {
                SituacaoMelhoria.EmObra => 0,
                SituacaoMelhoria.Orcado => 1,
                SituacaoMelhoria.Ideia => 2,
                _ => 3,
            })
            .ThenBy(m => m.Previsao ?? DateOnly.MaxValue)
            .ThenBy(m => m.Nome, StringComparer.CurrentCultureIgnoreCase),
    ];

    /// <summary>
    /// As medidas de uma camada do desenho, em palavras, uma linha por tipo de peça: "Cerca: 320 m (3 trechos)",
    /// "Curral: 850 m² · 120 m em volta", "Balança: 1 × 2,6 m", "Cocho: 2 de 0,6 × 5 m".
    /// </summary>
    public static IReadOnlyList<string> Medidas(IEnumerable<PecaMelhoria> pecas, CamadaPeca camada, FrasesMelhorias t)
    {
        var linhas = new List<string>();
        foreach (var grupo in pecas.Where(p => p.Camada == camada).GroupBy(p => p.Modelo).OrderBy(g => g.Key))
        {
            var nome = grupo.Key.Nome();
            var lista = grupo.ToList();
            switch (grupo.Key.Forma())
            {
                case FormaPeca.Linha:
                {
                    var metros = lista.Sum(p => p.Metros ?? 0);
                    linhas.Add(Frases.Preencher(lista.Count == 1 ? t.MedidaLinha : t.MedidaLinhas,
                        ("nome", nome), ("metros", Numeros.Metros(Math.Round(metros))), ("n", lista.Count)));
                    break;
                }
                case FormaPeca.Area:
                {
                    var area = lista.Sum(p => p.AreaM2 ?? 0);
                    var metros = lista.Sum(p => p.Metros ?? 0);
                    linhas.Add(Frases.Preencher(lista.Count == 1 ? t.MedidaArea : t.MedidaAreas,
                        ("nome", nome), ("area", AreaEmPalavras(area)), ("metros", Numeros.Metros(Math.Round(metros))), ("n", lista.Count)));
                    break;
                }
                default:
                {
                    // Peças iguais juntas ("2 de 0,6 × 5 m"); medidas diferentes, uma por uma
                    var partes = lista.GroupBy(p => (p.LarguraM, p.ComprimentoM))
                        .Select(m => (m.Count() == 1 ? "" : $"{m.Count()} de ") + Medida(m.Key.LarguraM, m.Key.ComprimentoM));
                    linhas.Add($"{nome}: {string.Join("; ", partes)}");
                    break;
                }
            }
        }
        return linhas;
    }

    /// <summary>"1 × 2,6 m".</summary>
    public static string Medida(decimal? largura, decimal? comprimento) =>
        $"{Numeros.UmaCasa(Math.Round(largura ?? 0, 2))} × {Numeros.Metros(Math.Round(comprimento ?? 0, 2))}";

    /// <summary>A área com a medida do produtor: em m² até 1 tarefa; acima, em tarefas (4.356 m², a tarefa baiana).</summary>
    public static string AreaEmPalavras(decimal areaM2)
    {
        const decimal tarefa = 4356m;
        if (areaM2 < tarefa) return $"{Numeros.Inteiro((int)Math.Round(areaM2))} m²";
        var tarefas = Math.Round(areaM2 / tarefa, 1);
        return $"{Numeros.UmaCasa(tarefas)} {(tarefas == 1 ? "tarefa" : "tarefas")}";
    }

    /// <summary>"Gasto até agora: R$ 3.200,00 de R$ 8.000,00 orçado", ou só o gasto quando não há orçamento.</summary>
    public static string GastoEmPalavras(decimal gasto, decimal orcado, FrasesMelhorias t) => orcado > 0
        ? Frases.Preencher(t.GastoDoOrcado, ("gasto", Numeros.Reais(gasto)), ("orcado", Numeros.Reais(orcado)))
        : Frases.Preencher(t.GastoAteAgora, ("gasto", Numeros.Reais(gasto)));

    /// <summary>"para março" ou "para março de 2027".</summary>
    public static string? PrevisaoEmPalavras(DateOnly? previsao, DateOnly hoje, FrasesMelhorias t) => previsao is { } p
        ? Frases.Preencher(t.PrevisaoEm, ("mes", Datas.MesPorExtenso(p.Year, p.Month, hoje.Year)))
        : null;

    /// <summary>
    /// Confere uma linha do orçamento. Erros por campo ("Item", "Quantidade", "ValorUnitario", "Unidade"). A quantidade
    /// em branco vale 1 (a empreita, o serviço fechado).
    /// </summary>
    public static (ItemOrcamento? Item, Dictionary<string, string> Erros) LerItem(string? descricao, string? quantidade, string? unidade,
        string? valorUnitario, FrasesMelhorias t)
    {
        var erros = new Dictionary<string, string>();
        var nome = descricao?.Trim();
        if (nome is not { Length: >= 2 and <= 80 }) erros["Item"] = t.ErroItem;
        decimal? qtd = string.IsNullOrWhiteSpace(quantidade) ? 1 : Numeros.Ler(quantidade);
        if (qtd is not > 0 || qtd > 1_000_000) erros["Quantidade"] = t.ErroNumero;
        var valor = Numeros.Ler(valorUnitario);
        if (valor is not >= 0 || valor > 100_000_000) erros["ValorUnitario"] = t.ErroNumero;
        var un = unidade?.Trim();
        if (un is { Length: 0 }) un = null;
        if (un is { Length: > 12 }) erros["Unidade"] = t.ErroUnidade;
        if (erros.Count > 0) return (null, erros);
        var q = Math.Round(qtd!.Value, 2);
        var v = Math.Round(valor!.Value, 2);
        return (new ItemOrcamento(0, nome!, q, un, v, Math.Round(q * v, 2)), erros);
    }

    /// <summary>"12 barras × R$ 180,00" ou "R$ 4.500,00" (uma só, sem unidade).</summary>
    public static string ItemEmPalavras(ItemOrcamento i)
    {
        if (i.Quantidade == 1 && i.Unidade is null) return Numeros.Reais(i.ValorUnitario);
        var quantos = Numeros.UmaCasa(i.Quantidade) + (i.Unidade is { } u ? " " + u : "");
        return $"{quantos} × {Numeros.Reais(i.ValorUnitario)}";
    }

    /// <summary>O nome da obra: o que o produtor escreveu ou, sem nome, o do tipo.</summary>
    public static string NomeOuTipo(string? nome, TipoMelhoria tipo) => nome?.Trim() is { Length: > 0 } n ? n : tipo.Nome();

    /// <summary>
    /// O nome da limpeza sem nome escrito: "Limpeza: Represa do Brejo" (os dois pontos evitam errar o "da" e o "do" de
    /// "açude" e "barragem"), cortado em 60 letras como pede o banco.
    /// </summary>
    public static string NomeDaLimpeza(string represa)
    {
        var nome = $"Limpeza: {represa.Trim()}";
        return nome.Length <= 60 ? nome : nome[..60].TrimEnd();
    }

    /// <summary>
    /// Os modelos de peça para o editor (o JavaScript não repete a regra): o valor gravado, o nome, a forma e as medidas
    /// de partida. A peça principal do tipo da obra vem primeiro.
    /// </summary>
    public static string ModelosParaOEditor(TipoMelhoria tipo)
    {
        var principal = tipo.PecaPrincipal();
        var modelos = Enum.GetValues<ModeloPeca>().OrderBy(m => m == principal ? 0 : 1).ThenBy(m => m);
        var texto = new StringBuilder("[");
        foreach (var m in modelos)
        {
            var p = m.Padrao();
            if (texto.Length > 1) texto.Append(',');
            texto.Append(JsonSerializer.Serialize(new
            {
                valor = m.Banco(),
                nome = m.Nome(),
                forma = m.Forma().Banco(),
                largura = p.LarguraM,
                comprimento = p.ComprimentoM,
                altura = p.AlturaM,
            }));
        }
        return texto.Append(']').ToString();
    }
}
