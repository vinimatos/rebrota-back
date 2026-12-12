using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>As fazendas de quem entrou: o produtor vê as dele e as em que é da equipe; o administrador, todas.</summary>
public sealed record ListarFazendasQuery : IRequest<BaseResult<IReadOnlyList<FazendaResumoDto>>>;

/// <summary>A fazenda da rota (já conferida pelo [AcessoFazenda]) e o que a pessoa pode fazer nela.</summary>
public sealed record ObterFazendaQuery : IRequest<BaseResult<FazendaDto>>;

/// <summary>"Meus pastos": a situação de cada área (sem as represas), o que pede mais atenção primeiro.</summary>
public sealed record ListarPastosQuery : IRequest<BaseResult<PastosDto>>;

/// <summary>O Início da fazenda: visão geral, painel, o que merece atenção, pastos, água, chuva, rebanho e mercado.</summary>
public sealed record InicioQuery : IRequest<BaseResult<InicioDto>>;

/// <summary>
/// As telas que o celular guarda de antemão para abrirem na roça sem sinal (o <c>TelasSemSinal</c> do protótipo), cada
/// uma com a rota da API que traz os dados dela.
/// </summary>
public sealed record SemSinalQuery : IRequest<BaseResult<SemSinalDto>>;
