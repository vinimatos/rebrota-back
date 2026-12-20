namespace Rebrota.Api.Application.Dto;

/// <summary>Uma linha da tabela do custo da arroba ganha: o ganho por dia e o custo em cada dose, já escritos (a do produtor em destaque).</summary>
public sealed record LinhaDoCustoDaArrobaDto(string Ganho, string CustoArroba, string? CustoArrobaOutra, bool DoProdutor);

/// <summary>
/// A resposta de "O suplemento se paga?": o custo por dia (o título) e por mês com o consumo, o ganho a mais que paga
/// esse custo com a arroba usada, o veredito (com o selo), a outra dose e o detalhe (o custo da arroba ganha, a tabela
/// e como funciona).
/// </summary>
public sealed record RespostaDoSuplementoDto(string CustoDia, string CustoMesEConsumo, bool? SePaga, SeloDto? Selo, string? SePagaCom, string? DoQueSoSal,
    string? SemArroba, string? Veredito, string? Comparacao, string? CustoArroba, string TabelaTitulo, string TabelaGanho, string DoseTitulo,
    string? OutraTitulo, IReadOnlyList<LinhaDoCustoDaArrobaDto> Tabela, string TabelaNota, string PastoRapado, string ComoSaber, string ComoFunciona);

/// <summary>
/// "O suplemento se paga?" (não grava nada): os campos como vieram (preenchidos na primeira vez com o lote ou o estoque e
/// o rebanho), de onde vieram os números, as ajudas (consumo, arroba de hoje), o que falta, os erros do que foi escrito
/// errado e a resposta. <see cref="Lote"/>: o lote de onde a tela foi aberta (nulo: da fazenda).
/// </summary>
public sealed record SuplementoQuePagaDto(Guid? Lote, string? LoteNome, IReadOnlyDictionary<string, string?> Campos, string? Origem, string AjudaConsumo,
    string AjudaArroba, string? ExemploArroba, bool Enviado, IReadOnlyList<string> Faltam, string? FraseFalta, IReadOnlyDictionary<string, string> Erros,
    RespostaDoSuplementoDto? Resposta, DateOnly Hoje, string Fazenda, bool SoLeitura, string? EmNomeDe);
