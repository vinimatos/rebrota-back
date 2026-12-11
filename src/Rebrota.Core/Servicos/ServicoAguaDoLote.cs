using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

public enum CampoAguaDoLote { Principal, Reserva }

/// <summary>O aviso depois de salvar a água do lote. <c>Mudou</c> falso: já estava assim, nada foi gravado.</summary>
public sealed record AvisoAguaDoLote(bool Mudou, string Titulo, string Mensagem);

/// <summary>
/// A água do lote (tela Água do lote): onde ele bebe hoje é obrigatório (é o que conclui o passo "Dizer onde cada lote
/// bebe" e entra na conta de até quando a água dá) e pode ser mais de uma água (pasto aberto com duas represas, por
/// exemplo); a reserva é opcional e nunca uma das águas de hoje.
/// </summary>
public sealed class ServicoAguaDoLote(Frases frases)
{
    private FrasesAguaDoLote T => frases.AguaDoLote;

    /// <summary>O campo com problema e a mensagem; nulo quando pode salvar.</summary>
    public (CampoAguaDoLote Campo, string Mensagem)? Conferir(FonteDoLote principal, FonteDoLote reserva) =>
        ConferirFontes(principal.Vazia ? [] : [principal], reserva);

    /// <summary>O campo com problema e a mensagem; nulo quando pode salvar. <paramref name="fontes"/>: as águas de hoje.</summary>
    public (CampoAguaDoLote Campo, string Mensagem)? ConferirFontes(IReadOnlyList<FonteDoLote> fontes, FonteDoLote reserva) =>
        fontes.Count == 0 ? (CampoAguaDoLote.Principal, T.EscolhaPrincipal)
        : !reserva.Vazia && fontes.Contains(reserva) ? (CampoAguaDoLote.Reserva, T.ReservaIgual)
        : null;

    /// <summary>"A", "A e B", "A, B e C".</summary>
    public string Lista(IReadOnlyList<string> nomes) => Lista(nomes, T);

    public static string Lista(IReadOnlyList<string> nomes, FrasesAguaDoLote t) => nomes.Count switch
    {
        0 => "",
        1 => nomes[0],
        _ => Frases.Preencher(t.ListaE, ("nomes", string.Join(", ", nomes.Take(nomes.Count - 1))), ("ultimo", nomes[^1])),
    };

    public AvisoAguaDoLote Aviso(AguaDoLote antes, AguaDoLote depois, string lote)
    {
        var bebe = Frases.Preencher(depois.Nomes.Count > 1 ? T.SalvoBebeVarias : T.SalvoBebe, ("fonte", Lista(depois.Nomes)));
        var reserva = depois.Reserva.Vazia ? T.SalvoSemReserva
            : Frases.Preencher(depois.Nomes.Count > 1 ? T.SalvoReservaVarias : T.SalvoReserva, ("reserva", depois.ReservaNome ?? ""));
        var iguais = antes.Fontes.Count == depois.Fontes.Count && antes.Fontes.All(depois.Fontes.Contains) && antes.Reserva == depois.Reserva;
        return iguais
            ? new(false, T.JaEstavaTitulo, Frases.Preencher(T.JaEstavaTexto, ("lote", lote)) + " " + bebe + " " + reserva)
            : new(true, Frases.Preencher(T.SalvoTitulo, ("lote", lote)), bebe + " " + reserva);
    }
}
