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
/// nulo quando ninguém respondeu. Os exames são os que valem para este pasto. <paramref name="QueCapim"/>: nulo sem nada contado
/// da terra, na caatinga e na reserva legal. <paramref name="Semente"/>: os números da conta da semente; nulo na caatinga e na
/// reserva legal, e com o pasto ainda sem resposta vem sem o "combina".
/// </summary>
public sealed record SoloDoPastoDto(string Resumo, IReadOnlyList<string> Frases, RespostasDoSoloDto? Respostas, IReadOnlyList<ExameDeSoloDto> Exames,
    QueCapimDto? QueCapim, ContaDaSementeDto? Semente);

/// <summary>
/// O que a tela usa para calcular a semente no aparelho: kg por hectare = <c>kgViavelPorHectare</c> ÷ (valor cultural ÷ 100),
/// respeitando o <c>minimo</c>. Sacos para cima; nada é gravado.
/// </summary>
public sealed record ContaDaSementeDto(IReadOnlyList<CapimParaSemearDto> Capins, IReadOnlyList<string> Avisos);

/// <summary>
/// Um capim da conta. <paramref name="Grupo"/> (<c>combina</c>, <c>com_cuidado</c>, <c>nao_combina</c>) e <paramref name="Motivo"/>: como ele
/// fica nesta terra; nulos quando o produtor não contou como ela é.
/// </summary>
public sealed record CapimParaSemearDto(string Codigo, string Nome, decimal KgViavelPorHectare, MinimoDeSementeDto? Minimo, string? Grupo, string? Motivo);

/// <summary>Com o valor cultural abaixo do informado (em %), pelo menos estes kg por hectare.</summary>
public sealed record MinimoDeSementeDto(decimal AbaixoDoValorCultural, decimal KgPorHectare);

/// <summary>
/// "Que capim combina com esta terra": o resumo numa linha, os capins em grupos (só os que têm capim) e o que saber antes de usar.
/// </summary>
public sealed record QueCapimDto(string Resumo, IReadOnlyList<GrupoDeCapimDto> Grupos, IReadOnlyList<string> Avisos);

/// <summary>Um grupo: <c>combina</c>, <c>com_cuidado</c> ou <c>nao_combina</c>, com o título para a tela.</summary>
public sealed record GrupoDeCapimDto(string Codigo, string Titulo, IReadOnlyList<CapimComMotivoDto> Capins);

/// <summary>Um capim e por que ele está no grupo.</summary>
public sealed record CapimComMotivoDto(string Nome, string Motivo);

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
