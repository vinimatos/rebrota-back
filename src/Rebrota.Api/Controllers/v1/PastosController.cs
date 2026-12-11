using System.Text.Json.Nodes;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1;

/// <summary>"Meus pastos": a situação de cada área, o mapa, o "Isso bate?", o que mudou, os nomes e o medir.</summary>
[Route("api/v1/fazendas/{fazendaId:guid}/pastos")]
public sealed class PastosController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A situação de cada área (sem as represas), o que pede mais atenção primeiro.</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<PastosDto>>> Listar(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new ListarPastosQuery(), cancelamento);

    /// <summary>O mapa dos pastos (GeoJSON em EPSG:4674), pintado pela situação, com as represas e a legenda.</summary>
    [HttpGet("mapa")]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<JsonObject>>> Mapa(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new MapaDosPastosQuery(), cancelamento);

    /// <summary>"Isso bate?" de uma área. Responder de novo no mesmo dia troca a resposta.</summary>
    [HttpPut("{areaId:guid}/retorno")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "respondeu se a área bate com o que vê")]
    public Task<ActionResult<BaseResult<RetornoDto>>> Retorno(Guid fazendaId, Guid areaId, [FromBody] RetornoRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new ResponderRetornoCommand(areaId, corpo.Resposta), cancelamento);

    /// <summary>Comentário e foto (opcionais) na resposta dada. <c>multipart/form-data</c>: <c>comentario</c> e <c>foto</c> (até 8 MB).</summary>
    [HttpPost("{areaId:guid}/retorno/{retornoId:long}/comentario")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "mandou comentário ou foto de uma área")]
    [RequestSizeLimit(RepositorioRetornos.TamanhoMaximoFoto + 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<AvisoDto>>> Comentario(Guid fazendaId, Guid areaId, long retornoId, [FromForm] ComentarioRequest corpo,
        CancellationToken cancelamento)
    {
        byte[]? foto = null;
        if (corpo.Foto is { Length: > 0 and <= RepositorioRetornos.TamanhoMaximoFoto } arquivo)
        {
            using var memoria = new MemoryStream();
            await arquivo.CopyToAsync(memoria, cancelamento);
            foto = memoria.ToArray();
        }
        return await Responder(new ComentarRetornoCommand(areaId, retornoId, corpo.Comentario, corpo.Foto?.ContentType, foto, corpo.Foto?.Length ?? 0),
            cancelamento);
    }

    /// <summary>"O que mudou": <c>de</c> e <c>ate</c> (aaaa-mm-dd), ou <c>atalho</c> (anterior, mes, ano); <c>ver</c>: comparar ou mudanca.</summary>
    [HttpGet("mudou")]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<MudouDto>>> Mudou(Guid fazendaId, [FromQuery] DateOnly? de, [FromQuery] DateOnly? ate,
        [FromQuery] string? atalho, [FromQuery] string? ver, CancellationToken cancelamento) =>
        Responder(new MudouQuery(de, ate, atalho switch
        {
            "anterior" => AtalhoComparacao.Anterior,
            "mes" => AtalhoComparacao.UmMes,
            "ano" => AtalhoComparacao.AnoPassado,
            _ => null,
        }, ver), cancelamento);

    /// <summary>Os nomes de cada área e o mapa (<c>area</c>: a que veio do "Mudar nome" do cartão, marcada no mapa).</summary>
    [HttpGet("nomes")]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<NomesDto>>> Nomes(Guid fazendaId, [FromQuery] Guid? area, CancellationToken cancelamento) =>
        Responder(new NomesQuery(area), cancelamento);

    /// <summary>Troca o nome de um pasto ou de todos de uma vez (área → nome).</summary>
    [HttpPut("nomes")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "trocou o nome de pastos")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Renomear(Guid fazendaId, [FromBody] NomesRequest corpo, CancellationToken cancelamento) =>
        Responder(new RenomearPastosCommand(corpo.Nomes ?? new Dictionary<Guid, string?>()), cancelamento);

    /// <summary>O mapa de "Medir" (nada é gravado: a medida é feita no aparelho).</summary>
    [HttpGet("medir")]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<JsonObject>>> Medir(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new MedirQuery(), cancelamento);
}
