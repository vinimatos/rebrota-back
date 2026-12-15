using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>Melhorias e obras.</summary>
public sealed record MelhoriasQuery : IRequest<BaseResult<MelhoriasDto>>;

/// <summary>Planejar melhoria (o tipo pelo código do banco; a represa da limpeza).</summary>
public sealed record NovaMelhoriaQuery(string? Tipo, Guid? Represa) : IRequest<BaseResult<NovaMelhoriaDto>>;

/// <summary>A ficha da obra (com o item do material para o orçamento, quando vem do "Pôr no orçamento").</summary>
public sealed record FichaDaMelhoriaQuery(long Melhoria, string? Material, string? Quantidade, string? Unidade) : IRequest<BaseResult<FichaDaMelhoriaDto>>;

/// <summary>Uma foto da obra.</summary>
public sealed record FotoDaMelhoriaQuery(long Melhoria, long Foto) : IRequest<BaseResult<ArquivoDto>>;

/// <summary>A planta da obra: a situação da leitura, a leitura, a conferência do servidor e as peças para o mapa.</summary>
public sealed record PlantaDaObraQuery(long Melhoria) : IRequest<BaseResult<PlantaDaObraDto>>;

/// <summary>O arquivo da planta (foto ou PDF) como foi mandado.</summary>
public sealed record ArquivoDaPlantaQuery(long Melhoria) : IRequest<BaseResult<ArquivoDto>>;
