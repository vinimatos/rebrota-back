using System.Globalization;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Quanto pesa um ponto de atenção da planta: baixa (detalhe), média (confira) ou alta (não use sem corrigir).</summary>
public enum GravidadePlanta { Baixa, Media, Alta }

/// <summary>Uma cadeia de cotas conferida: a soma dos valores contra o total escrito (sem total, sempre confere).</summary>
public sealed record CadeiaConferida(string Posicao, string Descricao, double SomaM, double TotalDeclaradoM, bool Confere);

/// <summary>Um recinto com área escrita: a área do polígono contra a da planta (até 3% de diferença, confere).</summary>
public sealed record AreaConferida(string RecintoId, string Nome, double DeclaradaM2, double CalculadaM2, double DiferencaPercentual, bool Confere);

/// <summary>O que o produtor precisa olhar antes de usar a leitura: o item, a frase e o peso.</summary>
public sealed record AtencaoDaPlanta(string Elemento, string Texto, GravidadePlanta Gravidade, bool DaLeitura);

/// <summary>A conferência feita no servidor (não se confia na conta do modelo): cotas, áreas, porteiras e tamanho.</summary>
public sealed record ResultadoDaConferencia(IReadOnlyList<CadeiaConferida> Cadeias, IReadOnlyList<AreaConferida> Areas,
    IReadOnlyList<string> PorteirasForaDaCerca, bool TamanhoConfere, double LarguraDesenhoM, double ProfundidadeDesenhoM,
    IReadOnlyList<AtencaoDaPlanta> Pontos)
{
    /// <summary>Alguma coisa grave (ou nenhum curral): a tela pede para conferir antes do 3D.</summary>
    public bool TemGrave => Pontos.Any(p => p.Gravidade == GravidadePlanta.Alta);
}

/// <summary>
/// Confere a leitura da planta com as contas refeitas aqui: a soma de cada cadeia de cotas contra o total escrito, a área
/// de cada recinto pelo polígono (fórmula do laço) contra a escrita, se cada porteira está sobre uma cerca e se o tamanho
/// da obra bate com o desenho. A planta não é "corrigida": cada diferença vira um ponto de atenção, junto com as dúvidas
/// que o próprio modelo registrou.
/// </summary>
public static class ConferenciaDaPlanta
{
    /// <summary>Até quanto a soma pode diferir do total (arredondamento das cotas).</summary>
    public const double FolgaCotaM = 0.01;

    /// <summary>Até quanto (em %) a área do desenho pode diferir da escrita.</summary>
    public const double FolgaAreaPercentual = 3;

    /// <summary>A que distância (m) de uma cerca a porteira ainda conta como "em cima" dela.</summary>
    public const double FolgaPorteiraM = 0.30;

