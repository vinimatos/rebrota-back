using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>Lança (<see cref="Custo"/> nulo, com o <see cref="Envio"/>) ou corrige (com a <see cref="Versao"/>) um custo fixo. Mês "2026-11".</summary>
public sealed record CustoFixoCommand(long? Custo, CategoriaCusto? Categoria, string? Descricao, string? Valor, string? Mes, bool TodoMes, Guid? Envio,
    DateTimeOffset? Versao) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Para o custo que se repete: vale até este mês.</summary>
public sealed record PararCustoFixoCommand(long Custo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui o custo fixo (sai dos totais, fica guardado).</summary>
public sealed record ExcluirCustoFixoCommand(long Custo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// Lança ou corrige uma despesa. Nova de diárias: <see cref="Dias"/> e <see cref="ValorDiaria"/> dão o valor. Antes de
/// lançar confere se o gasto já está nas contas: <see cref="OutroGasto"/> diz que o custo parecido de outra tela não é
/// este; na compra da <see cref="Estrutura"/>, <see cref="EscolhaCompra"/> "ligar" (à <see cref="Parecida"/>) ou "nova".
/// </summary>
public sealed record DespesaCommand(long? Despesa, CategoriaDespesa? Categoria, string? Descricao, string? Valor, DateOnly? Data, Guid? Lote, Guid? Engorda,
    long? Obra, string? Dias, string? ValorDiaria, long? Estrutura, bool OutroGasto, long? Parecida, string? EscolhaCompra, Guid? Envio, DateTimeOffset? Versao)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui a despesa ou a ida à fazenda (sai dos totais, fica guardada).</summary>
public sealed record ExcluirDespesaCommand(long Despesa, bool Deslocamento) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Lança ou corrige a ida à fazenda. <see cref="Caminho"/> 0 ou nulo: "Outro caminho" (de onde saiu e os km).</summary>
public sealed record DeslocamentoCommand(long? Despesa, DateOnly? Data, string? Valor, long? Caminho, string? Origem, string? KmIda, bool SalvarCaminho,
    MeioDaViagem? Meio, long? Veiculo, bool SoIda, string? Consumo, Combustivel? Combustivel, string? PrecoLitro, string? Desgaste, string? Pedagio,
    string? Alimentacao, string? Descricao, Guid? Envio, DateTimeOffset? Versao) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Salva (<see cref="Caminho"/> nulo) ou corrige um caminho da ida à fazenda.</summary>
public sealed record CaminhoCommand(long? Caminho, string? Origem, string? KmIda) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira o caminho da lista ou o põe de volta.</summary>
public sealed record CaminhoNaListaCommand(long Caminho, bool Ativo) : IRequest<BaseResult<AvisoDto>>;
