namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>O começo e o fim da estação de monta e o código do formulário.</summary>
public sealed record EstacaoRequest(DateOnly? Inicio, DateOnly? Fim, Guid? Envio);

/// <summary>O diagnóstico de prenhez: o lote, o dia e, como digitados, quantas examinou, quantas prenhes e o terço (opcional).</summary>
public sealed record DiagnosticoRequest(Guid? Lote, DateOnly? Data, string? Examinadas, string? Prenhes, string? Cedo, string? Meio, string? Tarde, Guid? Envio);
