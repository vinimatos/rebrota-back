namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>A marca do documento: <c>tenho</c> ou <c>nao_preciso</c>.</summary>
public sealed record MarcarDocumentoRequest(string? Situacao);

/// <summary>Deixar um agente ver: o celular dele, as partes (chaves, ex.: <c>identificacao</c>) e o <c>envio</c>.</summary>
public sealed record AutorizarAgenteRequest(string? CelularAgente, List<string>? Partes, Guid? Envio);

/// <summary>A fazenda onde guardar o relatório do CAR.</summary>
public sealed record AceitarRelatorioCarRequest(Guid? FazendaId);

/// <summary>A fazenda e as partes (chaves) que o agente pode ver.</summary>
public sealed record AceitarPedidoDeDadosRequest(Guid? FazendaId, List<string>? Partes);
