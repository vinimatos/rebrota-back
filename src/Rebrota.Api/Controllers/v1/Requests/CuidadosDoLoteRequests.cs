using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>
/// Um tipo de "O que ele come": marcado ou não, nome, quanto come e preço por kg (como digitados) e o protocolo. A
/// quantidade vem por animal (<c>kg</c>) ou, com <c>peloLote</c>, pelo lote todo por dia (<c>quantidade</c>, em kg ou, com
/// <c>kgSaco</c>, em sacos). <c>temUreia</c>: "Tem ureia na mistura?" no sal mineral, no proteinado, no proteico energético e
/// na ração (nulo: "não sei"; nos outros tipos é ignorada).
/// </summary>
public sealed record ItemRacaoRequest(TipoSuplemento Tipo, bool Marcado, string? Nome, string? Kg, string? Preco, long? ProtocoloId, bool PeloLote = false,
    string? Quantidade = null, string? KgSaco = null, bool? TemUreia = null);

/// <summary>
/// "O que ele come": os itens, desde quando e o código do formulário (<c>envio</c>). <c>trocar</c>: o registro em uso que
/// esta troca encerra; <c>corrigir</c>: o registro que está sendo corrigido.
/// </summary>
public sealed record RacaoRequest(IReadOnlyList<ItemRacaoRequest>? Itens, DateOnly? Desde, Guid? Envio, long? Trocar, long? Corrigir);

/// <summary>A nota do corpo ("2.5"), o dia, quantos animais olhou (como digitado) e uma observação.</summary>
public sealed record EscoreRequest(string? Nota, DateOnly? Data, string? Animais, string? Observacao, Guid? Envio);

/// <summary>Onde o lote bebe hoje (<c>r:{id}</c> ou <c>e:{id}</c>, uma ou mais) e a reserva (ou <c>nenhuma</c>).</summary>
public sealed record AguaDoLoteRequest(IReadOnlyList<string>? Fontes, string? Reserva);

/// <summary>Quantos animais em cada nota da cor do olho, da 1 à 5 (como digitados), o dia e uma observação.</summary>
public sealed record FamachaRequest(IReadOnlyList<string?>? Notas, DateOnly? Data, string? Observacao, Guid? Envio);

/// <summary>Raça e, como digitados, a fase das fêmeas e o descarte (em branco: não informado).</summary>
public sealed record DetalheDoLoteRequest(string? Raca, string? Prenhes, string? Paridas, string? Vazias, string? Improdutivos, string? PesoAbate);

/// <summary>O animal novo: brinco, sexo, raça, nascimento (opcionais, fora o brinco) e o código do formulário.</summary>
public sealed record AnimalRequest(string? Brinco, SexoAnimal? Sexo, string? Raca, DateOnly? Nascimento, Guid? Envio);

/// <summary>O dia dos animais pesados cuja média vira a pesagem do lote.</summary>
public sealed record MediaDosAnimaisRequest(DateOnly? Dia);

/// <summary>
/// A resposta de um toque sobre a comida do lote: a <c>resposta</c> da opção escolhida e os números que a pergunta trouxe
/// (<c>suplementoId</c> da opção, <c>depoisDe</c> e <c>trocaId</c> da pergunta).
/// </summary>
public sealed record RespostaDaComidaRequest(string? Resposta, long? SuplementoId, long? DepoisDe, long? TrocaId);
