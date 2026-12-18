using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// O cuidado com a ureia no "O que ele come": a adaptação, o limite por animal (nulo: sem peso), o texto do limite e para
/// que ela serve (só na seca).
/// </summary>
public sealed record CuidadoUreia(string Adaptacao, decimal? LimiteKgPorAnimal, string Limite, string Finalidade);

/// <summary>
/// A ureia que o lote come como insumo ("Outro: Ureia pecuária"). Os números são os do confinamento da fazenda: a dose
/// que intoxica de uma vez (g por kg de peso vivo, 0,44 no padrão) e as fases da adaptação (um terço e dois terços da dose,
/// 5 dias cada). O limite sai arredondado para baixo, em gramas: o que passa dele já é perigo.
/// </summary>
public static class UreiaNoLote
{
    /// <summary>O peso do exemplo quando o lote não tem pesagem.</summary>
    public const decimal PesoDoExemplo = 300;

    /// <summary>Quanto de ureia um animal com <paramref name="pesoKg"/> aguenta de uma vez, em kg (nulo: sem peso).</summary>
    public static decimal? LimiteKgPorAnimal(decimal? pesoKg, ParametrosConfinamento numeros) =>
        pesoKg is > 0 and { } peso ? Gramas(peso, numeros) / 1000m : null;

    public static CuidadoUreia Cuidado(decimal? pesoKg, ParametrosConfinamento numeros, FrasesGado textos)
    {
        var adaptacao = Frases.Preencher(textos.UreiaCuidado, ("fase1", Pct(numeros.UreiaFase1Pct)), ("fase2", Pct(numeros.UreiaFase2Pct)),
            ("dias", Numeros.Inteiro((int)numeros.DiasPorFaseAdaptacao)));
        var limite = LimiteKgPorAnimal(pesoKg, numeros);
        var texto = limite is not null
            ? Frases.Preencher(textos.UreiaLimite, ("peso", Numeros.Kg(Math.Round(pesoKg!.Value))), ("limite", $"{Numeros.Inteiro((int)Gramas(pesoKg.Value, numeros))} g"))
            : Frases.Preencher(textos.UreiaSemPeso, ("gPorKg", CatalogoParametros.Formatar(numeros.UreiaGKgPvTratoMax)),
                ("exemplo", $"{Numeros.Inteiro((int)Gramas(PesoDoExemplo, numeros))} g"));
        return new(adaptacao, limite, texto, textos.UreiaFinalidade);
    }

    private static decimal Gramas(decimal pesoKg, ParametrosConfinamento numeros) => Math.Floor(pesoKg * numeros.UreiaGKgPvTratoMax);

    private static string Pct(decimal valor) => $"{Numeros.Inteiro((int)Math.Round(valor))}%";
}
