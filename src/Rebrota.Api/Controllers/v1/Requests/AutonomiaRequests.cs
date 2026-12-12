namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>A medida do capim de um pasto (kg de capim seco por tarefa, como digitado) e a data da conta aberta (<c>ate</c>), para a volta.</summary>
public sealed record MedidaDaLotacaoRequest(Guid? Pasto, string? Kg, DateOnly? Data, string? Observacao, Guid? Envio, DateOnly? Ate);
