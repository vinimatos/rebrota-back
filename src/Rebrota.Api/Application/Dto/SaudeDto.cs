using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma dose marcada: o registro que a marcou ("Vacina: aftosa"), o lote (com o link), o dia e o selo (atrasada, nesta semana, marcada).</summary>
public sealed record DoseDto(long Evento, string Nome, Guid LoteId, string Lote, string LinkLote, DateOnly Quando, SeloDto Selo, TipoSaude Tipo, string? Produto);

/// <summary>Um remédio guardado, com a validade e o selo quando vence (vencido, vence em breve).</summary>
public sealed record RemedioDto(long Id, string Nome, string? Quantidade, DateOnly? Validade, SeloDto? Selo);

/// <summary>
/// Um registro de saúde: a linha ("Vacina: aftosa"), o lote (com o link), o dia, os animais, a dose e o custo (o vaqueiro
/// não vê o custo), a carência ainda aberta em frase, a observação e se pode excluir (a morte não).
/// </summary>
public sealed record RegistroDeSaudeDto(long Id, string Nome, TipoSaude Tipo, Guid LoteId, string Lote, string LinkLote, DateOnly Data, int? Animais,
    string? Dose, decimal? Custo, string? Carencia, string? Observacao, bool PodeExcluir);

/// <summary>A saúde do rebanho: as próximas doses (a atrasada primeiro), os remédios (o vencido primeiro), os últimos 40 registros e a nota de privacidade.</summary>
public sealed record SaudeDto(DateOnly Hoje, bool SoLeitura, IReadOnlyList<DoseDto> Doses, IReadOnlyList<RemedioDto> Remedios,
    IReadOnlyList<RegistroDeSaudeDto> Registros, string Privacidade);

/// <summary>Um tipo de registro com o nome e o rótulo do campo do produto ("Qual vacina").</summary>
public sealed record TipoSaudeDto(TipoSaude Tipo, string Nome, string RotuloProduto);

/// <summary>
/// Lançar na saúde: os lotes, os tipos, o que vem preenchido (o lote de onde veio ou o único, o tipo e o produto), hoje,
/// para onde voltar e a descrição da fila sem sinal.
/// </summary>
public sealed record RegistroSaudeDto(DateOnly Hoje, IReadOnlyList<LoteDaSaudeDto> Lotes, IReadOnlyList<TipoSaudeDto> Tipos, Guid? Lote, TipoSaude? Tipo,
    string? Produto, string Voltar, string DescricaoSemSinal);

/// <summary>Um lote na escolha do lançamento da saúde, com a quantidade ao lado do nome ("Garrotes · 30").</summary>
public sealed record LoteDaSaudeDto(Guid Id, string Nome, int Quantidade);

/// <summary>Guardar um remédio: hoje, para onde voltar e a descrição da fila sem sinal.</summary>
public sealed record RemedioFormDto(DateOnly Hoje, string Voltar, string DescricaoSemSinal);
