namespace Rebrota.Core.Servicos;

/// <summary>
/// Legenda da cobertura e uso da terra do MapBiomas (coleções 9 a 11): a cor oficial de cada código e quais são
/// vegetação nativa (formações florestais e não florestais naturais). Os nomes estão no arquivo de frases
/// (<c>consultaCar.coberturaClasses</c>).
/// </summary>
public static class LegendaMapBiomas
{
    private static readonly Dictionary<int, string> Cores = new()
    {
        [3] = "#1f8d49", [4] = "#7dc975", [5] = "#04381d", [6] = "#007785", [7] = "#228c70", [49] = "#02d659",
        [11] = "#519799", [12] = "#d6bc74", [77] = "#86b074", [84] = "#81dbbf", [32] = "#fc8114", [29] = "#ad5100",
        [50] = "#ffaa5f", [13] = "#d89f5c", [15] = "#edde8e", [39] = "#f5b3c8", [20] = "#db7093", [40] = "#c71585",
        [62] = "#ff69b4", [41] = "#f54ca9", [46] = "#d68fe2", [47] = "#9932cc", [35] = "#9065d0", [48] = "#e6ccff",
        [9] = "#7a5900", [21] = "#ffefc3", [23] = "#ffa07a", [24] = "#d4271e", [30] = "#9c0027", [75] = "#757272",
        [91] = "#403d3e", [25] = "#db4d4f", [33] = "#2532e4", [31] = "#091077", [27] = "#ffffff",
    };

    /// <summary>
    /// Vegetação nativa: formação florestal (3), savânica (4), mangue (5), floresta alagável (6), savana alagada (7),
    /// restinga arbórea (49), campo alagado (11), formação campestre (12), formação herbáceo-arbustiva (77, coleção 11),
    /// marisma (84), restinga herbácea (50) e outras formações não florestais (13, até a coleção 10).
    /// Apicum e afloramento rochoso são naturais, mas não são vegetação.
    /// </summary>
    private static readonly HashSet<int> Nativas = [3, 4, 5, 6, 7, 49, 11, 12, 77, 84, 50, 13];

    public static string Cor(int codigo) => Cores.TryGetValue(codigo, out var cor) ? cor : "#a8a29e";

    public static bool Nativa(int codigo) => Nativas.Contains(codigo);
}
