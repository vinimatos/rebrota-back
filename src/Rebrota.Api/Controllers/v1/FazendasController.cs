using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1;

/// <summary>As fazendas e a tela "Meus pastos". Fazenda de outro responde 404.</summary>
[Route("api/v1/fazendas")]
public sealed class FazendasController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>As fazendas de quem entrou (dono ou equipe; o administrador vê todas).</summary>
    [HttpGet]
    public Task<ActionResult<BaseResult<IReadOnlyList<FazendaResumoDto>>>> Listar(CancellationToken cancelamento) =>
        Responder(new ListarFazendasQuery(), cancelamento);

    /// <summary>A fazenda e o que a pessoa pode fazer nela (só leitura, sem dinheiro, em nome do dono).</summary>
    [HttpGet("{fazendaId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<FazendaDto>>> Obter(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new ObterFazendaQuery(), cancelamento);

    /// <summary>
    /// O Início: o alto (números grandes, atenção, financeiro), o painel por grupo e "O que merece sua atenção?", cada
    /// linha com a tela que abre. Quem vê o gado também guarda a autonomia do dia (para comparar depois).
    /// </summary>
    [HttpGet("{fazendaId:guid}/inicio")]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<InicioDto>>> Inicio(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new InicioQuery(), cancelamento);

    /// <summary>"Mapa para enviar": a fazenda como está dividida hoje, para a imagem e o PDF montados no aparelho.</summary>
    [HttpGet("{fazendaId:guid}/mapa")]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<MapaParaEnviarDto>>> Mapa(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new MapaParaEnviarQuery(), cancelamento);

    /// <summary>"Meus pastos": a situação de cada área, o que pede mais atenção primeiro.</summary>
    [HttpGet("{fazendaId:guid}/pastos")]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<PastosDto>>> Pastos(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new ListarPastosQuery(), cancelamento);

    /// <summary>"Isso bate?" de uma área. Responder de novo no mesmo dia troca a resposta.</summary>
    [HttpPut("{fazendaId:guid}/pastos/{areaId:guid}/retorno")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "respondeu se a área bate com o que vê")]
    public Task<ActionResult<BaseResult<RetornoDto>>> Retorno(Guid fazendaId, Guid areaId, [FromBody] RetornoRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new ResponderRetornoCommand(areaId, corpo.Resposta), cancelamento);
}
