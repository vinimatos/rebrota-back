namespace Rebrota.Core.Dominio;

/// <summary>A cor da água na fonte, como o produtor vê.</summary>
public enum CorAgua { Limpa, Barrenta, Verde }

/// <summary>O bebedouro que recebe a água da fonte.</summary>
public enum EstadoBebedouro { Limpo, Sujo, NaoTem }

/// <summary>
/// A unidade que o medidor de bolso mostra: condutividade em µS/cm (<see cref="UsCm"/>) ou mS/cm, que é o mesmo que dS/m
/// (<see cref="MsCm"/>), ou sólidos dissolvidos em ppm, que é o mesmo que mg/L (<see cref="Ppm"/>).
/// </summary>
public enum UnidadeSal { UsCm, MsCm, Ppm }

/// <summary>
/// O sal da água para o gado, da tabela da Embrapa Semiárido. Pela condutividade (Runyan e Bader, 1994): menos de 1,5 dS/m
/// excelente; de 1,5 a 5 muito boa; de 5 a 8 serve para o gado; de 8 a 11 uso limitado; de 11 a 16 uso muito limitado;
/// acima de 16 não use. Pelos sólidos dissolvidos (Bagley e outros, 1997): menos de 1.000 ppm excelente; de 1.000 a 4.999
/// muito boa; de 5.000 a 6.999 serve para o gado; de 7.000 a 10.000 uso muito limitado; acima de 10.000 não use (a tabela
/// dos sólidos não tem o "uso limitado").
/// </summary>
public enum FaixaSal { Excelente, MuitoBoa, ServeParaOGado, Limitada, MuitoLimitada, NaoUse }

/// <summary>
/// A ficha de uma fonte num dia: o que o produtor viu. Nulo é "não respondeu". <paramref name="GadoEntra"/> só na represa;
/// <paramref name="Piso"/> só com bebedouro.
/// </summary>
public sealed record FichaFonte(DateOnly Data, bool? GadoEntra, CorAgua? Cor, bool? BichoMorto, EstadoBebedouro? Bebedouro, bool? Piso,
    bool? Sombra);

/// <summary>A última ficha de uma fonte (represa ou fonte da manutenção).</summary>
public sealed record FichaDaFonte(Guid? AreaId, long? EstruturaId, FichaFonte Ficha);

/// <summary>Uma leitura do medidor de sal, como apareceu no aparelho.</summary>
public sealed record MedidaSal(long Id, Guid? AreaId, long? EstruturaId, DateOnly Data, decimal Valor, UnidadeSal Unidade);

/// <summary>Um lote ativo e as fontes onde ele bebe (a principal e as outras), para o "bebem aqui".</summary>
public sealed record LoteNaFonte(Guid Id, string Nome, string Categoria, IReadOnlyList<FonteDoLote> Fontes);

/// <summary>Um pasto com parte longe da água: o tamanho dele e quanto fica a mais da distância, em tarefas.</summary>
public sealed record PastoLongeDaAgua(Guid AreaId, string Nome, int? Numero, decimal Tarefas, decimal TarefasLonge);

/// <summary>
/// Um aviso da ficha: o que está errado, o que fazer e por quê (Embrapa). <paramref name="Urgente"/>: resolver hoje.
/// </summary>
public sealed record AvisoDaFonte(string Codigo, string Titulo, string OQueFazer, string Porque, bool Urgente);

public static class RotulosQualidadeAgua
{
    /// <summary>O símbolo da unidade, como o aparelho mostra.</summary>
    public static string Simbolo(this UnidadeSal unidade) => unidade switch
    {
        UnidadeSal.UsCm => "µS/cm",
        UnidadeSal.MsCm => "mS/cm",
        _ => "ppm",
    };
}
