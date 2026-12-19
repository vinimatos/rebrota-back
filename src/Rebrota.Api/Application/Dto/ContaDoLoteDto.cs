namespace Rebrota.Api.Application.Dto;

/// <summary>Os números da conta do lote como o produtor digita ("100.000", "0,8"); em branco, não informado.</summary>
public sealed record CamposDaContaDto(string? Valor, string? Animais, string? Peso, string? MetaRecria, string? MetaVenda, string? GanhoRecria,
    string? GanhoEngorda, string? Suplemento, string? CustoMes);

/// <summary>
/// A compra e as metas do lote de corte: o que vem preenchido (a conta gravada; na primeira vez, o lote e as metas
/// padrão, ou os números da calculadora), a data da entrada, a versão (para a correção) e as ajudas dos campos. Sem ganho
/// medido nas pesagens, o ganho fica entre os campos principais (<see cref="GanhoNoPrincipal"/>).
/// </summary>
public sealed record ContaDoLoteFormDto(string Lote, DateOnly Hoje, decimal KgPorArroba, bool Primeira, CamposDaContaDto Campos, DateOnly? Data,
    DateTimeOffset? Versao, bool GanhoNoPrincipal, string AjudaGanho, string AjudaPeso, string AjudaSuplemento, decimal SuplementoDia);

/// <summary>Uma categoria que se compra, para a lista (o código como o banco grava).</summary>
public sealed record CategoriaDaCompraDto(string Codigo, string Nome);

/// <summary>
/// A resposta de "É uma boa compra?": o título (o veredito ou a arroba que empata), o selo, o lucro ou prejuízo com a
/// arroba usada, até quanto pagar por cabeça (<see cref="NemDeGraca"/>: nem de graça compensa), o equilíbrio e o
/// detalhe (fases, faixa, custos, de onde veio cada número e como funciona).
/// </summary>
public sealed record RespostaDaCompraDto(string Titulo, string? Situacao, SeloDto? Selo, string? Manchete, string? ComAArroba, string? SemArroba,
    string? PrecoMaximo, bool NemDeGraca, string? PrecoMaximoAjuda, string? Equilibrio, IReadOnlyList<string> Fases, string Faixa,
    IReadOnlyList<RotuloValorDto> Custos, IReadOnlyList<string> DeOndeVeio, string ComoFunciona);

/// <summary>
/// "É uma boa compra?" (não grava nada): as categorias, a lida, os campos como vieram (com a meta de venda e, antes de
/// mexer, a da recria padrão), as ajudas (o ganho dos lotes, o custo dos custos fixos, a arroba de hoje), o que falta, os
/// erros do que foi escrito errado (o vazio só "falta", sem vermelho), a resposta e o link para cadastrar o lote.
/// <see cref="SemGanho"/>: está tudo preenchido, mas a conta não sai (o ganho não chega à meta). <see cref="ArrobaHoje"/>:
/// o preço da arroba de hoje na praça mais perto (o exemplo do campo), nulo sem cotação.
/// </summary>
public sealed record CompraDto(
    IReadOnlyList<CategoriaDaCompraDto> Categorias,
    string Categoria,
    decimal KgPorArroba,
    IReadOnlyDictionary<string, string?> Campos,
    string AjudaGanho,
    string? AjudaCusto,
    string AjudaArroba,
    decimal? ArrobaHoje,
    string AjudaPeso,
    bool Enviado,
    IReadOnlyList<string> Faltam,
    string? FraseFalta,
    IReadOnlyDictionary<string, string> Erros,
    bool SemGanho,
    RespostaDaCompraDto? Resposta,
    string? LinkCadastrar,
    DateOnly Hoje,
    string Fazenda,
    bool SoLeitura,
    string? EmNomeDe);
