using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Um custo fixo: o tipo, a descrição, o valor por mês (texto), o mês ("2026-11") e se repete todo mês.</summary>
public sealed record CustoFixoRequest(CategoriaCusto? Categoria, string? Descricao, string? Valor, string? Mes, bool? TodoMes, Guid? Envio, DateTimeOffset? Versao);

/// <summary>Uma despesa (ver <see cref="Application.Commands.DespesaCommand"/>).</summary>
public sealed record DespesaRequest(CategoriaDespesa? Categoria, string? Descricao, string? Valor, DateOnly? Data, Guid? Lote, Guid? Engorda, long? Obra,
    string? Dias, string? ValorDiaria, long? Estrutura, bool OutroGasto, long? Parecida, string? EscolhaCompra, Guid? Envio, DateTimeOffset? Versao);

/// <summary>A ida à fazenda (ver <see cref="Application.Commands.DeslocamentoCommand"/>).</summary>
public sealed record DeslocamentoRequest(DateOnly? Data, string? Valor, long? Caminho, string? Origem, string? KmIda, bool SalvarCaminho, MeioDaViagem? Meio,
    long? Veiculo, bool SoIda, string? Consumo, Combustivel? Combustivel, string? PrecoLitro, string? Desgaste, string? Pedagio, string? Alimentacao,
    string? Descricao, Guid? Envio, DateTimeOffset? Versao);

/// <summary>Um caminho da ida à fazenda: de onde sai e os km de ida (texto).</summary>
public sealed record CaminhoRequest(string? Origem, string? KmIda);

/// <summary>Tirar da lista (falso) ou pôr de volta (verdadeiro).</summary>
public sealed record CaminhoNaListaRequest(bool Ativo);
