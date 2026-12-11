namespace Rebrota.Core.Dominio;

/// <summary>A estação de monta da fazenda: o período em que as vacas ficam com o touro (ou são inseminadas).</summary>
public sealed record EstacaoMonta(long Id, DateOnly Inicio, DateOnly Fim)
{
    public int Dias => Fim.DayNumber - Inicio.DayNumber + 1;
}

/// <summary>
/// O diagnóstico de prenhez de um lote numa estação. <see cref="Cedo"/>, <see cref="Meio"/> e <see cref="Tarde"/>:
/// pela idade da prenhez, quantas emprenharam em cada terço da estação (as três ou nenhuma).
/// </summary>
public sealed record DiagnosticoPrenhez(long Id, Guid LoteId, long EstacaoId, DateOnly Data, int Examinadas, int Prenhes, int? Cedo = null,
    int? Meio = null, int? Tarde = null)
{
    public int Vazias => Examinadas - Prenhes;
    public bool TemTercos => Cedo is not null && Meio is not null && Tarde is not null;
    /// <summary>A parte das examinadas que está prenhe, em %, sem casas.</summary>
    public int Taxa => Examinadas <= 0 ? 0 : (int)Math.Round(Prenhes * 100m / Examinadas, MidpointRounding.AwayFromZero);
}

/// <summary>Um lote de vacas ou novilhas (as matrizes da cria).</summary>
public sealed record LoteDeMatrizes(Guid Id, string Nome, int Quantidade);

/// <summary>
/// Onde o lote está na estação: cedo para examinar (a prenhez só aparece uns 30 dias depois da cobertura), na hora do
/// exame, com o exame atrasado, examinado, ou a estação já passou sem exame (o parto já chegou).
/// </summary>
public enum SituacaoNaEstacao { Cedo, HoraDoExame, Atrasado, Examinado, Passou }

/// <summary>Um lote de matrizes na estação de agora, com o último exame dele nela.</summary>
public sealed record LoteNaEstacao(LoteDeMatrizes Lote, DiagnosticoPrenhez? Diagnostico, SituacaoNaEstacao Situacao);

/// <summary>Os partos esperados num período (o terço da estação mais os 9 meses e meio da gestação).</summary>
public sealed record PartosPrevistos(DateOnly De, DateOnly Ate, int Vacas);

/// <summary>
/// O que vale emprenhar no começo da estação: os bezerros das que emprenharam no meio e no fim nascem mais tarde e chegam
/// à desmama mais novos e mais leves.
/// </summary>
/// <param name="Vacas">As que emprenharam no meio e no fim da estação.</param>
/// <param name="KgAMenos">Os quilos a menos dos bezerros delas na desmama, contra se tivessem emprenhado no começo.</param>
/// <param name="Valor">Esses quilos pelo preço do quilo de hoje (nulo: sem preço).</param>
public sealed record ConcepcaoCedo(int Vacas, int Meio, int Tarde, int DiasPorTerco, decimal KgAMenos, decimal Arrobas, decimal? Valor);

/// <summary>A reprodução da fazenda: a estação de agora (a última que já começou), a próxima e os lotes de matrizes nela.</summary>
public sealed record ReproducaoDaFazenda(EstacaoMonta? Estacao, EstacaoMonta? Proxima, IReadOnlyList<LoteNaEstacao> Lotes)
{
    private IEnumerable<DiagnosticoPrenhez> Exames => Lotes.Where(l => l.Diagnostico is not null).Select(l => l.Diagnostico!);
    public int Examinadas => Exames.Sum(d => d.Examinadas);
    public int Prenhes => Exames.Sum(d => d.Prenhes);
    public int Vazias => Exames.Sum(d => d.Vazias);
    public int? Taxa => Examinadas <= 0 ? null : (int)Math.Round(Prenhes * 100m / Examinadas, MidpointRounding.AwayFromZero);
    /// <summary>Os lotes na hora do exame ou com o exame atrasado.</summary>
    public IReadOnlyList<LoteNaEstacao> Pendentes => [.. Lotes.Where(l => l.Situacao is SituacaoNaEstacao.HoraDoExame or SituacaoNaEstacao.Atrasado)];
}

/// <summary>O período em que as crias de uma espécie devem nascer, pela estação de monta e pela gestação da espécie.</summary>
public sealed record NascimentosEsperados(Especie Especie, int DiasDeGestacao, DateOnly De, DateOnly Ate);
