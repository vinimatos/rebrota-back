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
/// Melhorias e obras: o que o produtor quer construir ou mudar (curral, balança, cerca, limpeza de represa...), cada uma
/// planejada no mapa, com a situação, o orçamento (tela de dinheiro), os gastos, as fotos e, pronta, levada para a
/// manutenção. O vaqueiro vê e desenha, sem os valores. No protótipo eram <c>/fazenda/{id}/melhorias</c> (+ <c>/nova</c>,
/// <c>/{melhoria}</c>).
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/melhorias")]
public sealed class MelhoriasController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    private const long LimiteDoFormulario = RepositorioRetornos.TamanhoMaximoFoto + 1024 * 1024;
    private const long LimiteDaPlanta = RepositorioPlantas.TamanhoMaximo + 1024 * 1024;

    /// <summary>As obras (as ativas e as arquivadas).</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<MelhoriasDto>>> Lista(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new MelhoriasQuery(), cancelamento);

    /// <summary>Planejar melhoria (<c>tipo</c> pelo código do banco; <c>represa</c> da limpeza).</summary>
    [HttpGet("nova")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<NovaMelhoriaDto>>> Nova(Guid fazendaId, [FromQuery] string? tipo, [FromQuery] Guid? represa,
        CancellationToken cancelamento) =>
        Responder(new NovaMelhoriaQuery(tipo, represa), cancelamento);

    /// <summary>Planeja a melhoria (com o <c>envio</c>).</summary>
    [HttpPost]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "planejou uma melhoria")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Planejar(Guid fazendaId, [FromBody] NovaMelhoriaRequest corpo, CancellationToken cancelamento) =>
        Responder(new NovaMelhoriaCommand(corpo.Tipo, corpo.Nome, corpo.Represa, corpo.Envio), cancelamento);

    /// <summary>A ficha da obra (<c>material</c>, <c>quantidade</c>, <c>unidade</c>: o item que o orçamento abre preenchido).</summary>
    [HttpGet("{melhoriaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<FichaDaMelhoriaDto>>> Ficha(Guid fazendaId, long melhoriaId, [FromQuery] string? material, [FromQuery] string? quantidade,
        [FromQuery] string? unidade, CancellationToken cancelamento) =>
        Responder(new FichaDaMelhoriaQuery(melhoriaId, material, quantidade, unidade), cancelamento);

    /// <summary>Salva o desenho (com a <c>versao</c> que o editor abriu).</summary>
    [HttpPut("{melhoriaId:long}/desenho")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "mudou o desenho de uma melhoria")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Desenho(Guid fazendaId, long melhoriaId, [FromBody] DesenhoDaMelhoriaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new DesenhoDaMelhoriaCommand(melhoriaId, corpo.Desenho, corpo.Versao), cancelamento);

    /// <summary>O nome, a situação, a previsão, a descrição e a represa (limpeza).</summary>
    [HttpPut("{melhoriaId:long}/situacao")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "mudou a situação de uma melhoria")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Situacao(Guid fazendaId, long melhoriaId, [FromBody] SituacaoDaMelhoriaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new SituacaoDaMelhoriaCommand(melhoriaId, corpo.Nome, corpo.Situacao, corpo.Previsao, corpo.Descricao, corpo.Represa), cancelamento);

    /// <summary>Põe um item no orçamento (com o <c>envio</c>).</summary>
    [HttpPost("{melhoriaId:long}/itens")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "mudou o orçamento de uma melhoria")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Item(Guid fazendaId, long melhoriaId, [FromBody] ItemDaMelhoriaRequest corpo, CancellationToken cancelamento) =>
        Responder(new ItemDaMelhoriaCommand(melhoriaId, corpo.Item, corpo.Quantidade, corpo.Unidade, corpo.ValorUnitario, corpo.Envio), cancelamento);

    /// <summary>Tira um item do orçamento.</summary>
    [HttpDelete("{melhoriaId:long}/itens/{itemId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "mudou o orçamento de uma melhoria")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TirarItem(Guid fazendaId, long melhoriaId, long itemId, CancellationToken cancelamento) =>
        Responder(new TirarItemDaMelhoriaCommand(melhoriaId, itemId), cancelamento);

    /// <summary>Guarda uma foto da obra (<c>multipart/form-data</c>; com o <c>envio</c>).</summary>
    [HttpPost("{melhoriaId:long}/fotos")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "guardou ou tirou uma foto de uma melhoria")]
    [RequestSizeLimit(LimiteDoFormulario)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<AvisoDto>>> GuardarFoto(Guid fazendaId, long melhoriaId, [FromForm] FotoDaMelhoriaRequest corpo,
        CancellationToken cancelamento) =>
        await Responder(new FotoDaMelhoriaCommand(melhoriaId, corpo.Legenda, corpo.Envio, await FotoAsync(corpo.Foto, cancelamento)), cancelamento);

    /// <summary>A foto da obra.</summary>
    [HttpGet("{melhoriaId:long}/fotos/{fotoDaObraId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<IActionResult> Foto(Guid fazendaId, long melhoriaId, long fotoDaObraId, CancellationToken cancelamento) =>
        Arquivo(new FotoDaMelhoriaQuery(melhoriaId, fotoDaObraId), cancelamento);

    /// <summary>Tira uma foto da obra.</summary>
    [HttpDelete("{melhoriaId:long}/fotos/{fotoDaObraId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "guardou ou tirou uma foto de uma melhoria")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TirarFoto(Guid fazendaId, long melhoriaId, long fotoDaObraId, CancellationToken cancelamento) =>
        Responder(new TirarFotoDaMelhoriaCommand(melhoriaId, fotoDaObraId), cancelamento);

    /// <summary>Leva a obra pronta para a manutenção.</summary>
    [HttpPost("{melhoriaId:long}/manutencao")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "levou uma melhoria pronta para a manutenção")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Levar(Guid fazendaId, long melhoriaId, CancellationToken cancelamento) =>
        Responder(new LevarMelhoriaCommand(melhoriaId), cancelamento);

    /// <summary>Arquiva a obra ou a volta para a lista.</summary>
    [HttpPut("{melhoriaId:long}/arquivo")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "arquivou ou voltou uma melhoria")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Arquivar(Guid fazendaId, long melhoriaId, [FromBody] ArquivarMelhoriaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new ArquivarMelhoriaCommand(melhoriaId, corpo.Arquivar), cancelamento);

    /// <summary>
    /// Manda a planta do projeto da obra de curral (<c>multipart/form-data</c>: <c>arquivo</c>, foto até 5 MB ou PDF até
    /// 20 MB, e o <c>envio</c>). Volta na hora; a leitura sai em alguns minutos (<c>GET .../planta</c>).
    /// </summary>
    [HttpPost("{obraDeCurralId:long}/planta")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "mandou a planta de uma obra")]
    [RequestSizeLimit(LimiteDaPlanta)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<AvisoDto>>> MandarPlanta(Guid fazendaId, long obraDeCurralId, [FromForm] PlantaDaObraRequest corpo,
        CancellationToken cancelamento) =>
        await Responder(new PlantaDaObraCommand(obraDeCurralId, corpo.Envio, await PlantaAsync(corpo.Arquivo, cancelamento)), cancelamento);

    /// <summary>A planta da obra: a situação da leitura, a leitura, a conferência e as peças para o mapa (404: sem planta).</summary>
    [HttpGet("{obraDeCurralId:long}/planta")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<PlantaDaObraDto>>> Planta(Guid fazendaId, long obraDeCurralId, CancellationToken cancelamento) =>
        Responder(new PlantaDaObraQuery(obraDeCurralId), cancelamento);

    /// <summary>O arquivo da planta como foi mandado (sem guardar no navegador: mandar outra troca no mesmo endereço).</summary>
    [HttpGet("{obraDeCurralId:long}/planta/arquivo")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<IActionResult> ArquivoDaPlanta(Guid fazendaId, long obraDeCurralId, CancellationToken cancelamento) =>
        Arquivo(new ArquivoDaPlantaQuery(obraDeCurralId), cancelamento, guardar: false);

    /// <summary>"Está certo": o produtor conferiu a leitura com a planta.</summary>
    [HttpPut("{obraDeCurralId:long}/planta/conferida")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "conferiu a planta de uma obra")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ConferirPlanta(Guid fazendaId, long obraDeCurralId, CancellationToken cancelamento) =>
        Responder(new ConferirPlantaCommand(obraDeCurralId), cancelamento);

    /// <summary>Lê a mesma planta de novo.</summary>
    [HttpPost("{obraDeCurralId:long}/planta/ler-de-novo")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "mandou a planta de uma obra")]
    public Task<ActionResult<BaseResult<AvisoDto>>> LerPlantaDeNovo(Guid fazendaId, long obraDeCurralId, CancellationToken cancelamento) =>
        Responder(new LerPlantaDeNovoCommand(obraDeCurralId), cancelamento);

    private static async Task<PlantaEnviada?> PlantaAsync(IFormFile? arquivo, CancellationToken cancelamento)
    {
        if (arquivo is not { Length: > 0 }) return null;
        if (arquivo.Length > RepositorioPlantas.TamanhoMaximo) return new PlantaEnviada(arquivo.ContentType, arquivo.Length, null, arquivo.FileName);
        using var memoria = new MemoryStream();
        await arquivo.CopyToAsync(memoria, cancelamento);
        return new PlantaEnviada(arquivo.ContentType, arquivo.Length, memoria.ToArray(), arquivo.FileName);
    }

    private static async Task<FotoEnviada?> FotoAsync(IFormFile? foto, CancellationToken cancelamento)
    {
        if (foto is not { Length: > 0 }) return null;
        if (foto.Length > RepositorioRetornos.TamanhoMaximoFoto) return new FotoEnviada(foto.ContentType, foto.Length, null);
        using var memoria = new MemoryStream();
        await foto.CopyToAsync(memoria, cancelamento);
        return new FotoEnviada(foto.ContentType, foto.Length, memoria.ToArray());
    }
}
