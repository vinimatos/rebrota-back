using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Cadastra (<c>Protocolo</c> nulo, com <c>Envio</c>) ou corrige (com a <c>Versao</c>) um protocolo de adaptação: o nome, a
/// fase e uma linha por semana (mínimo e máximo em % do peso vivo, como digitados; o máximo vazio vale o mínimo).
/// </summary>
public sealed record ProtocoloCommand(long? Protocolo, string? Nome, FaseProtocolo? Fase, IReadOnlyList<string?>? Minimo, IReadOnlyList<string?>? Maximo,
    Guid? Envio, DateTimeOffset? Versao) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui o protocolo (só se nenhum lote usou; o antes fica no histórico).</summary>
public sealed record ExcluirProtocoloCommand(long Protocolo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Usar este modelo": copia o modelo do catálogo para a fazenda.</summary>
public sealed record UsarModeloCommand(long Modelo) : IRequest<BaseResult<AvisoDto>>;
