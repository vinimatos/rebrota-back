using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>A pesagem do animal: o peso (como digitado), o dia, como pesou, a pesagem que corrige (nula: nova) e o código do formulário.</summary>
public sealed record PesarAnimalRequest(string? Peso, DateOnly? Data, MetodoPesagem? Metodo, long? Corrige, Guid? Envio);

/// <summary>O cadastro do animal: brinco, sexo, raça, nascimento e o lote em que está.</summary>
public sealed record EditarAnimalRequest(string? Brinco, SexoAnimal? Sexo, string? Raca, DateOnly? Nascimento, Guid? LoteId);

/// <summary>Por que o animal saiu e em que dia.</summary>
public sealed record TirarAnimalRequest(SaidaAnimal? Saida, DateOnly? SaiuEm);
