using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Lança (<c>Movimento</c> nulo, com <c>Envio</c>) ou corrige no lugar (com a <c>Versao</c>) um lançamento do estoque.
/// Compra: o tipo e o nome são livres, com o valor. Saída e contagem: o produto vem da lista ("tipo|nome").
/// </summary>
/// <c>Sacos</c> e <c>KgSaco</c>: a compra em sacos, no lugar de <c>Kg</c>. <c>VenceEm</c>: a validade da compra (opcional).
public sealed record MovimentoEstoqueCommand(TipoMovimento Tipo, long? Movimento, TipoSuplemento? TipoProduto, string? Nome, string? Produto, string? Kg,
    string? Valor, MotivoSaida? Motivo, string? Descricao, DateOnly? Data, Guid? Envio, DateTimeOffset? Versao, string? Sacos = null,
    string? KgSaco = null, DateOnly? VenceEm = null) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui o lançamento (sai da conta, fica guardado).</summary>
public sealed record ExcluirMovimentoEstoqueCommand(TipoMovimento Tipo, long Movimento) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Define (ou muda) o estoque mínimo de um produto do estoque.</summary>
public sealed record DefinirMinimoCommand(string? Produto, string? Kg) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira o estoque mínimo de um produto (fica guardado).</summary>
public sealed record TirarMinimoCommand(string? Produto) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Guarda uma reserva no campo (palma ou capineira): o nome, o pasto e as toneladas estimadas.</summary>
public sealed record NovaReservaCommand(TipoReserva? Tipo, string? Nome, Guid? Area, string? Toneladas, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Registra um corte da reserva: sai do campo e entra no estoque.</summary>
public sealed record CortarReservaCommand(long Reserva, string? Kg, DateOnly? Data, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Nova estimativa do que tem no campo (troca a anterior).</summary>
public sealed record EstimarReservaCommand(long Reserva, string? Toneladas) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira a reserva da lista (o que já foi cortado continua no estoque).</summary>
public sealed record TirarReservaCommand(long Reserva) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Receber também por e-mail" os avisos do estoque: o pedido é da pessoa, para esta fazenda.</summary>
public sealed record PedirAvisosDoEstoqueCommand : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Parar os e-mails" dos avisos do estoque (no sino, continuam).</summary>
public sealed record PararAvisosDoEstoqueCommand : IRequest<BaseResult<AvisoDto>>;
