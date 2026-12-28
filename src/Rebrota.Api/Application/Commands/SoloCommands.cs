using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Commands;

/// <summary>Como é a terra de um pasto. Responder de novo passa a valer no lugar da anterior, que fica no histórico.</summary>
public sealed record ResponderSoloCommand(Guid AreaId, RespostasDoSoloDto Respostas, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Guardar um exame de solo: o dia da coleta, os pastos em que vale (ids separados por vírgula), o laudo e os números, como digitados.</summary>
public sealed record GuardarExameSoloCommand(DateOnly? Data, string? Pastos, ExameDigitado Laudo, FotoEnviada? Arquivo, Guid? Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Excluir um exame guardado (fica no banco como excluído).</summary>
public sealed record ExcluirExameSoloCommand(long LaudoId) : IRequest<BaseResult<AvisoDto>>;
