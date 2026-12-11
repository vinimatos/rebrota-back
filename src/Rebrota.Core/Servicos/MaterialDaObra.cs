using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Uma linha do material da obra: "Mourão de curral · 78 un".</summary>
public sealed record ItemMaterial(string Descricao, decimal Quantidade, string Unidade);

/// <summary>
/// O material da obra contado do desenho (só a camada "A melhoria"): a cerca do curral vira mourões a cada 2 m e
/// 5 fiadas de tábua, a cerca de arame vira estacas a cada 3 m e rolos de arame, o galpão vira esteios e telhado, e as
/// peças de ponto (balança, tronco, brete, porteira...) contam uma a uma. O lado que dois currais dividem conta uma vez
/// só, e a porteira posta em cima da cerca abre a cerca onde fica. É estimativa: a tela pede para conferir no local.
/// A vista 3D (melhoria-3d.js) desenha com as mesmas regras e as mesmas medidas (<see cref="ParaOEditor"/>).
/// </summary>
public static class MaterialDaObra
{
    /// <summary>Um mourão de curral a cada 2 m.</summary>
    public const double EspacoMourao = 2.0;
    /// <summary>Tábuas (réguas) na cerca do curral.</summary>
    public const int Fiadas = 5;
    /// <summary>Uma estaca da cerca de arame a cada 3 m.</summary>
    public const double EspacoEstaca = 3.0;
    /// <summary>Fios de arame na cerca.</summary>
    public const int Fios = 5;
    /// <summary>Metros de arame no rolo.</summary>
    public const int RoloArame = 500;
    /// <summary>Um esteio do galpão a cada 4 m de parede.</summary>
    public const double EspacoEsteio = 4.0;
    /// <summary>Até onde a porteira (o meio dela) pode ficar da cerca e ainda abrir a cerca.</summary>
    public const double PorteiraNaCerca = 1.0;
    /// <summary>cos 30°: a porteira até 30° fora do rumo da cerca ainda está nela.</summary>
    private const double MesmoRumo = 0.866;
    /// <summary>Folga para dois lados contarem como o mesmo (5 cm).</summary>
    private const double Folga = 0.05;
    /// <summary>Pedaço de cerca menor que isto (sobra de um corte) não conta.</summary>
    private const double PedacoMinimo = 0.1;

    /// <summary>Um trecho reto de cerca, em metros num plano local (x para o leste, y para o norte).</summary>
    public readonly record struct Trecho(double Ax, double Ay, double Bx, double By)
    {
        public double Tamanho => Math.Sqrt((Bx - Ax) * (Bx - Ax) + (By - Ay) * (By - Ay));
    }

    /// <summary>As medidas das regras, para a vista 3D desenhar igual.</summary>
    public static object ParaOEditor() => new
    {
        espacoMourao = EspacoMourao, fiadas = Fiadas, espacoEstaca = EspacoEstaca, fios = Fios, espacoEsteio = EspacoEsteio,
        porteiraNaCerca = PorteiraNaCerca,
    };

