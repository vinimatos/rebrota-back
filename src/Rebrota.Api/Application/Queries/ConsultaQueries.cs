using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A consulta por CAR, com "Minhas consultas" buscadas por município ou número (<paramref name="Busca"/>) e o filtro.</summary>
public sealed record ConsultasQuery(string? Busca, string? Filtro) : IRequest<BaseResult<ConsultasDto>>;

/// <summary>Um ponto marcado na consulta pela localização (de quem marcou; o administrador também abre).</summary>
public sealed record PontoDaConsultaQuery(Guid LocalId) : IRequest<BaseResult<PontoDaConsultaDto>>;

/// <summary>O relatório de uma consulta (de quem consultou; o administrador e o suporte também abrem).</summary>
public sealed record RelatorioDaConsultaQuery(Guid ConsultaId) : IRequest<BaseResult<RelatorioDaConsultaDto>>;

/// <summary>A foto de uma anotação da visita: quem fez a consulta e o administrador.</summary>
public sealed record FotoDaNotaQuery(Guid ConsultaId, long NotaId) : IRequest<BaseResult<ArquivoDto>>;

/// <summary>"Fazendas que autorizaram" (só o agente de crédito).</summary>
public sealed record FazendasQueAutorizaramQuery : IRequest<BaseResult<FazendasQueAutorizaramDto>>;

/// <summary>O retrato da fazenda pela autorização (o agente dela, valendo; o administrador abre qualquer uma aceita).</summary>
public sealed record RetratoDaFazendaQuery(long AutorizacaoId) : IRequest<BaseResult<RetratoDaFazendaDto>>;
