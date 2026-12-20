using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A tela de cadastrar a fazenda pelo CAR (só o produtor).</summary>
public sealed record CadastroDaFazendaQuery : IRequest<BaseResult<CadastroDaFazendaDto>>;

/// <summary>As criações para marcar em "Criar meu acesso" (sem login: quem chega ainda não tem conta).</summary>
public sealed record CriacoesDoCadastroQuery : IRequest<BaseResult<IReadOnlyList<CriacaoParaMarcarDto>>>;