    public static IReadOnlyList<ItemMaterial> Calcular(IEnumerable<PecaMelhoria> todas, FrasesMelhorias t)
    {
        var pecas = todas.Where(p => p.Camada == CamadaPeca.Plano).ToList();
        var itens = new List<ItemMaterial>();
        if (pecas.Count == 0) return itens;
        var plano = new Plano(PrimeiroPonto(pecas[0].GeoJson));
        var porteiras = pecas.Where(p => p.Modelo == ModeloPeca.Porteira)
            .Select(p => new Porteira(plano.Ponto(Pontos(p.GeoJson)[0]), (double)(p.ComprimentoM ?? 3m) / 2, (double)(p.Rotacao ?? 0)))
            .ToList();

        // A cerca do curral: os lados de todos os currais, sem repetir o lado dividido, abertos nas porteiras
        var lados = Abrir(SemRepetir(pecas.Where(p => p.Modelo == ModeloPeca.Curral).SelectMany(p => Lados(Anel(plano, p.GeoJson)))), porteiras);
        if (lados.Count > 0)
        {
            itens.Add(new(t.MaterialMourao, Postes(lados, EspacoMourao), t.UnidadePeca));
            itens.Add(new(Frases.Preencher(t.MaterialTabua, ("n", Fiadas)), Math.Ceiling(Math.Round((decimal)lados.Sum(l => l.Tamanho) * Fiadas, 1)), t.UnidadeMetro));
        }

        // A cerca de arame
        var cercas = Abrir(pecas.Where(p => p.Modelo == ModeloPeca.Cerca).SelectMany(p => Trechos(plano.Linha(Pontos(p.GeoJson)))).ToList(), porteiras);
        if (cercas.Count > 0)
        {
            itens.Add(new(t.MaterialEstaca, Postes(cercas, EspacoEstaca), t.UnidadePeca));
            itens.Add(new(Frases.Preencher(t.MaterialArame, ("n", Fios)), Math.Ceiling(Math.Round((decimal)(cercas.Sum(l => l.Tamanho) * Fios / RoloArame), 2)),
                t.UnidadeRolo));
        }

        // O galpão: esteios em volta e o telhado (a área desenhada, medida no banco)
        var galpoes = pecas.Where(p => p.Modelo == ModeloPeca.Galpao).ToList();
        if (galpoes.Count > 0)
        {
            var paredes = galpoes.SelectMany(p => Lados(Anel(plano, p.GeoJson))).ToList();
            itens.Add(new(t.MaterialEsteio, Postes(paredes, EspacoEsteio), t.UnidadePeca));
            itens.Add(new(t.MaterialTelhado, Math.Ceiling(galpoes.Sum(p => p.AreaM2 ?? 0)), t.UnidadeM2));
        }

        // As peças de ponto, iguais juntas: "Balança 1 × 2,6 m · 1 un", "Porteira de 3 m · 2 un"
        foreach (var grupo in pecas.Where(p => p.Modelo.Forma() == FormaPeca.Ponto)
                     .GroupBy(p => (p.Modelo, p.LarguraM, p.ComprimentoM))
                     .OrderBy(g => g.Key.Modelo).ThenBy(g => g.Key.ComprimentoM))
        {
            var (modelo, largura, comprimento) = grupo.Key;
            var nome = modelo == ModeloPeca.Porteira
                ? Frases.Preencher(t.MaterialPorteira, ("metros", Numeros.Metros(Math.Round(comprimento ?? 0, 2))))
                : $"{modelo.Nome()} {ServicoMelhorias.Medida(largura, comprimento)}";
            itens.Add(new(nome, grupo.Count(), t.UnidadePeca));
        }
        return itens;
    }

    /// <summary>
    /// Os lados sem repetição: o lado (ou o pedaço dele) que já veio de outro curral, em cima da mesma linha, sai.
    /// </summary>
    public static List<Trecho> SemRepetir(IEnumerable<Trecho> lados)
    {
        var ficam = new List<Trecho>();
        foreach (var lado in lados)
        {
            var tamanho = lado.Tamanho;
            if (tamanho < PedacoMinimo) continue;
            var (ux, uy) = ((lado.Bx - lado.Ax) / tamanho, (lado.By - lado.Ay) / tamanho);
            var cobertos = new List<(double De, double Ate)>();
            foreach (var outro in ficam)
            {
                // O outro está na mesma linha: os dois pontos dele a menos de 5 cm da reta deste lado
                double Afasta(double x, double y) => Math.Abs(ux * (y - lado.Ay) - uy * (x - lado.Ax));
                if (Afasta(outro.Ax, outro.Ay) > Folga || Afasta(outro.Bx, outro.By) > Folga) continue;
                double Ao(double x, double y) => ux * (x - lado.Ax) + uy * (y - lado.Ay);
                var (a, b) = (Ao(outro.Ax, outro.Ay), Ao(outro.Bx, outro.By));
                cobertos.Add((Math.Min(a, b) - Folga, Math.Max(a, b) + Folga));
            }
            ficam.AddRange(Sobras(lado, ux, uy, tamanho, cobertos));
        }
        return ficam;
    }

    /// <summary>A porteira posta no mapa: o meio, a metade do vão e o giro (0° = o vão no rumo norte-sul).</summary>
    public readonly record struct Porteira((double X, double Y) Centro, double Metade, double Giro);

    /// <summary>
    /// A cerca aberta nas porteiras: o vão da porteira (o comprimento dela) sai do trecho em que ela está, quando ela
    /// está em cima da cerca (o meio a até 1 m) e no mesmo rumo (até 30° de diferença).
    /// </summary>
    public static List<Trecho> Abrir(List<Trecho> trechos, IReadOnlyList<Porteira> porteiras)
    {
        if (porteiras.Count == 0) return trechos;
        var ficam = new List<Trecho>();
        foreach (var t in trechos)
        {
            var tamanho = t.Tamanho;
            if (tamanho < PedacoMinimo) continue;
            var (ux, uy) = ((t.Bx - t.Ax) / tamanho, (t.By - t.Ay) / tamanho);
            var vaos = new List<(double De, double Ate)>();
            foreach (var (centro, metade, giro) in porteiras)
            {
                var (gx, gy) = (Math.Sin(giro * Math.PI / 180), Math.Cos(giro * Math.PI / 180));
                if (Math.Abs(gx * ux + gy * uy) < MesmoRumo) continue;
                var ao = ux * (centro.X - t.Ax) + uy * (centro.Y - t.Ay);
                var afasta = Math.Abs(ux * (centro.Y - t.Ay) - uy * (centro.X - t.Ax));
                if (afasta <= PorteiraNaCerca && ao >= -metade && ao <= tamanho + metade) vaos.Add((ao - metade, ao + metade));
            }
            ficam.AddRange(Sobras(t, ux, uy, tamanho, vaos));
        }
        return ficam;
    }

