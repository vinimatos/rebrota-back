using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// "Isso bate?" de uma área: <c>bate</c>, <c>nao_bate</c> ou <c>nao_sei</c>. Um por pessoa, área e dia: responder de
/// novo no mesmo dia troca a resposta (o reenvio do celular sem sinal não duplica).
/// </summary>
public sealed record ResponderRetornoCommand(Guid AreaId, string? Resposta) : IRequest<BaseResult<RetornoDto>>;

/// <summary>Comentário e foto (ambos opcionais) no retorno que a pessoa acabou de dar.</summary>
public sealed record ComentarRetornoCommand(Guid AreaId, long RetornoId, string? Comentario, string? TipoDaFoto, byte[]? Foto, long TamanhoDaFoto)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Troca o nome de um ou de todos os pastos (área → nome novo; o nome original fica guardado).</summary>
public sealed record RenomearPastosCommand(IReadOnlyDictionary<Guid, string?> Nomes) : IRequest<BaseResult<AvisoDto>>;
