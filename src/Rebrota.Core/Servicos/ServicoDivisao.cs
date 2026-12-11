using System.Globalization;
using System.Text;
using System.Text.Json;
using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Regras da divisão de área pelo produtor, sem banco: ler a linha marcada no mapa, decidir se o corte
/// feito pelo PostGIS serve (duas partes, nenhuma menor que o mínimo), validar os nomes e quem pode dividir.
/// O corte em si e as travas finais (dentro da fazenda, sem sobreposição) ficam no banco.
/// </summary>
public sealed class ServicoDivisao(Frases frases, ConfiguracaoDivisao configuracao)
{
    /// <summary>Mais pontos que isso não é uma cerca, é engano (ou abuso). O traço que segue o dedo é simplificado no celular.</summary>
    public const int MaximoDePontos = 150;
    /// <summary>Pontos mais perto que isso do anterior são o mesmo ponto (toque repetido, dedo tremendo).</summary>
    internal const double DistanciaMinimaMetros = 1;
    public const int TamanhoMaximoNome = 60;
    /// <summary>
    /// As pontas da linha são prolongadas um pouco (como no KML do técnico), para o toque perto da cerca da
    /// área, mas ainda do lado de dentro, cortar mesmo assim.
    /// </summary>
    internal const double ProlongamentoMetros = 25;

    /// <summary>
    /// Dois pastos a até esta distância contam como vizinhos ao tirar a cerca: a divisa traçada à mão em dois
    /// desenhos do KML quase nunca encosta certinho. A fresta entre eles entra no pasto junto.
    /// </summary>
    public const double FolgaJuncaoMetros = 15;

    /// <summary>
    /// Divisa mais curta que isto não aparece como cerca para tocar no mapa: são pastos que só se tocam na ponta
    /// (e que não dão um pasto só ao juntar).
    /// </summary>
    public const double CercaMinimaMetros = 10;

    private FrasesDivisao Textos => frases.Divisao;

    public ConfiguracaoDivisao Configuracao => configuracao;

    /// <summary>Quem divide: o dono da fazenda e o suporte (que grava em nome do dono). O administrador comum só olha.</summary>
    public static bool PodeDividir(Guid donoDaFazenda, Guid usuarioId, bool suporte) => suporte || donoDaFazenda == usuarioId;

    /// <summary>
    /// A linha como o mapa.js grava no campo escondido: <c>[[lon, lat], ...]</c>. Nula se não for uma linha
    /// com 2 a <see cref="MaximoDePontos"/> pontos válidos. Ponto a menos de <see cref="DistanciaMinimaMetros"/> do
    /// anterior é descartado: é toque repetido, não um canto da cerca.
    /// </summary>
    public static IReadOnlyList<PontoDaLinha>? LerLinha(string? json) => LerPontos(json, minimo: 2);

    /// <summary>A cerca começada e não terminada (o rascunho): como <see cref="LerLinha"/>, mas aceita um ponto só.</summary>
    public static IReadOnlyList<PontoDaLinha>? LerRascunho(string? json) => LerPontos(json, minimo: 1);

