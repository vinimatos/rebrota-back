using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>Lança a chuva do pluviômetro (os milímetros como digitados). Lançar de novo o mesmo dia corrige o valor.</summary>
public sealed record LancarChuvaCommand(string? Mm, DateOnly? Data) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Apaga o lançamento do pluviômetro de um dia (no dia volta a valer o satélite, se houver).</summary>
public sealed record ApagarChuvaCommand(DateOnly Data) : IRequest<BaseResult<AvisoDto>>;
