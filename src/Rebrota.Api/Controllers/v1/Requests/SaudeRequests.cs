using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Um registro de saúde: lote, tipo, produto, dose, animais e custo (como digitados), dia, próxima dose, carência, observação e o código do formulário.</summary>
public sealed record RegistroSaudeRequest(Guid? Lote, TipoSaude? Tipo, string? Produto, string? Dose, string? Animais, string? Custo, DateOnly? Data,
    DateOnly? ProximaDose, string? Carencia, string? Observacao, Guid? Envio);

/// <summary>Um remédio guardado: o nome, a quantidade como o produtor diz ("2 frascos"), a validade e o código do formulário.</summary>
public sealed record RemedioRequest(string? Nome, string? Quantidade, DateOnly? Validade, Guid? Envio);
