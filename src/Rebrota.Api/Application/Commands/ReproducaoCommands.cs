using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>Marca a estação de monta (<c>Envio</c>: o reenvio não marca outra) ou corrige as datas de uma (<c>Corrigir</c>).</summary>
public sealed record EstacaoCommand(DateOnly? Inicio, DateOnly? Fim, Guid? Envio, long? Corrigir) : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// Lança o diagnóstico de prenhez de um lote: o dia, quantas examinou e quantas estão prenhes e, se o veterinário disser,
/// quantas emprenharam no começo, no meio e no fim da estação (como digitados).
/// </summary>
public sealed record DiagnosticoCommand(Guid? Lote, DateOnly? Data, string? Examinadas, string? Prenhes, string? Cedo, string? Meio, string? Tarde,
    Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exame lançado por engano: sai da conta e fica guardado.</summary>
public sealed record AnularExameCommand(long ExameId) : IRequest<BaseResult<AvisoDto>>;
