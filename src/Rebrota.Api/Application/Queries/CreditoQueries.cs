using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>Crédito rural da fazenda, com a escolha do produtor (<c>perfil</c> e <c>objetivo</c>, como no endereço do protótipo; o que não existe é ignorado).</summary>
public sealed record CreditoQuery(string? Perfil, string? Objetivo) : IRequest<BaseResult<CreditoDto>>;

/// <summary>Um relatório do CAR aceito na fazenda (de outra fazenda ou tirado: 404).</summary>
public sealed record RelatorioCarDaFazendaQuery(long EnvioId) : IRequest<BaseResult<RelatorioCarDaFazendaDto>>;

/// <summary>O que um agente de crédito autorizado abriu dos dados da fazenda (de outra fazenda ou ainda não aceito: 404).</summary>
public sealed record AberturasDosDadosQuery(long AutorizacaoId) : IRequest<BaseResult<AberturasDosDadosDto>>;

/// <summary>Um relatório do CAR mandado à pessoa, esperando a resposta dela (o sino).</summary>
public sealed record RelatorioCarParaResponderQuery(long EnvioId) : IRequest<BaseResult<RelatorioCarParaResponderDto>>;

/// <summary>Um pedido de dados de um agente de crédito, esperando a resposta da pessoa (o sino).</summary>
public sealed record PedidoDeDadosParaResponderQuery(long PedidoId) : IRequest<BaseResult<PedidoDeDadosParaResponderDto>>;
