using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Lança (<c>Lancamento</c> nulo, com <c>Envio</c>) ou corrige no lugar (com a <c>Versao</c> que abriu) o leite do dia do
/// lote: os litros e os animais ordenhados, como digitados. Um leite por lote e por dia.
/// </summary>
public sealed record LeiteCommand(Guid LoteId, long? Lancamento, DateOnly? Data, string? Litros, string? Animais, Guid? Envio, DateTimeOffset? Versao)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui o leite lançado (sai das contas, fica guardado).</summary>
public sealed record ExcluirLeiteCommand(Guid LoteId, long Lancamento) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Lança (<c>Venda</c> nula, com <c>Envio</c>) ou corrige (com a <c>Versao</c>) uma venda do leite: litros e valor como digitados.</summary>
public sealed record VendaLeiteCommand(long? Venda, DateOnly? Data, string? Litros, string? Valor, string? Comprador, Guid? Envio, DateTimeOffset? Versao)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui a venda do leite (sai das contas, fica guardada).</summary>
public sealed record ExcluirVendaLeiteCommand(long Venda) : IRequest<BaseResult<AvisoDto>>;
