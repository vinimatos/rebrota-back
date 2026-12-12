using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A área técnica: as fazendas, os donos, as divisões esperando e as tentativas de cerca.</summary>
public sealed record FazendasDaAdminQuery : IRequest<BaseResult<FazendasDaAdminDto>>;

/// <summary>Os acessos e os pedidos de acesso.</summary>
public sealed record AcessosDaAdminQuery : IRequest<BaseResult<AcessosDaAdminDto>>;

/// <summary>As execuções do job do satélite (<paramref name="Pagina"/> começa em 1).</summary>
public sealed record ProcessamentosQuery(int Pagina) : IRequest<BaseResult<ProcessamentosDto>>;
