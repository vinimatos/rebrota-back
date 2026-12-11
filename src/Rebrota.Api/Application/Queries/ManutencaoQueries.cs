using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A manutenção da fazenda: as estruturas no mapa e na lista.</summary>
public sealed record ManutencaoQuery : IRequest<BaseResult<ManutencaoDto>>;

/// <summary>Cadastrar estrutura.</summary>
public sealed record EstruturaFormQuery : IRequest<BaseResult<EstruturaFormDto>>;

/// <summary>A ficha da estrutura (<see cref="Nova"/>: acabou de ser cadastrada).</summary>
public sealed record FichaDaEstruturaQuery(long Estrutura, bool Nova) : IRequest<BaseResult<FichaDaEstruturaDto>>;

/// <summary>A foto de um problema, reparo ou revisão da estrutura.</summary>
public sealed record FotoDaOcorrenciaQuery(long Estrutura, long Ocorrencia) : IRequest<BaseResult<ArquivoDto>>;

/// <summary>Os equipamentos da fazenda.</summary>
public sealed record EquipamentosQuery : IRequest<BaseResult<EquipamentosDto>>;
