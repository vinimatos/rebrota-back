using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>A quantidade do "O que ele come" do jeito que o produtor informou: por animal, ou pelo lote todo, em kg ou em sacos.</summary>
public static class QuantidadeDaComida
{
    /// <summary>"0,46 kg por animal por dia" ou "1 saco de 30 kg por dia para o lote todo (0,47 kg por animal)".</summary>
    public static string Texto(Suplemento s, FrasesGado t) =>
        s.KgDiaDoLote is { } doLote
            ? Frases.Preencher(t.QuantidadePeloLote, ("quantidade", s.KgSaco is { } saco ? Sacos(doLote / saco, saco, t) : Numeros.Kg(doLote)),
                ("kg", Numeros.Kg(s.KgDiaPorAnimal)))
            : Frases.Preencher(t.QuantidadePorAnimal, ("kg", Numeros.Kg(s.KgDiaPorAnimal)));

    /// <summary>"1 saco de 30 kg", "1,5 saco de 30 kg", "52 sacos de 30 kg".</summary>
    public static string Sacos(decimal sacos, decimal kgSaco, FrasesGado t) =>
        Frases.Preencher(sacos < 2 ? t.UmSaco : t.Sacos, ("n", Math.Round(sacos, 2).ToString("#,##0.##", Numeros.PtBr)), ("kg", Numeros.Kg(kgSaco)));
}
