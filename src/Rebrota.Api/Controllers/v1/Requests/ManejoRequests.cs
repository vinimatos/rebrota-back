using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Um protocolo: o nome, a fase, o mínimo e o máximo de cada semana (como digitados), o código do formulário ou a versão (correção).</summary>
public sealed record ProtocoloRequest(string? Nome, FaseProtocolo? Fase, IReadOnlyList<string?>? Minimo, IReadOnlyList<string?>? Maximo, Guid? Envio,
    DateTimeOffset? Versao);
