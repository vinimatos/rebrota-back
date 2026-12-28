namespace Rebrota.Api.Application.Dto;

/// <summary>
/// As respostas do solo como o formulário manda e recebe de volta: <c>terra</c> (areia, misturada, barro), <c>pedra</c>
/// (quase_nada, um_pouco, muita), <c>rasa</c>, <c>empoca</c> e <c>partesDiferentes</c> (sim, nao), <c>capim</c> (buffel, corrente,
/// andropogon, braquiaria, humidicola, panicum, nativo, outro, com <c>capimOutro</c>). Em todas vale "nao_sei".
/// </summary>
public sealed record RespostasDoSoloDto(string? Terra, string? Pedra, string? Rasa, string? Empoca, string? PartesDiferentes, string? Capim,
    string? CapimOutro);

/// <summary>
/// "A terra deste pasto": o resumo numa linha ("Barro, com muita pedra") e o resto em frases. <paramref name="Respostas"/>:
/// nulo quando ninguém respondeu. Os exames são os que valem para este pasto.
/// </summary>
public sealed record SoloDoPastoDto(string Resumo, IReadOnlyList<string> Frases, RespostasDoSoloDto? Respostas, IReadOnlyList<ExameDeSoloDto> Exames);

/// <summary>Um número do laudo: o nome e o valor com a unidade ("Areia", "720 g/kg").</summary>
public sealed record NumeroDoExameDto(string Nome, string Valor);

/// <summary>
/// Um exame de solo guardado. <paramref name="Arquivo"/>: o endereço da foto ou do PDF do laudo (<paramref name="Pdf"/>), quando tem.
/// </summary>
public sealed record ExameDeSoloDto(long Id, DateOnly Data, string Titulo, string? Laboratorio, string ValePara, IReadOnlyList<NumeroDoExameDto> Numeros,
    string? Observacao, string? Arquivo, bool Pdf);

/// <summary>Um pasto na tela "A terra dos pastos": respondido ou não, e o resumo.</summary>
public sealed record PastoNoSoloDto(Guid AreaId, string Nome, bool Respondido, string Resumo);

/// <summary>"A terra dos pastos": cada pasto, quantos já têm resposta e os exames guardados. É também o que o formulário do exame usa.</summary>
public sealed record SoloDaFazendaDto(DateOnly Hoje, string Andamento, IReadOnlyList<PastoNoSoloDto> Pastos, IReadOnlyList<ExameDeSoloDto> Exames,
    bool SoLeitura, string? EmNomeDe);
