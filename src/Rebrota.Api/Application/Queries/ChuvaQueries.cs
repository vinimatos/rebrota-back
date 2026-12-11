using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A tela Chuva e clima: quanto choveu, a previsão, o começo do inverno e os lançamentos do pluviômetro.</summary>
public sealed record ChuvaQuery : IRequest<BaseResult<ChuvaDto>>;

/// <summary>O relatório de seca para crédito e seguro (os últimos 12 meses completos).</summary>
public sealed record RelatorioSecaQuery : IRequest<BaseResult<RelatorioSecaDto>>;
