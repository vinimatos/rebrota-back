namespace Rebrota.Core.Dominio;

/// <summary>Altura do capim, como o produtor vê no campo: até a canela, o joelho ou a cintura.</summary>
public enum AlturaCapim { Canela, Joelho, Cintura }

/// <summary>Uma medida da altura do capim (com ou sem foto).</summary>
public sealed record MedidaCapim(long Id, DateOnly Data, AlturaCapim Altura, bool TemFoto);

/// <summary>
/// Um corte de 1 m²: o peso do capim cortado rente ao chão no quadrado, pesado verde. Opcional, o peso seco em gramas, de
/// uma de duas formas: o metro quadrado inteiro depois de seco, ou uma amostra pesada verde e depois de seca.
/// </summary>
public sealed record CorteCapim(long Id, DateOnly Data, decimal PesoKg, string? Observacao, bool TemFoto,
    decimal? SecoM2G = null, decimal? AmostraVerdeG = null, decimal? AmostraSecaG = null);

/// <summary>O peso seco informado no corte, em gramas (vazio: o corte fica sem o capim seco).</summary>
public sealed record PesoSecoDoCorte(decimal? SecoM2G, decimal? AmostraVerdeG, decimal? AmostraSecaG)
{
    public bool Informado => SecoM2G is not null || AmostraVerdeG is not null || AmostraSecaG is not null;
}

/// <summary>
/// O capim seco pelos cortes de um mesmo dia de um pasto: a média dos cortes que têm o peso seco, em kg por hectare e
/// por tarefa. <paramref name="SemPesoSeco"/>: cortes do mesmo dia que ficaram de fora por não ter o peso seco.
/// </summary>
public sealed record CapimSecoDoCorte(DateOnly Data, int Cortes, decimal KgPorHectare, decimal KgPorTarefa, int SemPesoSeco = 0);

/// <summary>A medida do capim seco que a conta de lotação usa hoje para o pasto: kg por tarefa, a data e se veio do corte.</summary>
public sealed record MedidaEmUso(DateOnly Data, decimal KgPorTarefa, bool DoCorte, int? Cortes = null);

/// <summary>O bloco "capim seco pelo corte" do pasto: as frases e se dá para usar o resultado como a medida do pasto.</summary>
public sealed record QuadroCapimSeco(CapimSecoDoCorte Seco, IReadOnlyList<string> Linhas, bool PodeUsar, string? Situacao);

/// <summary>
/// O capim verde medido pelos cortes de 1 m² recentes, em kg por m² (média, menor e maior) e de quando a quando. É medição
/// (pesado na hora), não estimativa; ainda não diz quantos dias o pasto aguenta (falta a matéria seca e o consumo).
/// </summary>
public sealed record CapimMedido(int Cortes, decimal MediaKgM2, decimal MenorKgM2, decimal MaiorKgM2, DateOnly Desde, DateOnly Ate);

/// <summary>Uma altura com cortes feitos junto da medida: quantos e a média de capim verde em kg por m².</summary>
public sealed record CapimPorAltura(AlturaCapim Altura, int Cortes, decimal MediaKgM2);

/// <summary>O lembrete do cartão "Altura do capim": se está na hora de medir e a frase.</summary>
public sealed record LembreteCapim(bool NaHora, string Frase);

public static class RotulosCapim
{
    public static string Nome(this AlturaCapim altura) => altura switch
    {
        AlturaCapim.Canela => "Até a canela",
        AlturaCapim.Joelho => "Até o joelho",
        _ => "Até a cintura",
    };
}

/// <summary>
/// Até onde o capim do pasto chega no corpo de quem está em pé nele, a medida do produtor para a conta da lotação (de
/// rente ao chão à cintura). Diferente de <see cref="AlturaCapim"/>, a do lembrete de 15 dias da página do pasto.
/// </summary>
public enum AlturaPeloCorpo { RenteAoChao, Tornozelo, Canela, Joelho, Cintura }

/// <summary>Quanto do chão do pasto o capim cobre, olhando o pasto como um todo.</summary>
public enum CoberturaDoChao { Pouca, Metade, QuaseToda }

/// <summary>Como está o capim: verde, meio seco ou seco (na seca o capim seco em pé ainda é comida).</summary>
public enum EstadoDoCapim { Verde, MeioSeco, Seco }

/// <summary>O capim seco estimado pela altura e pela cobertura, em kg por tarefa: de (a conta usa esta) a até.</summary>
public sealed record CapimPelaAltura(decimal De, decimal Ate);
