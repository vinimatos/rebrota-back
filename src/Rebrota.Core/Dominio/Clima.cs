namespace Rebrota.Core.Dominio;

/// <summary>Fenômeno do clima que mexe com a chuva da região. Vai para o banco como <c>el_nino</c>, <c>poeira_do_saara</c>...</summary>
public enum FenomenoClima { ElNino, LaNina, Neutro, PoeiraDoSaara, UmidadeDaAmazonia, Outro }

/// <summary>
/// Nota de contexto do clima na região (El Niño forte, poeira do Saara, ...), cadastrada na área técnica e
/// mostrada ao produtor enquanto vale. Não é previsão para a fazenda: é contexto. O texto é dado, não código,
/// porque a fase do fenômeno muda; a nota antiga fica guardada e volta a aparecer no histórico daquele período.
/// </summary>
public sealed record NotaClima(long Id, FenomenoClima Fenomeno, string Texto, string Fonte, DateOnly Inicio, DateOnly? Fim, IReadOnlyList<string> Ufs)
{
    /// <summary>Vale em algum dia entre <paramref name="de"/> e <paramref name="ate"/> (inclusive).</summary>
    public bool ValeEntre(DateOnly de, DateOnly ate) => Inicio <= ate && (Fim is null || Fim >= de);

    /// <summary>Sem UF: vale para todas.</summary>
    public bool ValeNaUf(string uf) => Ufs.Count == 0 || Ufs.Contains(uf.Trim().ToUpperInvariant());
}

public static class RotulosClima
{
    public static string Nome(this FenomenoClima fenomeno) => fenomeno switch
    {
        FenomenoClima.ElNino => "El Niño",
        FenomenoClima.LaNina => "La Niña",
        FenomenoClima.Neutro => "Neutro (sem El Niño nem La Niña)",
        FenomenoClima.PoeiraDoSaara => "Poeira do Saara",
        FenomenoClima.UmidadeDaAmazonia => "Umidade da Amazônia",
        _ => "Outro",
    };
}
