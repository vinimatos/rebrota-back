using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// A medida do capim de um pasto: pela altura (altura, cobertura e estado, como o banco grava) ou, do técnico, os kg de capim
/// seco por tarefa (texto digitado; preenchido, vale ele). <paramref name="Ate"/> é a data da conta, para o link de volta.
/// </summary>
public sealed record MedirCapimDaLotacaoCommand(Guid? Pasto, string? Kg, DateOnly? Data, string? Observacao, Guid? Envio, DateOnly? Ate,
    string? Altura = null, string? Cobertura = null, string? Estado = null)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira da conta uma medida do capim lançada por engano (fica guardada).</summary>
public sealed record TirarMedidaDaLotacaoCommand(long Medida, DateOnly? Ate) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Guarda o cenário de agora: as premissas e o resumo do que a conta disse hoje.</summary>
public sealed record GuardarCenarioCommand(PremissasDoSimulador Premissas) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira um cenário guardado da lista.</summary>
public sealed record TirarCenarioCommand(long Cenario) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Quero receber avisos do mercado": o pedido é da pessoa, para esta fazenda.</summary>
public sealed record PedirAvisosDoMercadoCommand : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Parar os avisos": grava a data em que a pessoa parou (o pedido não se apaga).</summary>
public sealed record PararAvisosDoMercadoCommand : IRequest<BaseResult<AvisoDto>>;
