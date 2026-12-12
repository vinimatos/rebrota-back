using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>O painel de suporte.</summary>
public sealed record PainelDoSuporteQuery : IRequest<BaseResult<PainelDoSuporteDto>>;

/// <summary>Um acesso visto pelo suporte.</summary>
public sealed record AcessoDoSuporteQuery(Guid Id) : IRequest<BaseResult<AcessoDoSuporteDto>>;

/// <summary>A trilha das ações do suporte.</summary>
public sealed record TrilhaDoSuporteQuery(int Pagina) : IRequest<BaseResult<TrilhaDoSuporteDto>>;

/// <summary>O andamento dos primeiros passos de cada fazenda.</summary>
public sealed record PrimeirosPassosDoSuporteQuery : IRequest<BaseResult<PrimeirosPassosDoSuporteDto>>;