    private static List<PontoDaLinha>? LerPontos(string? json, int minimo)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 20_000) return null;
        try
        {
            using var documento = JsonDocument.Parse(json);
            if (documento.RootElement.ValueKind != JsonValueKind.Array) return null;
            var pontos = new List<PontoDaLinha>();
            foreach (var item in documento.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() != 2) return null;
                if (!item[0].TryGetDouble(out var lon) || !item[1].TryGetDouble(out var lat)) return null;
                if (!double.IsFinite(lon) || !double.IsFinite(lat) || lon is < -180 or > 180 || lat is < -90 or > 90) return null;
                var ponto = new PontoDaLinha(Math.Round(lon, 7), Math.Round(lat, 7));
                if (pontos.Count > 0 && Metros(pontos[^1], ponto) < DistanciaMinimaMetros) continue;
                pontos.Add(ponto);
            }
            return pontos.Count >= minimo && pontos.Count <= MaximoDePontos ? pontos : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A linha de volta para o campo escondido (a tela mostra de novo os pontos marcados).</summary>
    public static string LinhaParaCampo(IReadOnlyList<PontoDaLinha> linha) =>
        JsonSerializer.Serialize(linha.Select(p => new[] { p.Lon, p.Lat }));

    /// <summary>
    /// A linha em WKT, com as duas pontas prolongadas <see cref="ProlongamentoMetros"/>. A direção do prolongamento
    /// vem do primeiro ponto a pelo menos <see cref="ReferenciaMetros"/> da ponta: pontos amontoados na ponta não
    /// viram a direção para o lado errado.
    /// </summary>
    public static string WktProlongado(IReadOnlyList<PontoDaLinha> linha)
    {
        var pontos = linha.ToList();
        var inicio = Estender(pontos[0], Referencia(pontos, 0, +1));
        var fim = Estender(pontos[^1], Referencia(pontos, pontos.Count - 1, -1));
        pontos[0] = inicio;
        pontos[^1] = fim;
        var texto = new StringBuilder("LINESTRING(");
        for (var i = 0; i < pontos.Count; i++)
        {
            if (i > 0) texto.Append(',');
            texto.Append(pontos[i].Lon.ToString("R", CultureInfo.InvariantCulture)).Append(' ')
                .Append(pontos[i].Lat.ToString("R", CultureInfo.InvariantCulture));
        }
        return texto.Append(')').ToString();
    }

    internal const double ReferenciaMetros = 10;

    // O ponto que dá a direção da ponta: o primeiro, andando para dentro da linha, a ReferenciaMetros ou mais dela
    private static PontoDaLinha Referencia(List<PontoDaLinha> pontos, int ponta, int passo)
    {
        for (var i = ponta + passo; i >= 0 && i < pontos.Count; i += passo)
            if (Metros(pontos[ponta], pontos[i]) >= ReferenciaMetros) return pontos[i];
        return pontos[ponta + passo];
    }

    /// <summary>Distância aproximada em metros (plano local; serve para pontos de uma mesma fazenda).</summary>
    internal static double Metros(PontoDaLinha a, PontoDaLinha b)
    {
        const double metrosPorGrau = 111_320;
        var cosLat = Math.Cos((a.Lat + b.Lat) / 2 * Math.PI / 180);
        var dx = (a.Lon - b.Lon) * cosLat * metrosPorGrau;
        var dy = (a.Lat - b.Lat) * metrosPorGrau;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    // Prolonga a ponta "a" no sentido de "b" para "a", em metros convertidos para graus naquela latitude
    private static PontoDaLinha Estender(PontoDaLinha a, PontoDaLinha b)
    {
        const double metrosPorGrau = 111_320;
        var cosLat = Math.Max(0.01, Math.Cos(a.Lat * Math.PI / 180));
        var dx = (a.Lon - b.Lon) * cosLat * metrosPorGrau;
        var dy = (a.Lat - b.Lat) * metrosPorGrau;
        var n = Math.Sqrt(dx * dx + dy * dy);
        if (n == 0) return a;
        return new PontoDaLinha(a.Lon + dx / n * ProlongamentoMetros / (cosLat * metrosPorGrau),
            a.Lat + dy / n * ProlongamentoMetros / metrosPorGrau);
    }

    /// <summary>Decide se o corte serve. <paramref name="tarefas"/>: a área de cada parte que o PostGIS devolveu.</summary>
    public ResultadoCorte Avaliar(IReadOnlyList<decimal> tarefas) => tarefas.Count switch
    {
        <= 1 => ResultadoCorte.NaoAtravessou,
        > 2 => ResultadoCorte.MaisDeDuasPartes,
        _ when tarefas.Any(t => t < configuracao.TarefasMinimas) => ResultadoCorte.PartePequena,
        _ => ResultadoCorte.Ok,
    };

    /// <summary>A frase do problema para o produtor (nula quando o corte serve).</summary>
    public string? Mensagem(ResultadoCorte resultado, IReadOnlyList<decimal> tarefas) => resultado switch
    {
        ResultadoCorte.Ok => null,
        ResultadoCorte.LinhaInvalida => Textos.LinhaInvalida,
        ResultadoCorte.LinhaCruzada => Textos.LinhaCruzada,
        ResultadoCorte.SobreACerca => Textos.SobreACerca,
        ResultadoCorte.NaoAtravessou => Textos.NaoAtravessou,
        ResultadoCorte.MaisDeDuasPartes => Textos.MaisDeDuasPartes,
        _ => Preencher(Textos.PartePequena, ("tarefas", Tarefas.Formatar(tarefas.Count == 0 ? 0 : tarefas.Min())),
            ("minimo", Tarefas.Formatar(configuracao.TarefasMinimas))),
    };

    /// <summary>
    /// Nome de cada parte: obrigatório, de 2 a <see cref="TamanhoMaximoNome"/> letras, diferente entre as duas e de
    /// qualquer área da fazenda (também das desativadas e dos nomes da importação, que o banco não deixa repetir).
    /// Devolve o erro por campo ("NomeA", "NomeB").
    /// </summary>
    public static Dictionary<string, string> ValidarNomes(string? nomeA, string? nomeB, IEnumerable<string> nomesEmUso)
    {
        var usados = new HashSet<string>(nomesEmUso.Select(n => n.Trim()), StringComparer.OrdinalIgnoreCase);
        var erros = new Dictionary<string, string>();
        void Conferir(string campo, string? nome)
        {
            if (ValidarNome(nome, usados, "Dê um nome a esta parte, ex.: Manga dos bezerros.") is { } erro) erros[campo] = erro;
        }
        Conferir("NomeA", nomeA);
        Conferir("NomeB", nomeB);
        if (!erros.ContainsKey("NomeA") && !erros.ContainsKey("NomeB")
            && string.Equals(nomeA!.Trim(), nomeB!.Trim(), StringComparison.OrdinalIgnoreCase))
            erros["NomeB"] = "As duas partes precisam de nomes diferentes.";
        return erros;
    }

    /// <summary>
    /// Um nome de área: obrigatório, de 2 a <see cref="TamanhoMaximoNome"/> letras e livre na fazenda
    /// (<paramref name="usados"/> sem diferença de maiúsculas). Devolve o erro, ou nulo.
    /// </summary>
    public static string? ValidarNome(string? nome, IReadOnlySet<string> usados, string vazio = "Dê um nome a este pasto, ex.: Manga dos bezerros.")
    {
        var limpo = nome?.Trim() ?? "";
        if (limpo.Length < 2) return vazio;
        if (limpo.Length > TamanhoMaximoNome) return $"Use um nome mais curto (até {TamanhoMaximoNome} letras).";
        if (usados.Contains(limpo)) return $"Já existe uma área chamada \"{limpo}\" nesta fazenda. Escolha outro nome.";
        return null;
    }

    /// <summary>
    /// Nomes sugeridos para as duas partes: o nome da área sem o número do fim, com os dois próximos números livres
    /// ("Área aberta 1" vira "Área aberta 2" e "Área aberta 3", não "Área aberta 1 1"). O produtor troca na conferência
    /// ou depois, em "Nomes dos pastos".
    /// </summary>
    public static (string A, string B) SugerirNomes(string nomeDaArea, IEnumerable<string> nomesEmUso)
    {
        var usados = new HashSet<string>(nomesEmUso.Select(n => n.Trim()), StringComparer.OrdinalIgnoreCase);
        var basico = System.Text.RegularExpressions.Regex.Replace(nomeDaArea.Trim(), @"[\s\d]+$", "");
        if (basico.Length < 2 || basico.Length > TamanhoMaximoNome - 4) basico = "Pasto";
        var livres = new List<string>();
        for (var n = 1; livres.Count < 2; n++)
        {
            var nome = $"{basico} {n}";
            if (!usados.Contains(nome)) livres.Add(nome);
        }
        return (livres[0], livres[1]);
    }

    /// <summary>Cada lote que está na área precisa ir para a parte 1 ou 2. Devolve os lotes sem escolha.</summary>
    public static IReadOnlyList<Guid> LotesSemParte(IEnumerable<Guid> lotesNaArea, IReadOnlyDictionary<Guid, int> parteDoLote) =>
        [.. lotesNaArea.Where(id => parteDoLote.GetValueOrDefault(id) is not (1 or 2))];

    /// <summary>A frase do cartão da parte nova, enquanto ela não tem foto do satélite.</summary>
    public string FraseAguardando(ParteAguardando parte, DateOnly hoje) => parte.Aprovada
        ? Textos.AguardandoFoto
        : Preencher(Textos.AguardandoConferencia, ("data", Datas.PorExtenso(parte.Data, hoje)));

    /// <summary>A frase do problema ao tirar a cerca (nula quando dá para juntar).</summary>
    public string? Mensagem(PreviaJuncao previa) => previa.Resultado switch
    {
        ResultadoJuncao.Ok => null,
        ResultadoJuncao.MesmaArea => Textos.JuntarMesmaArea,
        ResultadoJuncao.NaoEncostam => Textos.JuntarNaoEncostam,
        ResultadoJuncao.TiposDiferentes => Preencher(Textos.JuntarTiposDiferentes, ("a", previa.TipoA ?? ""), ("b", previa.TipoB ?? "")),
        ResultadoJuncao.ReservaDiferente => Textos.JuntarReservaDiferente,
        _ => Textos.JuntarIndisponivel,
    };

    /// <summary>
    /// Nome sugerido para o pasto junto: o da área original, quando a cerca que sai é de uma divisão; senão, o do
    /// maior dos dois.
    /// </summary>
    public static string SugerirNomeJunto(PreviaJuncao previa, string nomeMaior) => previa.NomeOriginal ?? nomeMaior;

    /// <summary>"Última situação de Área aberta, a área inteira:" (vai embaixo do título "Antes da divisão").</summary>
    public string FraseAntes(ParteAguardando parte) => Preencher(Textos.Antes, ("area", parte.OriginalNome));

    public string Selo => Textos.Selo;

    public string Convite => Textos.Convite;

    /// <summary>O evento da linha do tempo: "Área aberta dividida em Manga 1 e Manga 2".</summary>
    public string Evento(DivisaoArea divisao) =>
        Preencher(frases.LinhaDoTempo.AreaDividida, ("area", divisao.OriginalNome), ("a", divisao.NomeA), ("b", divisao.NomeB));
}
