namespace Rebrota.Core.Dominio;

/// <summary>A nota do corpo do lote (1 muito magro a 5 muito gordo, de meia em meia), dada olhando costelas, coluna e garupa.</summary>
public sealed record EscoreCorporal(long Id, Guid LoteId, DateOnly Data, decimal Nota, int? Animais, string? Observacao);

/// <summary>Um lote com as notas dele (a mais nova primeiro), para os pontos de atenção.</summary>
public sealed record LoteComEscore(Guid LoteId, string Nome, CategoriaLote Categoria, IReadOnlyList<EscoreCorporal> Notas);