    /// <summary>Quanto (m) o tamanho escrito pode diferir do desenho.</summary>
    public const double FolgaTamanhoM = 0.30;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static ResultadoDaConferencia Conferir(LeituraDaPlanta leitura, FrasesPlanta t)
    {
        var pontos = new List<AtencaoDaPlanta>();

        var cadeias = leitura.CadeiasCotas.Select(c =>
        {
            var soma = Math.Round(c.ValoresM.Sum(), 2);
            var confere = c.TotalDeclaradoM <= 0 || Math.Abs(soma - c.TotalDeclaradoM) <= FolgaCotaM;
            if (!confere)
                pontos.Add(new(Onde(c.Posicao, t), Frases.Preencher(t.CadeiaNaoBate, ("onde", Onde(c.Posicao, t)), ("soma", Metros(soma)),
                    ("total", Metros(c.TotalDeclaradoM))), Math.Abs(soma - c.TotalDeclaradoM) <= 0.10 ? GravidadePlanta.Baixa : GravidadePlanta.Media, false));
            return new CadeiaConferida(c.Posicao, c.Descricao, soma, c.TotalDeclaradoM, confere);
        }).ToList();

        var areas = new List<AreaConferida>();
        foreach (var r in leitura.Recintos.Where(r => r.AreaDeclaradaM2 > 0 && r.Poligono.Count >= 3))
        {
            var calculada = Math.Round(Area(r.Poligono), 2);
            var diferenca = Math.Round((calculada - r.AreaDeclaradaM2) / r.AreaDeclaradaM2 * 100, 1);
            var confere = Math.Abs(diferenca) <= FolgaAreaPercentual;
            areas.Add(new(r.Id, NomeDoRecinto(r.Nome), r.AreaDeclaradaM2, calculada, diferenca, confere));
            if (!confere)
                pontos.Add(new(r.Id, Frases.Preencher(t.AreaNaoBate, ("nome", NomeDoRecinto(r.Nome)), ("declarada", AreaM2(r.AreaDeclaradaM2)),
                    ("calculada", AreaM2(calculada)), ("n", Math.Abs(diferenca).ToString("0.#", PtBr)), ("maisMenos", diferenca > 0 ? t.AMais : t.AMenos)),
                    Math.Abs(diferenca) > 10 ? GravidadePlanta.Alta : GravidadePlanta.Media, false));
        }

        // Porteira: a dobradiça e a ponta sobre a mesma cerca (ou sobre a borda de um recinto, quando a cerca não veio)
        var trechos = leitura.Cercas.Select(c => c).ToList();
        var bordas = leitura.Recintos.SelectMany(r => Lados(r.Poligono)).ToList();
        var fora = new List<string>();
        foreach (var p in leitura.Porteiras)
        {
            var naCerca = trechos.Any(c => Distancia(p.Dobradica, c) <= FolgaPorteiraM && Distancia(p.Extremidade, c) <= FolgaPorteiraM)
                || bordas.Any(b => DistanciaAoSegmento(p.Dobradica, b.A, b.B) <= FolgaPorteiraM && DistanciaAoSegmento(p.Extremidade, b.A, b.B) <= FolgaPorteiraM);
            if (naCerca) continue;
            fora.Add(p.Id);
            pontos.Add(new(p.Id, Frases.Preencher(t.PorteiraForaDaCerca, ("onde", OndeDaPorteira(p, leitura, t))), GravidadePlanta.Media, false));
        }

        // O tamanho da obra: o retângulo dos recintos contra o escrito
        var todos = leitura.Recintos.SelectMany(r => r.Poligono).ToList();
        double largura = 0, profundidade = 0;
        var tamanhoConfere = true;
        if (todos.Count > 0)
        {
            largura = Math.Round(todos.Max(p => p.X) - todos.Min(p => p.X), 2);
            profundidade = Math.Round(todos.Max(p => p.Y) - todos.Min(p => p.Y), 2);
            tamanhoConfere = Math.Abs(largura - leitura.Envolvente.LarguraM) <= FolgaTamanhoM
                && Math.Abs(profundidade - leitura.Envolvente.ProfundidadeM) <= FolgaTamanhoM;
            if (!tamanhoConfere)
                pontos.Add(new("envolvente", Frases.Preencher(t.TamanhoNaoBate,
                    ("escrito", $"{Metros(leitura.Envolvente.LarguraM)} × {Metros(leitura.Envolvente.ProfundidadeM)}"),
                    ("desenho", $"{Metros(largura)} × {Metros(profundidade)}")), GravidadePlanta.Media, false));
        }

        if (!leitura.Recintos.Any(r => r.Tipo is "curral" or "remanga" or "curral_acesso"))
            pontos.Insert(0, new("recintos", t.SemCurral, GravidadePlanta.Alta, false));

        // As dúvidas do próprio modelo, com o peso que ele deu
        pontos.AddRange(leitura.Incertezas.Select(i => new AtencaoDaPlanta(i.Elemento, i.Descricao, i.Gravidade switch
        {
            "alta" => GravidadePlanta.Alta,
            "media" => GravidadePlanta.Media,
            _ => GravidadePlanta.Baixa,
        }, true)));

        return new(cadeias, areas, fora, tamanhoConfere, largura, profundidade,
            [.. pontos.OrderByDescending(p => p.Gravidade).ThenBy(p => p.DaLeitura)]);
    }