    /// <summary>
    /// Mourões (ou estacas, ou esteios) dos trechos: cada trecho dividido em partes iguais de perto do espaço pedido,
    /// com um em cada ponta; onde dois trechos se encontram (o canto), um só.
    /// </summary>
    public static int Postes(IReadOnlyList<Trecho> trechos, double espaco)
    {
        var postes = new List<(double X, double Y)>();
        foreach (var t in trechos)
        {
            // Arredonda o meio para cima, como o Math.round do 3D
            var partes = Math.Max(1, (int)Math.Round(t.Tamanho / espaco, MidpointRounding.AwayFromZero));
            for (var i = 0; i <= partes; i++)
            {
                var (x, y) = (t.Ax + (t.Bx - t.Ax) * i / partes, t.Ay + (t.By - t.Ay) * i / partes);
                if (!postes.Any(p => Math.Abs(p.X - x) < 0.2 && Math.Abs(p.Y - y) < 0.2)) postes.Add((x, y));
            }
        }
        return postes.Count;
    }

    // O que sobra do trecho tirando os intervalos (em metros desde a ponta A)
    private static IEnumerable<Trecho> Sobras(Trecho t, double ux, double uy, double tamanho, List<(double De, double Ate)> tirar)
    {
        var inicio = 0.0;
        foreach (var (de, ate) in tirar.OrderBy(x => x.De))
        {
            if (ate <= inicio) continue;
            if (de > inicio && Math.Min(de, tamanho) - inicio >= PedacoMinimo)
            {
                var fim = Math.Min(de, tamanho);
                yield return new Trecho(t.Ax + ux * inicio, t.Ay + uy * inicio, t.Ax + ux * fim, t.Ay + uy * fim);
            }
            inicio = Math.Max(inicio, ate);
            if (inicio >= tamanho) yield break;
        }
        if (tamanho - inicio >= PedacoMinimo)
            yield return new Trecho(t.Ax + ux * inicio, t.Ay + uy * inicio, t.Bx, t.By);
    }

    private static IEnumerable<Trecho> Lados(List<(double X, double Y)> anel)
    {
        for (var i = 0; i < anel.Count; i++)
        {
            var (a, b) = (anel[i], anel[(i + 1) % anel.Count]);
            yield return new Trecho(a.X, a.Y, b.X, b.Y);
        }
    }

    private static IEnumerable<Trecho> Trechos(List<(double X, double Y)> linha)
    {
        for (var i = 1; i < linha.Count; i++) yield return new Trecho(linha[i - 1].X, linha[i - 1].Y, linha[i].X, linha[i].Y);
    }

    // O anel do polígono sem o ponto repetido do fim
    private static List<(double X, double Y)> Anel(Plano plano, string geoJson)
    {
        var pontos = plano.Linha(Pontos(geoJson));
        return pontos.Count > 1 && pontos[0] == pontos[^1] ? pontos.Take(pontos.Count - 1).ToList() : pontos;
    }

    private static (double Lon, double Lat) PrimeiroPonto(string geoJson) => Pontos(geoJson)[0];

    // Os pontos da geometria (ponto, linha ou o anel de fora do polígono), em graus
    private static List<(double Lon, double Lat)> Pontos(string geoJson)
    {
        using var doc = JsonDocument.Parse(geoJson);
        var c = doc.RootElement.GetProperty("coordinates");
        var tipo = doc.RootElement.GetProperty("type").GetString();
        var lista = tipo switch
        {
            "Point" => [c],
            "LineString" => c.EnumerateArray().ToList(),
            "Polygon" => c[0].EnumerateArray().ToList(),
            _ => [],
        };
        return lista.Select(p => (p[0].GetDouble(), p[1].GetDouble())).ToList();
    }

    // Graus para metros perto da obra (a peça tem poucos metros; o banco mede de verdade)
    private sealed class Plano((double Lon, double Lat) origem)
    {
        private readonly double porGrauX = 111320 * Math.Cos(origem.Lat * Math.PI / 180);
        private const double PorGrauY = 110574;

        public (double X, double Y) Ponto((double Lon, double Lat) p) => ((p.Lon - origem.Lon) * porGrauX, (p.Lat - origem.Lat) * PorGrauY);

        public List<(double X, double Y)> Linha(IEnumerable<(double Lon, double Lat)> pontos) => pontos.Select(Ponto).ToList();
    }
}
