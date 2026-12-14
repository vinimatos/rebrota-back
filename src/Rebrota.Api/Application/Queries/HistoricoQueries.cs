using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>O calendário da seca: as etapas do ano com as datas da chuva da fazenda e como ela está em cada uma.</summary>
public sealed record CalendarioQuery : IRequest<BaseResult<CalendarioDto>>;

/// <summary>O histórico do clima: o ano (o mais novo, sem pedido) e o mês (nulo: o ano inteiro).</summary>
public sealed record HistoricoClimaQuery(int? Ano, int? Mes) : IRequest<BaseResult<HistoricoClimaDto>>;

/// <summary>As atividades da fazenda, com os filtros: o período ("tudo", "30d", "3m", "12m" ou um ano), a categoria, o tipo e a página.</summary>
public sealed record AtividadesQuery(string? Periodo, string? Categoria, string? Tipo, int? Pagina) : IRequest<BaseResult<AtividadesDto>>;

/// <summary>As notificações da pessoa (sino), com os relatórios do CAR e os pedidos de dados esperando a resposta.</summary>
public sealed record NotificacoesQuery : IRequest<BaseResult<NotificacoesDto>>;

/// <summary>O número do sino e a notificação mais nova que a pessoa vê, sem a lista (o app pergunta a cada poucos minutos).</summary>
public sealed record SinoQuery : IRequest<BaseResult<SinoDto>>;
