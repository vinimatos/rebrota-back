using System.Text.Json.Nodes;
using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Queries;

/// <summary>O mapa de "Meus pastos": cada área pintada pela situação, as represas e a legenda.</summary>
public sealed record MapaDosPastosQuery : IRequest<BaseResult<JsonObject>>;

/// <summary>"O que mudou" entre duas fotos (datas no formato aaaa-mm-dd; sem nada, a última foto boa × a anterior).</summary>
public sealed record MudouQuery(DateOnly? De, DateOnly? Ate, AtalhoComparacao? Atalho, string? Ver) : IRequest<BaseResult<MudouDto>>;

/// <summary>"Nomes dos pastos" (área marcada: a que veio do "Mudar nome" do cartão).</summary>
public sealed record NomesQuery(Guid? Area) : IRequest<BaseResult<NomesDto>>;

/// <summary>"Medir": os pastos de hoje só de referência; nada é gravado.</summary>
public sealed record MedirQuery : IRequest<BaseResult<JsonObject>>;
