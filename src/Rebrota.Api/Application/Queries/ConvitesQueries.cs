using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A tela "Convidar fazendeiros" de quem entrou.</summary>
public sealed record ConvitesQuery : IRequest<BaseResult<ConvitesDto>>;
