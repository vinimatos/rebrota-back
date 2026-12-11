namespace Rebrota.Core.Dominio;

/// <summary>Fase do lote para a qual o protocolo foi pensado (recria: bezerro desmamado até 14/15@; engorda: daí até 18/20/22@).</summary>
public enum FaseProtocolo { Recria, Engorda, Outra }

/// <summary>Quanto dar numa semana, em % do peso vivo por dia (faixa; mínimo igual ao máximo quando é um número só).</summary>
public sealed record SemanaProtocolo(int Semana, decimal PctMin, decimal PctMax);

/// <summary>
/// Um protocolo de adaptação da ração: uma linha por semana desde que o lote começou; a última vale "em diante".
/// </summary>
public sealed record Protocolo(long Id, string Nome, FaseProtocolo Fase, IReadOnlyList<SemanaProtocolo> Semanas);

/// <summary>O que a pessoa cria (usuario.cria) e para quem serve um modelo do catálogo (protocolo_modelo.para).</summary>
public enum Criacao { Corte, Leite, Ovinos, Caprinos }

/// <summary>
/// Um modelo do catálogo da área técnica (protocolo_modelo). Com semanas, a fazenda copia e a cópia é dela; sem
/// semanas é uma orientação, só para ler. <see cref="AValidar"/> e <see cref="Nota"/> são só da área técnica; o
/// produtor vê só os publicados.
/// </summary>
public sealed record ModeloProtocolo(long Id, string Nome, FaseProtocolo Fase, IReadOnlyList<Criacao> Para, IReadOnlyList<SemanaProtocolo> Semanas,
    string ComoDar, string? Cuidados, string? AvisoRegiao, string Fonte, string? FonteLink, bool AValidar, string? Nota, bool Publicado, int Ordem,
    DateTimeOffset? AtualizadoEm)
{
    /// <summary>Sem semanas: orientação (não se copia para a fazenda).</summary>
    public bool Orientacao => Semanas.Count == 0;

    /// <summary>O protocolo que a fazenda recebe em "Usar este modelo".</summary>
    public Protocolo ComoProtocolo() => new(0, Nome, Fase, Semanas);

    /// <summary>Serve para quem cria isto (sem resposta, serve para todos).</summary>
    public bool Serve(IReadOnlyCollection<Criacao> cria) => cria.Count == 0 || Para.Any(cria.Contains);
}

/// <summary>Onde o lote está no protocolo hoje e quanto dar por animal (nulo sem peso).</summary>
public sealed record AdaptacaoHoje(int Semana, bool EmDiante, decimal PctMin, decimal PctMax, decimal? KgMin, decimal? KgMax, string Frase);

public static class RotulosProtocolo
{
    public static string Nome(this FaseProtocolo fase) => fase switch
    {
        FaseProtocolo.Recria => "Recria",
        FaseProtocolo.Engorda => "Engorda",
        _ => "Outra",
    };

    /// <summary>Como o produtor lê o que cria: "Gado de corte", "Ovelhas"...</summary>
    public static string Nome(this Criacao criacao) => criacao switch
    {
        Criacao.Corte => "Gado de corte",
        Criacao.Leite => "Gado de leite",
        Criacao.Ovinos => "Ovelhas",
        _ => "Cabras",
    };
}
