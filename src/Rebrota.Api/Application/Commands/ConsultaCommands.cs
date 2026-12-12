using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>Consultar o CAR pelo número; <paramref name="DeNovo"/>: não reaproveita a consulta das últimas horas.</summary>
public sealed record ConsultarCarCommand(string? Numero, bool DeNovo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// O ponto marcado na fazenda (botão GPS, com sinal na hora ou guardado sem sinal e enviado depois com o mesmo
/// <paramref name="Envio"/>): latitude e longitude com ponto decimal, precisão em metros, a hora do GPS em milissegundos e uma nota.
/// </summary>
public sealed record MarcarPontoCommand(string? Lat, string? Lon, string? Precisao, string? MarcadoEm, string? Nota, Guid Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Buscar de novo o CAR do ponto (o SICAR estava fora do ar ou passou do limite por hora).</summary>
public sealed record BuscarPontoDeNovoCommand(Guid LocalId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Escolher um dos CARs achados em volta do ponto: faz a consulta dele.</summary>
public sealed record EscolherCarDoPontoCommand(Guid LocalId, string? Codigo) : IRequest<BaseResult<AvisoDto>>;