    /// <summary>A área do polígono pela fórmula do laço (shoelace), em m².</summary>
    public static double Area(IReadOnlyList<PontoDaPlanta> poligono)
    {
        double soma = 0;
        for (var i = 0; i < poligono.Count; i++)
        {
            var a = poligono[i];
            var b = poligono[(i + 1) % poligono.Count];
            soma += a.X * b.Y - b.X * a.Y;
        }
        return Math.Abs(soma) / 2;
    }

    /// <summary>"CURRAL DE ACESSO" vira "Curral de acesso"; nome com minúscula fica como está.</summary>
    public static string NomeDoRecinto(string nome)
    {
        var limpo = string.Join(' ', nome.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (limpo.Length == 0 || limpo.Any(char.IsLower)) return limpo;
        var minusculo = limpo.ToLower(PtBr);
        return char.ToUpper(minusculo[0], PtBr) + minusculo[1..];
    }

    /// <summary>A distância do ponto ao trecho de cerca (reto ou arco), em metros.</summary>
    public static double Distancia(PontoDaPlanta p, CercaDaPlanta c)
    {
        if (c.RaioM <= 0) return DistanciaAoSegmento(p, c.Inicio, c.Fim);
        // Arco de Inicio a Fim no sentido do relógio (y para baixo: o ângulo cresce)
        var a0 = Angulo(c.Centro, c.Inicio);
        var a1 = Angulo(c.Centro, c.Fim);
        var ap = Angulo(c.Centro, p);
        var varre = Normal(a1 - a0);
        var ate = Normal(ap - a0);
        if (ate <= varre) return Math.Abs(Math.Sqrt(Quadrado(p.X - c.Centro.X) + Quadrado(p.Y - c.Centro.Y)) - c.RaioM);
        return Math.Min(Dist(p, c.Inicio), Dist(p, c.Fim));
    }

    public static double DistanciaAoSegmento(PontoDaPlanta p, PontoDaPlanta a, PontoDaPlanta b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var l2 = dx * dx + dy * dy;
        if (l2 <= 1e-9) return Dist(p, a);
        var t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2, 0, 1);
        return Dist(p, new(a.X + t * dx, a.Y + t * dy));
    }

    private static IEnumerable<(PontoDaPlanta A, PontoDaPlanta B)> Lados(IReadOnlyList<PontoDaPlanta> poligono)
    {
        for (var i = 0; i < poligono.Count; i++) yield return (poligono[i], poligono[(i + 1) % poligono.Count]);
    }

    private static double Angulo(PontoDaPlanta centro, PontoDaPlanta p) => Math.Atan2(p.Y - centro.Y, p.X - centro.X);
    private static double Normal(double a) => ((a % (2 * Math.PI)) + 2 * Math.PI) % (2 * Math.PI);
    private static double Quadrado(double v) => v * v;
    private static double Dist(PontoDaPlanta a, PontoDaPlanta b) => Math.Sqrt(Quadrado(a.X - b.X) + Quadrado(a.Y - b.Y));

    private static string Metros(double valor) => Numeros.Metros((decimal)Math.Round(valor, 2));
    private static string AreaM2(double valor) => $"{valor.ToString("#,##0.##", PtBr)} m²";

    private static string Onde(string posicao, FrasesPlanta t) => posicao switch
    {
        "topo" => t.OndeTopo,
        "base" => t.OndeBase,
        "esquerda" => t.OndeEsquerda,
        "direita" => t.OndeDireita,
        _ => t.OndeMeio,
    };

    private static string OndeDaPorteira(PorteiraDaPlanta p, LeituraDaPlanta leitura, FrasesPlanta t)
    {
        var nomes = p.ConectaRecintos.Select(id => leitura.Recintos.FirstOrDefault(r => r.Id == id)?.Nome).OfType<string>().Select(NomeDoRecinto).ToList();
        return nomes.Count switch
        {
            0 => t.PorteiraSemLugar,
            1 => Frases.Preencher(t.PorteiraDe, ("nome", nomes[0])),
            _ => Frases.Preencher(t.PorteiraEntre, ("a", nomes[0]), ("b", nomes[1])),
        };
    }
}
