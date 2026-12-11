using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A tela Água da fazenda da rota.</summary>
public sealed record AguaQuery : IRequest<BaseResult<AguaDto>>;

/// <summary>O formulário de represa nova (pastos, mapa e o código do envio).</summary>
public sealed record NovaRepresaQuery : IRequest<BaseResult<NovaRepresaDto>>;

/// <summary>"Marcar no mapa" de uma represa cadastrada pelo produtor (a do satélite responde 404).</summary>
public sealed record MarcarRepresaQuery(Guid RepresaId) : IRequest<BaseResult<MarcarRepresaDto>>;

/// <summary>As análises de qualidade da água.</summary>
public sealed record QualidadeAguaQuery : IRequest<BaseResult<QualidadeAguaDto>>;

/// <summary>"Mapa para enviar": a fazenda como está dividida hoje.</summary>
public sealed record MapaParaEnviarQuery : IRequest<BaseResult<MapaParaEnviarDto>>;
