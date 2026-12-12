using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Queries;

/// <summary>A saúde do rebanho: as próximas doses, os remédios guardados e os últimos registros.</summary>
public sealed record SaudeQuery : IRequest<BaseResult<SaudeDto>>;

/// <summary>Lançar na saúde: o que vem preenchido (o lote de onde veio, o tipo e o produto de uma dose marcada).</summary>
public sealed record RegistroSaudeQuery(Guid? Lote, TipoSaude? Tipo, string? Produto) : IRequest<BaseResult<RegistroSaudeDto>>;

/// <summary>Guardar um remédio: o que o formulário precisa.</summary>
public sealed record RemedioQuery : IRequest<BaseResult<RemedioFormDto>>;
