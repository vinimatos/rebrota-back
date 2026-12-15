using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Transforma a leitura da planta nas peças da obra, no mesmo formato do modelo pronto (metros, meio da obra no zero,
/// x para o leste, y para o norte): o produtor põe no mapa, gira e ajusta como se tivesse desenhado. A planta é lida
/// com o topo para o norte; o giro no mapa acerta o resto.
/// <list type="bullet">
/// <item>Currais, remanga, corredores, embute, seringa larga e área da tropa: curral (a forma da planta, com o nome).</item>
/// <item>Balança, tronco e embarcadouro: a peça de ponto (do equipamento lido, ou do recinto quando não veio).</item>
/// <item>Seringa estreita (brete): peça de ponto do brete.</item>
/// <item>Cobertura: galpão. Operacional, farmácia e outros espaços: área com o nome.</item>
/// <item>Porteiras: peça de ponto no meio do vão, do tamanho do vão; bebedouro e cocho: as peças deles.</item>
/// </list>
/// Escada, pia, tocos e o caminhão ficam só na maquete.
/// </summary>
public static class PlantaEmPecas
{
    /// <summary>Seringa até esta largura (m) é brete: uma peça de ponto.</summary>
    public const double LarguraDeBrete = 1.2;

    public static IReadOnlyList<PecaDoModelo> Pecas(LeituraDaPlanta leitura)
    {
        var pecas = new List<PecaDoModelo>();
        var equipamentos = leitura.Equipamentos;

        bool TemEquipamento(string recinto, string tipo) => equipamentos.Any(e => e.Recinto == recinto && e.Tipo == tipo);

        foreach (var r in leitura.Recintos.Where(r => r.Poligono.Count >= 3))
        {
            var nome = ConferenciaDaPlanta.NomeDoRecinto(r.Nome);
            switch (r.Tipo)
            {
                case "balanca" when TemEquipamento(r.Id, "balanca"):
                case "tronco_coletivo" when TemEquipamento(r.Id, "tronco_contencao"):
                case "embarcadouro" when TemEquipamento(r.Id, "rampa_embarcadouro"):
                    break;
                case "balanca":
                    pecas.Add(PontoDoRecinto(ModeloPeca.Balanca, nome, r.Poligono));
                    break;
                case "tronco_coletivo":
                    pecas.Add(PontoDoRecinto(ModeloPeca.Tronco, nome, r.Poligono));
                    break;
                case "embarcadouro":
                    pecas.Add(PontoDoRecinto(ModeloPeca.Embarcadouro, nome, r.Poligono));
                    break;
                case "seringa" when Retangulo(r.Poligono).Largura <= LarguraDeBrete:
                    pecas.Add(PontoDoRecinto(ModeloPeca.Brete, nome, r.Poligono));
                    break;
                case "operacional" or "farmacia" or "barracao" or "outro":
                    pecas.Add(new(ModeloPeca.Area, nome, Pontos(r.Poligono)));
                    break;
                default:
                    pecas.Add(new(ModeloPeca.Curral, nome, Pontos(r.Poligono)));
                    break;
            }
        }

        // O coberto vira galpão com o nome do modelo: a descrição da planta ("Projeção do barracão 6,0x13,0m") é do projetista
        foreach (var c in leitura.Cobertura.Where(c => c.Poligono.Count >= 3))
            pecas.Add(new(ModeloPeca.Galpao, null, Pontos(c.Poligono)));

        foreach (var p in leitura.Porteiras)
        {
            var meio = new PontoDaPlanta((p.Dobradica.X + p.Extremidade.X) / 2, (p.Dobradica.Y + p.Extremidade.Y) / 2);
            var vao = p.LarguraM > 0 ? p.LarguraM : Math.Sqrt(Math.Pow(p.Extremidade.X - p.Dobradica.X, 2) + Math.Pow(p.Extremidade.Y - p.Dobradica.Y, 2));
            pecas.Add(new(ModeloPeca.Porteira, null, [ParaOMapa(meio)], 0.15m, Decimal(vao),
                Decimal(Giro(p.Extremidade.X - p.Dobradica.X, p.Extremidade.Y - p.Dobradica.Y) % 180)));
        }

        foreach (var e in equipamentos)
        {
            ModeloPeca? modelo = e.Tipo switch
            {
                "bebedouro" => ModeloPeca.Bebedouro,
                "cocho" => ModeloPeca.Cocho,
                "balanca" => ModeloPeca.Balanca,
                "tronco_contencao" => ModeloPeca.Tronco,
                "rampa_embarcadouro" => ModeloPeca.Embarcadouro,
                _ => null,
            };
            if (modelo is null || e.ComprimentoM <= 0) continue;
            // O equipamento tem o comprimento no x com giro 0; a peça, no norte: mais 90°
            pecas.Add(new(modelo.Value, null, [ParaOMapa(e.Posicao)], Decimal(Math.Max(e.LarguraM, 0.1)), Decimal(e.ComprimentoM),
                Decimal(Normal(e.RotacaoGraus + 90))));
        }

        if (pecas.Count == 0) return pecas;

        // O meio da obra no zero
        var todos = pecas.SelectMany(p => p.Pontos).ToList();
        var (cx, cy) = ((todos.Min(p => p.X) + todos.Max(p => p.X)) / 2, (todos.Min(p => p.Y) + todos.Max(p => p.Y)) / 2);
        return [.. pecas.Select(p => p with { Pontos = [.. p.Pontos.Select(q => (Math.Round(q.X - cx, 2), Math.Round(q.Y - cy, 2)))] })];
    }

    /// <summary>A planta como um modelo pronto para o editor: o mesmo formato de <see cref="ModelosProntos.ParaOEditor"/>.</summary>
    public static object ParaOEditor(LeituraDaPlanta leitura, string nome, string detalhe) => new
    {
        valor = "planta",
        nome,
        detalhe,
        pecas = Pecas(leitura).Select(p => new
        {
            modelo = p.Modelo.Banco(),
            rotulo = p.Rotulo,
            pontos = p.Pontos.Select(q => new[] { q.X, q.Y }),
            largura = p.Largura,
            comprimento = p.Comprimento,
            rotacao = p.Rotacao,
        }),
    };

    public static string ParaOEditorJson(LeituraDaPlanta leitura, string nome, string detalhe) =>
        JsonSerializer.Serialize(ParaOEditor(leitura, nome, detalhe));

    /// <summary>
    /// O menor retângulo em volta do polígono (procurado na direção de cada lado): o meio, o lado maior (comprimento), o
    /// menor (largura) e o giro do comprimento, no sentido do relógio a partir do topo da planta.
    /// </summary>
    public static (PontoDaPlanta Meio, double Comprimento, double Largura, double Giro) Retangulo(IReadOnlyList<PontoDaPlanta> poligono)
    {
        var melhor = (Meio: poligono[0], Comprimento: 0.0, Largura: 0.0, Giro: 0.0, Area: double.MaxValue);
        for (var i = 0; i < poligono.Count; i++)
        {
            var a = poligono[i];
            var b = poligono[(i + 1) % poligono.Count];
            var tam = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
            if (tam < 1e-6) continue;
            var (ux, uy) = ((b.X - a.X) / tam, (b.Y - a.Y) / tam);
            double min1 = double.MaxValue, max1 = double.MinValue, min2 = double.MaxValue, max2 = double.MinValue;
            foreach (var p in poligono)
            {
                var s = p.X * ux + p.Y * uy;
                var t = -p.X * uy + p.Y * ux;
                min1 = Math.Min(min1, s); max1 = Math.Max(max1, s);
                min2 = Math.Min(min2, t); max2 = Math.Max(max2, t);
            }
            var (l1, l2) = (max1 - min1, max2 - min2);
            if (l1 * l2 >= melhor.Area - 1e-9) continue;
            var (s0, t0) = ((min1 + max1) / 2, (min2 + max2) / 2);
            var meio = new PontoDaPlanta(s0 * ux - t0 * uy, s0 * uy + t0 * ux);
            melhor = l1 >= l2
                ? (meio, l1, l2, Giro(ux, uy), l1 * l2)
                : (meio, l2, l1, Giro(-uy, ux), l1 * l2);
        }
        return (melhor.Meio, melhor.Comprimento, melhor.Largura, melhor.Giro);
    }

    private static PecaDoModelo PontoDoRecinto(ModeloPeca modelo, string nome, IReadOnlyList<PontoDaPlanta> poligono)
    {
        var r = Retangulo(poligono);
        return new(modelo, nome, [ParaOMapa(r.Meio)], Decimal(r.Largura), Decimal(r.Comprimento), Decimal(r.Giro % 180));
    }

    /// <summary>A direção (dx, dy) da planta (y para baixo) em graus no sentido do relógio a partir do norte (o topo).</summary>
    public static double Giro(double dx, double dy) => Normal(Math.Atan2(dx, -dy) * 180 / Math.PI);

    private static double Normal(double graus) => Math.Round(((graus % 360) + 360) % 360, 1) % 360;

    private static (double X, double Y) ParaOMapa(PontoDaPlanta p) => (p.X, -p.Y);

    private static IReadOnlyList<(double X, double Y)> Pontos(IReadOnlyList<PontoDaPlanta> poligono) => [.. poligono.Select(ParaOMapa)];

    private static decimal Decimal(double valor) => Math.Round((decimal)valor, 2);
}
