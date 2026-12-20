using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dominio;

/// <summary>Como o verde de um pasto mudou de uma foto do satélite para a outra, em palavras de campo.</summary>
public enum Mudanca { BemMaisVerde, MaisVerde, Parecido, MaisSeco, BemMaisSeco, SemFoto }

/// <summary>
/// Os grupos da lista de "O que mudou", na ordem da tela: os que ficaram mais secos primeiro (pedem atenção), depois os
/// mais verdes, os parecidos e os sem foto boa numa das datas.
/// </summary>
public enum GrupoDaMudanca { MaisSecos, MaisVerdes, Parecidos, SemFoto }

/// <summary>Um grupo da lista com os pastos dele, já na ordem de atenção.</summary>
public sealed record GrupoDeMudanca(GrupoDaMudanca Grupo, IReadOnlyList<MudancaDaArea> Pastos)
{
    /// <summary>O título do grupo na lista (<see cref="ServicoMudancaDoPasto.Titulo"/>), pronto para a tela.</summary>
    public string Titulo { get; init; } = "";
}

/// <summary>O gado no pasto entre as duas fotos (de <c>lote_local</c>).</summary>
public enum GadoNoPeriodo { Descansando, ComGado, Entrou, Saiu, EntrouESaiu }

/// <summary>Um período de um lote num pasto: [desde, ate), <see cref="Ate"/> nulo = está lá agora.</summary>
public sealed record OcupacaoDaArea(Guid AreaId, string Lote, int Quantidade, DateOnly Desde, DateOnly? Ate);

/// <summary>Uma área com as leituras válidas do satélite e a faixa normal, para comparar duas fotos.</summary>
public sealed record AreaParaComparar(Guid Id, string Nome, TipoArea Tipo, IReadOnlyList<LeituraPonto> Leituras, IReadOnlyList<FaixaMes> Faixas);

/// <summary>Uma data de foto do satélite com foto boa em pelo menos uma área da fazenda.</summary>
public sealed record FotoDaFazenda(DateOnly Data, int AreasComFoto, int Areas);

/// <summary>Os atalhos de comparação: a foto anterior, a de um mês antes e a do ano passado nesta época.</summary>
public enum AtalhoComparacao { Anterior, UmMes, AnoPassado }

/// <summary>A mudança de uma área entre as duas fotos, com o gado no período e a situação para a época em cada foto.</summary>
public sealed record MudancaDaArea(Guid AreaId, string Nome, TipoArea Tipo, Mudanca Mudanca)
{
    /// <summary>Verde na foto final menos o da inicial (nulo sem foto boa numa das datas).</summary>
    public double? Diferenca { get; init; }
    public double? VerdeAntes { get; init; }
    public double? VerdeDepois { get; init; }
    /// <summary>Situação para a época em cada foto (nula sem faixa normal ou sem foto boa).</summary>
    public Selo? EpocaAntes { get; init; }
    public Selo? EpocaDepois { get; init; }
    /// <summary>Nulo quando quem vê não vê o rebanho (administrador comum).</summary>
    public GadoNoPeriodo? Gado { get; init; }
    public string? FraseGado { get; init; }
    public string? FraseEpoca { get; init; }
    /// <summary>A seta e o nome do selo da mudança (a cor nunca é o único sinal).</summary>
    public string Seta => Mudanca.Seta();
    public string NomeDaMudanca => Mudanca.Nome();
    /// <summary>O resultado numa frase, para o cartão (<see cref="ServicoMudancaDoPasto.Resultado"/>).</summary>
    public string Resultado { get; init; } = "";
}

/// <summary>Tudo da tela "O que mudou": as duas datas, a chuva entre elas, o resumo e uma linha por área.</summary>
public sealed record ComparacaoDeFotos(DateOnly De, DateOnly Ate, string Resumo, string FraseChuva,
    IReadOnlyList<MudancaDaArea> Pastos, IReadOnlyList<MudancaDaArea> Caatinga)
{
    public int Dias => Ate.DayNumber - De.DayNumber;
    /// <summary>Chuva que molhou o chão entre as fotos (depois da primeira até o dia da segunda).</summary>
    public ChuvaSeparada Chuva { get; init; } = new(0, 0, 0, 0);
    /// <summary>Falta a chuva de algum dia entre as fotos (o satélite da chuva sai com atraso).</summary>
    public bool ChuvaIncompleta { get; init; }
    /// <summary>"Pasto descansado × pasto com gado" (nulo quando não há pastos suficientes nos dois grupos).</summary>
    public string? DescansoXGado { get; init; }
    public int MaisVerdes => Pastos.Count(p => p.Mudanca is Mudanca.BemMaisVerde or Mudanca.MaisVerde);
    public int Parecidos => Pastos.Count(p => p.Mudanca == Mudanca.Parecido);
    public int MaisSecos => Pastos.Count(p => p.Mudanca is Mudanca.MaisSeco or Mudanca.BemMaisSeco);
    public int ComFoto => Pastos.Count(p => p.Mudanca != Mudanca.SemFoto);
    public int SemFoto => Pastos.Count(p => p.Mudanca == Mudanca.SemFoto);
}

public static class RotulosMudanca
{
    public static string Nome(this Mudanca mudanca) => mudanca switch
    {
        Mudanca.BemMaisVerde => "Ficou bem mais verde",
        Mudanca.MaisVerde => "Ficou mais verde",
        Mudanca.Parecido => "Ficou parecido",
        Mudanca.MaisSeco => "Ficou mais seco",
        Mudanca.BemMaisSeco => "Ficou bem mais seco",
        _ => "Sem foto boa numa das datas",
    };

    /// <summary>Seta do selo: a cor nunca é o único sinal.</summary>
    public static string Seta(this Mudanca mudanca) => mudanca switch
    {
        Mudanca.BemMaisVerde => "▲▲",
        Mudanca.MaisVerde => "▲",
        Mudanca.Parecido => "=",
        Mudanca.MaisSeco => "▼",
        Mudanca.BemMaisSeco => "▼▼",
        _ => "?",
    };
}
