using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Um lote de vacas ou novilhas na estação: a situação (exame cedo, na hora, atrasado, feito), se pede atenção, a frase
/// pronta e o exame que vale (para "Lancei errado").
/// </summary>
public sealed record LoteNaReproducaoDto(Guid LoteId, string Nome, int Quantidade, SituacaoNaEstacao Situacao, bool Pendente, string Frase, long? ExameId);

/// <summary>
/// A reprodução da fazenda, com as frases prontas: a estação de agora e a próxima, a que se corrige, se já dá para lançar
/// o exame (30 dias depois do começo), os lotes (os que pedem atenção primeiro), o total, as vazias (o custo só para quem
/// vê dinheiro), os partos previstos, o que vale emprenhar cedo e os nascimentos esperados por espécie.
/// </summary>
public sealed record ReproducaoDto(
    EstacaoMonta? Estacao,
    string? FraseEstacao,
    EstacaoMonta? Proxima,
    string? FraseProxima,
    long? CorrigirEstacaoId,
    bool PodeMarcarProxima,
    bool TemMatrizes,
    bool PodeExaminar,
    string? Total,
    IReadOnlyList<LoteNaReproducaoDto> Lotes,
    string? Vazias,
    IReadOnlyList<string> Partos,
    string? Cedo,
    IReadOnlyList<string> Nascimentos,
    string? NascimentosExplica,
    bool ComDinheiro,
    string ComoFunciona,
    DateOnly Hoje,
    string Fazenda,
    bool SoLeitura,
    string? EmNomeDe);

/// <summary>Marcar a estação de monta (nova) ou corrigir as datas de uma (<see cref="Corrigindo"/>).</summary>
public sealed record EstacaoDto(EstacaoMonta? Corrigindo, IReadOnlyList<EstacaoMonta> Estacoes, DateOnly Hoje, string Fazenda, bool SoLeitura, string? EmNomeDe);

/// <summary>
/// Lançar o diagnóstico de prenhez: os lotes de vacas e novilhas, o escolhido (o único, quando só há um), quantas
/// examinar (o lote todo) e as estações (o exame vale para a última que começou até o dia dele).
/// </summary>
public sealed record DiagnosticoDto(IReadOnlyList<LoteDeMatrizes> Lotes, Guid? Lote, string? Examinadas, IReadOnlyList<EstacaoMonta> Estacoes, DateOnly Hoje,
    string Fazenda, bool SoLeitura, string? EmNomeDe);
