using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Um caminho do comparador (vender hoje, segurar no pasto, confinar): o título, se é o que deixa mais dinheiro e as linhas (a primeira à vista).</summary>
public sealed record CaminhoDto(OpcaoComparada Opcao, string Titulo, bool Melhor, IReadOnlyList<string> Linhas, string? LinkPlanejar);

/// <summary>
/// Uma linha da conta inteira: o rótulo e o valor já escritos. <see cref="Destaque"/>: a linha do total;
/// <see cref="Positivo"/>: o sinal do resultado (verde ou vermelho; nulo: não é resultado).
/// </summary>
public sealed record LinhaDaContaDto(string Rotulo, string Valor, bool Destaque = false, bool? Positivo = null);

/// <summary>Um cenário de preço da arroba no curral: o nome, o preço, o resultado por cabeça e do lote, já escritos.</summary>
public sealed record CenarioDaContaDto(string Nome, string PrecoArroba, string ResultadoCabeca, bool CabecaPositivo, string ResultadoLote, bool LotePositivo);

/// <summary>Uma parte da conta inteira: o título, as linhas, o texto quando não há conta e, no curral, os cenários e os avisos.</summary>
public sealed record SecaoDaContaDto(string Titulo, IReadOnlyList<LinhaDaContaDto> Linhas, string? Texto = null, string? CenariosTitulo = null,
    IReadOnlyList<CenarioDaContaDto>? Cenarios = null, IReadOnlyList<string>? Avisos = null);

/// <summary>
/// "Vender, segurar ou confinar?" pronto para a tela: a conclusão (o título, a resposta e o resto atrás do "Ver mais"), o
/// preço usado, os três caminhos e a conta inteira para o técnico (recolhida). Serve à ficha do lote, ao confinamento e
/// ao Mercado.
/// </summary>
public sealed record ComparacaoDto(string Conclusao, string Resposta, IReadOnlyList<string> MaisDaConclusao, string? PrecoUsado, OpcaoComparada Melhor,
    IReadOnlyList<CaminhoDto> Caminhos, string ContaTitulo, IReadOnlyList<SecaoDaContaDto> Conta);
