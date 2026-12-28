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
/// Uma área da fazenda: o detalhe, as fotos, a altura do capim, a vedação e as saídas do gado. Na tela do protótipo era
/// <c>/area/{id}</c>; aqui fica sob a fazenda, para o acesso ser conferido antes. Só quem é da fazenda (o dono, o gerente
/// e o vaqueiro) abre: o administrador e o suporte que não são da fazenda recebem 404 (decisão do responsável).
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/areas/{areaId:guid}")]
public sealed class AreasController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    private const long LimiteDoFormulario = RepositorioRetornos.TamanhoMaximoFoto + 1024 * 1024;

    /// <summary>
    /// O detalhe da área. A represa responde 404 com o endereço dela na tela Água; a área que saiu da lista (dividida,
    /// juntada, cerca mudada), 404 com a lista de agora (<see cref="ItensDaFazenda.NaoEncontradaAsync"/>).
    /// </summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, SoQuemEDaFazenda = true)]
    public Task<ActionResult<BaseResult<AreaDetalheDto>>> Detalhe(Guid fazendaId, Guid areaId, CancellationToken cancelamento) =>
        Responder(new AreaDetalheQuery(areaId), cancelamento);

    /// <summary>A foto de um retorno de campo desta área.</summary>
    [HttpGet("retornos/{retornoId:long}/foto")]
    [AcessoFazenda(UsoDaFazenda.Ler, SoQuemEDaFazenda = true)]
    public Task<IActionResult> FotoDoRetorno(Guid fazendaId, Guid areaId, long retornoId, CancellationToken cancelamento) =>
        Arquivo(new FotoDoRetornoQuery(areaId, retornoId), cancelamento);

    /// <summary>A foto de uma medida (<c>de</c> = medida) ou de um corte (<c>de</c> = corte) do capim.</summary>
    [HttpGet("capim/fotos/{de}/{fotoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, SoQuemEDaFazenda = true)]
    public Task<IActionResult> FotoDoCapim(Guid fazendaId, Guid areaId, string de, long fotoId, CancellationToken cancelamento) =>
        Arquivo(new FotoDoCapimQuery(areaId, de, fotoId), cancelamento);

    /// <summary>A medida do capim (a mesma da lotação), com foto opcional (<c>multipart/form-data</c>). Pasto ou piquete.</summary>
    [HttpPost("capim/medidas")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SoQuemEDaFazenda = true, Trilha = "mediu a altura do capim")]
    [RequestSizeLimit(LimiteDoFormulario)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<AvisoDto>>> Medida(Guid fazendaId, Guid areaId, [FromForm] MedidaCapimRequest corpo,
        CancellationToken cancelamento) =>
        await Responder(new RegistrarMedidaCapimCommand(areaId, corpo.Data, corpo.Altura, corpo.Cobertura, corpo.Estado, corpo.Envio, await ArquivoEnviadoAsync(corpo.Foto, cancelamento)),
            cancelamento);

    /// <summary>O corte de 1 m², com o peso seco e a foto opcionais (<c>multipart/form-data</c>). Pasto ou piquete.</summary>
    [HttpPost("capim/cortes")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SoQuemEDaFazenda = true, Trilha = "registrou um corte de capim")]
    [RequestSizeLimit(LimiteDoFormulario)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<AvisoDto>>> Corte(Guid fazendaId, Guid areaId, [FromForm] CorteCapimRequest corpo,
        CancellationToken cancelamento) =>
        await Responder(new RegistrarCorteCapimCommand(areaId, corpo.Data, corpo.Peso, corpo.Observacao, corpo.SecoM2, corpo.AmostraVerde,
            corpo.AmostraSeca, corpo.Envio, await ArquivoEnviadoAsync(corpo.Foto, cancelamento)), cancelamento);

    /// <summary>"Usar como medida do pasto": o capim seco pelos cortes do dia vira a medida do pasto.</summary>
    [HttpPost("capim/usar-corte")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SoQuemEDaFazenda = true, Trilha = "usou o corte de capim como medida do pasto")]
    public Task<ActionResult<BaseResult<AvisoDto>>> UsarCorte(Guid fazendaId, Guid areaId, [FromBody] UsarCorteRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new UsarCorteCommand(areaId, corpo.Dia, corpo.Envio), cancelamento);

    /// <summary>Vedar o pasto (pasto, piquete e caatinga).</summary>
    [HttpPost("vedacao")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SoQuemEDaFazenda = true, Trilha = "vedou um pasto")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Vedar(Guid fazendaId, Guid areaId, [FromBody] VedarRequest corpo, CancellationToken cancelamento) =>
        Responder(new VedarCommand(areaId, corpo.Desde, corpo.Dias, corpo.Envio), cancelamento);

    /// <summary>Liberar o pasto vedado.</summary>
    [HttpPost("vedacao/{vedacaoId:long}/liberar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SoQuemEDaFazenda = true, Trilha = "liberou um pasto vedado")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Liberar(Guid fazendaId, Guid areaId, long vedacaoId, CancellationToken cancelamento) =>
        Responder(new LiberarVedacaoCommand(areaId, vedacaoId), cancelamento);

    /// <summary>"Lançado por engano": a vedação sai.</summary>
    [HttpPost("vedacao/{vedacaoId:long}/cancelar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SoQuemEDaFazenda = true, Trilha = "excluiu uma vedação lançada por engano")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CancelarVedacao(Guid fazendaId, Guid areaId, long vedacaoId, CancellationToken cancelamento) =>
        Responder(new CancelarVedacaoCommand(areaId, vedacaoId), cancelamento);

    /// <summary>"Quando você tirou o gado deste pasto?", já preenchido. Pasto ou piquete.</summary>
    [HttpGet("saidas")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, SoQuemEDaFazenda = true)]
    public Task<ActionResult<BaseResult<SaidasDto>>> Saidas(Guid fazendaId, Guid areaId, CancellationToken cancelamento) =>
        Responder(new SaidasQuery(areaId), cancelamento);

    /// <summary>Grava as últimas três saídas (troca as que estavam).</summary>
    [HttpPut("saidas")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SoQuemEDaFazenda = true, Trilha = "contou quando tirou o gado de um pasto")]
    public Task<ActionResult<BaseResult<AvisoDto>>> SalvarSaidas(Guid fazendaId, Guid areaId, [FromBody] SaidasRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new SalvarSaidasCommand(areaId, corpo.Respostas ?? []), cancelamento);

    /// <summary>Como é a terra do pasto (pasto, piquete e caatinga). Responder de novo vale no lugar da anterior. Funciona sem sinal (<c>envio</c>).</summary>
    [HttpPut("solo")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SoQuemEDaFazenda = true, Trilha = "contou como é a terra de um pasto")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Solo(Guid fazendaId, Guid areaId, [FromBody] SoloRequest corpo, CancellationToken cancelamento) =>
        Responder(new ResponderSoloCommand(areaId, new(corpo.Terra, corpo.Pedra, corpo.Rasa, corpo.Empoca, corpo.PartesDiferentes, corpo.Capim,
            corpo.CapimOutro), corpo.Envio), cancelamento);
}
