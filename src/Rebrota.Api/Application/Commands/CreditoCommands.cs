using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>"Já tenho" (<c>tenho</c>) ou "Não preciso" (<c>nao_preciso</c>, só no documento de um caso) num documento do crédito.</summary>
public sealed record MarcarDocumentoCommand(string Documento, string? Situacao) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Desfaz a marca do documento.</summary>
public sealed record DesmarcarDocumentoCommand(string Documento) : IRequest<BaseResult<AvisoDto>>;

/// <summary>O dono deixa um agente de crédito ver os dados direto, pelo celular dele, nas partes escolhidas (chaves), por 90 dias.</summary>
public sealed record AutorizarAgenteCommand(string? CelularAgente, IReadOnlyList<string>? Partes, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>O dono tira a autorização: o agente deixa de ver na hora e a data fica guardada.</summary>
public sealed record TirarAutorizacaoCommand(long AutorizacaoId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>O dono tira o relatório do CAR da fazenda (só grava a data).</summary>
public sealed record TirarRelatorioCarCommand(long EnvioId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Aceita o relatório do CAR, guardando na fazenda escolhida (a de quem mandou pela fazenda já vem fixa).</summary>
public sealed record AceitarRelatorioCarCommand(long EnvioId, Guid? FazendaId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Recusa o relatório do CAR (só grava a data).</summary>
public sealed record RecusarRelatorioCarCommand(long EnvioId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Aceita o pedido de dados: a fazenda e as partes (chaves) que o agente pode ver, por 90 dias.</summary>
public sealed record AceitarPedidoDeDadosCommand(long PedidoId, Guid? FazendaId, IReadOnlyList<string>? Partes) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Recusa o pedido de dados.</summary>
public sealed record RecusarPedidoDeDadosCommand(long PedidoId) : IRequest<BaseResult<AvisoDto>>;
