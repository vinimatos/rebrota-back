using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Pesa o animal (o peso como digitado; o reenvio do celular não grava de novo) ou corrige uma pesagem
/// (<c>Corrige</c>: a antiga fica guardada e sai das contas).
/// </summary>
public sealed record PesarAnimalCommand(Guid AnimalId, string? Peso, DateOnly? Data, MetodoPesagem? Metodo, long? Corrige, Guid? Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Corrige o cadastro do animal: brinco, sexo, raça, nascimento e o lote.</summary>
public sealed record EditarAnimalCommand(Guid AnimalId, string? Brinco, SexoAnimal? Sexo, string? Raca, DateOnly? Nascimento, Guid? LoteId)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira o animal do cadastro (vendido, morreu, outro): as pesagens ficam guardadas.</summary>
public sealed record TirarAnimalCommand(Guid AnimalId, SaidaAnimal? Saida, DateOnly? SaiuEm) : IRequest<BaseResult<AvisoDto>>;
