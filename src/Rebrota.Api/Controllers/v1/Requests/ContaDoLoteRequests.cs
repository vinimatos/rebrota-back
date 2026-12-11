namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>
/// A compra e as metas do lote, como digitadas: o valor pago, quantos, o peso e o dia da entrada, as metas em arrobas e,
/// opcionais, o ganho por dia, o suplemento e o custo da fazenda. <c>envio</c> na primeira vez; <c>versao</c> ao corrigir.
/// </summary>
public sealed record ContaDoLoteRequest(string? Valor, string? Animais, string? Peso, DateOnly? Data, string? MetaRecria, string? MetaVenda,
    string? GanhoRecria, string? GanhoEngorda, string? Suplemento, string? CustoMes, Guid? Envio, DateTimeOffset? Versao);
