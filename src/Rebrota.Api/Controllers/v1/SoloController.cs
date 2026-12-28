using MediatR;
using Microsoft.AspNetCore.Http;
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

/// <summary>
/// "A terra dos pastos": o que o produtor respondeu do solo de cada pasto e os exames de solo guardados. A resposta de um pasto
/// grava em <c>areas/{areaId}/solo</c> (<see cref="AreasController"/>). Só quem é da fazenda abre, como a tela do pasto.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/solo")]
public sealed class SoloController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    private const long LimiteDoFormulario = RepositorioRetornos.TamanhoMaximoFoto + 1024 * 1024;

    /// <summary>Cada pasto com o resumo da terra, quantos já têm resposta e os exames guardados.</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, SoQuemEDaFazenda = true)]
    public Task<ActionResult<BaseResult<SoloDaFazendaDto>>> Ver(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new SoloDaFazendaQuery(), cancelamento);

    /// <summary>Guarda um exame de solo: o laudo (foto ou PDF) e os números opcionais (<c>multipart/form-data</c>).</summary>
    [HttpPost("exames")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SoQuemEDaFazenda = true, Trilha = "guardou um exame de solo")]
    [RequestSizeLimit(LimiteDoFormulario)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<AvisoDto>>> Guardar(Guid fazendaId, [FromForm] ExameSoloRequest corpo, CancellationToken cancelamento) =>
        await Responder(new GuardarExameSoloCommand(corpo.Data, corpo.Pastos, new(corpo.Laboratorio, corpo.Areia, corpo.Argila, corpo.TexturaUnidade,
            corpo.Ph, corpo.PhMedidoEm, corpo.Fosforo, corpo.Potassio, corpo.PotassioUnidade, corpo.Aluminio, corpo.AluminioUnidade, corpo.SaturacaoBases,
            corpo.Observacao), await ArquivoEnviadoAsync(corpo.Arquivo, cancelamento), corpo.Envio), cancelamento);

    /// <summary>A foto ou o PDF do laudo.</summary>
    [HttpGet("exames/{laudoId:long}/arquivo")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, SoQuemEDaFazenda = true)]
    public Task<IActionResult> Laudo(Guid fazendaId, long laudoId, CancellationToken cancelamento) => Arquivo(new LaudoDoSoloQuery(laudoId), cancelamento);

    /// <summary>Exclui um exame guardado (exclusão lógica).</summary>
    [HttpDelete("exames/{laudoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SoQuemEDaFazenda = true, Trilha = "excluiu um exame de solo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Excluir(Guid fazendaId, long laudoId, CancellationToken cancelamento) =>
        Responder(new ExcluirExameSoloCommand(laudoId), cancelamento);
}
