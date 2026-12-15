namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>A medida do capim de um pasto (kg de capim seco por tarefa, como digitado) e a data da conta aberta (<c>ate</c>), para a volta.</summary>
/// <summary>
/// A medida do capim de um pasto. Do produtor: <paramref name="Altura"/> (rente_ao_chao, tornozelo, canela, joelho, cintura),
/// <paramref name="Cobertura"/> (pouca, metade, quase_toda) e <paramref name="Estado"/> (verde, meio_seco, seco). Do técnico:
/// <paramref name="Kg"/>, os kg de capim seco por tarefa como foram digitados ("1.200"); com ele, a altura não é pedida.
/// </summary>
public sealed record MedidaDaLotacaoRequest(Guid? Pasto, string? Kg, DateOnly? Data, string? Observacao, Guid? Envio, DateOnly? Ate,
    string? Altura = null, string? Cobertura = null, string? Estado = null);
