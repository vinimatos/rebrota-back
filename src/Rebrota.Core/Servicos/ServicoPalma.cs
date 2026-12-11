using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Uma referência de consumo de palma pronta para a tela: o texto e o valor para o botão "Usar".</summary>
public sealed record SugestaoPalma(decimal Kg, string Texto, string Usar);

/// <summary>
/// Palma no trato, sem banco e sem tela: as referências públicas de consumo (do arquivo de frases, editáveis) e o aviso
/// de que a palma não pode ser a única comida. A palma tem pouca fibra: sem pasto nem outra comida com fibra, dá
/// diarreia e o gado perde peso (Sudene/IPA 2021; Embrapa Semiárido 2016).
/// </summary>
public sealed class ServicoPalma(Frases frases)
{
    private FrasesPalma Textos => frases.Palma;

    /// <summary>Comida de volume com fibra que o produtor lança no trato. "Outro" pode ser bagaço ou restolho: não gera aviso.</summary>
    private static readonly HashSet<TipoSuplemento> ComFibra = [TipoSuplemento.Silagem, TipoSuplemento.Feno, TipoSuplemento.Capineira, TipoSuplemento.Outro];

    /// <summary>As referências das espécies pedidas (todas, se nenhuma for informada), na ordem do arquivo de frases.</summary>
    public IReadOnlyList<SugestaoPalma> Sugestoes(IEnumerable<Especie> especies)
    {
        var chaves = especies.Where(e => e != Especie.NaoInformada).Select(e => e.ToString().ToLowerInvariant()).ToHashSet();
        return [.. Textos.Referencias.Where(r => chaves.Count == 0 || chaves.Contains(r.Especie)).Select(r =>
            new SugestaoPalma(r.Kg, Frases.Preencher(Textos.Texto, ("kg", Numeros.Kg(r.Kg)), ("rotulo", r.Rotulo)),
                Frases.Preencher(Textos.Usar, ("kg", Numeros.Kg(r.Kg)), ("rotulo", r.Rotulo))))];
    }

    public string Fonte => Textos.Fonte;
    public string SoPalma => Textos.SoPalma;

    /// <summary>O aviso do lote que come palma sem nenhuma comida com fibra lançada; nulo quando não se aplica.</summary>
    public string? SemFibra(IEnumerable<Suplemento> suplementos)
    {
        var emUso = suplementos.Where(s => s.EmUso).Select(s => s.Tipo).ToHashSet();
        return emUso.Contains(TipoSuplemento.Palma) && !emUso.Overlaps(ComFibra) ? Textos.SemFibra : null;
    }
}
