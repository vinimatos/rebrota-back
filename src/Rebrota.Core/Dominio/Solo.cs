namespace Rebrota.Core.Dominio;

/// <summary>Como é a terra da maior parte do pasto, do jeito que o produtor vê e sente na mão.</summary>
public enum TipoDeTerra { Areia, Misturada, Barro }

/// <summary>Quanta pedra ou cascalho tem no pasto. O exame de solo não mostra isto: o laboratório peneira a amostra.</summary>
public enum QuantaPedra { QuaseNada, UmPouco, Muita }

/// <summary>O capim que mais tem no pasto. <see cref="Panicum"/>: massai, mombaça ou tanzânia.</summary>
public enum CapimDoPasto { Buffel, Corrente, Andropogon, Braquiaria, Humidicola, Panicum, Nativo, Outro }

/// <summary>A unidade da areia e da argila no laudo.</summary>
public enum UnidadeDaTextura { GPorKg, PorCento }

/// <summary>Em que o laboratório mediu o pH.</summary>
public enum MeioDoPh { Agua, Cloreto }

/// <summary>A unidade do potássio e do alumínio no laudo, que escreve dm³ (o mesmo que litro). O alumínio não vem em mg/dm³.</summary>
public enum UnidadeDoLaudo { MgPorLitro, CmolcPorLitro, MmolcPorLitro }

/// <summary>O que o produtor respondeu sobre a terra de um pasto. Nulo: não sabe.</summary>
public sealed record RespostasDoSolo(TipoDeTerra? Terra, QuantaPedra? Pedra, bool? Rasa, bool? Empoca, bool? PartesDiferentes,
    CapimDoPasto? Capim, string? CapimOutro);

/// <summary>A resposta que vale para um pasto (a mais recente), com quem respondeu e quando.</summary>
public sealed record SoloDoPasto(Guid AreaId, RespostasDoSolo Respostas, string Quem, DateOnly Em);

/// <summary>Os números do laudo, como vieram, cada um com a unidade do laudo. Nulo: não informado.</summary>
public sealed record NumerosDoExame(decimal? Areia = null, decimal? Argila = null, UnidadeDaTextura? TexturaUnidade = null, decimal? Ph = null,
    MeioDoPh? PhMedidoEm = null, decimal? Fosforo = null, decimal? Potassio = null, UnidadeDoLaudo? PotassioUnidade = null, decimal? Aluminio = null,
    UnidadeDoLaudo? AluminioUnidade = null, decimal? SaturacaoBases = null)
{
    public bool Algum => (Areia ?? Argila ?? Ph ?? Fosforo ?? Potassio ?? Aluminio ?? SaturacaoBases) is not null;
}

/// <summary>Um pasto em que o exame vale.</summary>
public sealed record PastoDoExame(Guid AreaId, string Nome);

/// <summary>Um exame de solo guardado. <paramref name="ArquivoTipo"/>: nulo quando não tem a foto nem o PDF do laudo.</summary>
public sealed record ExameSolo(long Id, DateOnly Data, string? Laboratorio, NumerosDoExame Numeros, string? Observacao, string? ArquivoTipo,
    IReadOnlyList<PastoDoExame> Pastos);
