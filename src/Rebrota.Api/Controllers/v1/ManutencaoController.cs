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
/// Manutenção da fazenda: as estruturas (cerca, cocho, bebedouro, cisterna...) com a ficha de cada uma (problema, reparo,
/// revisão, a água da fonte, as medidas, levar para outro pasto) e os equipamentos. Dado do produtor; não é tela de
/// dinheiro (o vaqueiro vê, sem os valores). No protótipo eram <c>/fazenda/{id}/manutencao</c> (+ <c>/nova</c>,
/// <c>/{estrutura}</c>, <c>/equipamentos</c>).
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/manutencao")]
public sealed class ManutencaoController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    private const long LimiteDoFormulario = RepositorioRetornos.TamanhoMaximoFoto + 1024 * 1024;

    /// <summary>As estruturas no mapa e na lista.</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<ManutencaoDto>>> Lista(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new ManutencaoQuery(), cancelamento);

    /// <summary>Cadastrar estrutura: os tipos, os pastos e o mapa.</summary>
    [HttpGet("nova")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<EstruturaFormDto>>> Nova(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new EstruturaFormQuery(), cancelamento);

    /// <summary>Cadastra a estrutura (com o <c>envio</c>; a compra opcional vira a despesa ligada a ela).</summary>
    [HttpPost]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "cadastrou uma estrutura da manutenção")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Cadastrar(Guid fazendaId, [FromBody] EstruturaRequest corpo, CancellationToken cancelamento) =>
        Responder(new NovaEstruturaCommand(corpo.Tipo, corpo.Nome, corpo.Area, corpo.Latitude, corpo.Longitude, corpo.Quantidade, corpo.Comprimento, corpo.Litros,
            corpo.Extensao, corpo.Compra, corpo.CompraDia, corpo.Parecida, corpo.EscolhaCompra, corpo.Envio), cancelamento);

    /// <summary>Os equipamentos da fazenda (os da lista e os tirados).</summary>
    [HttpGet("equipamentos")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<EquipamentosDto>>> Equipamentos(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new EquipamentosQuery(), cancelamento);

    /// <summary>Cadastra um equipamento.</summary>
    [HttpPost("equipamentos")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "cadastrou ou corrigiu um equipamento da fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CadastrarEquipamento(Guid fazendaId, [FromBody] EquipamentoRequest corpo, CancellationToken cancelamento) =>
        Responder(new EquipamentoCommand(null, corpo.Nome, corpo.Tipo, corpo.Combustivel, corpo.Consumo), cancelamento);

    /// <summary>Corrige um equipamento.</summary>
    [HttpPut("equipamentos/{equipamentoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "cadastrou ou corrigiu um equipamento da fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirEquipamento(Guid fazendaId, long equipamentoId, [FromBody] EquipamentoRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new EquipamentoCommand(equipamentoId, corpo.Nome, corpo.Tipo, corpo.Combustivel, corpo.Consumo), cancelamento);

    /// <summary>Tira o equipamento da lista ou o põe de volta.</summary>
    [HttpPut("equipamentos/{equipamentoId:long}/lista")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "tirou ou voltou um equipamento da fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> EquipamentoNaLista(Guid fazendaId, long equipamentoId, [FromBody] NaListaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new EquipamentoNaListaCommand(equipamentoId, corpo.Ativo), cancelamento);

    /// <summary>A ficha da estrutura (<c>nova</c>: acabou de ser cadastrada).</summary>
    [HttpGet("{estruturaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<FichaDaEstruturaDto>>> Ficha(Guid fazendaId, long estruturaId, [FromQuery] bool nova, CancellationToken cancelamento) =>
        Responder(new FichaDaEstruturaQuery(estruturaId, nova), cancelamento);

    /// <summary>Problema, reparo ou revisão, com foto opcional (<c>multipart/form-data</c>; com o <c>envio</c>).</summary>
    [HttpPost("{estruturaId:long}/ocorrencias")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "registrou um problema, reparo ou revisão de uma estrutura")]
    [RequestSizeLimit(LimiteDoFormulario)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<AvisoDto>>> Ocorrencia(Guid fazendaId, long estruturaId, [FromForm] OcorrenciaRequest corpo,
        CancellationToken cancelamento) =>
        await Responder(new OcorrenciaCommand(estruturaId, corpo.Tipo, corpo.Descricao, corpo.Custo, corpo.Data, corpo.ProximaRevisao, corpo.Afetados,
            corpo.OutroGasto, corpo.Envio, await FotoAsync(corpo.Foto, cancelamento)), cancelamento);

    /// <summary>A foto de um registro.</summary>
    [HttpGet("{estruturaId:long}/ocorrencias/{ocorrenciaId:long}/foto")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<IActionResult> Foto(Guid fazendaId, long estruturaId, long ocorrenciaId, CancellationToken cancelamento) =>
        Arquivo(new FotoDaOcorrenciaQuery(estruturaId, ocorrenciaId), cancelamento);

    /// <summary>Exclui um registro (sai das contas e fica guardado).</summary>
    [HttpDelete("{estruturaId:long}/ocorrencias/{ocorrenciaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "excluiu um registro da manutenção")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirOcorrencia(Guid fazendaId, long estruturaId, long ocorrenciaId, CancellationToken cancelamento) =>
        Responder(new ExcluirOcorrenciaCommand(estruturaId, ocorrenciaId), cancelamento);

    /// <summary>A água da fonte: quanto cabe, o nível de hoje (com o <c>envio</c>), o fundo e os lotes que bebem nela.</summary>
    [HttpPut("{estruturaId:long}/agua")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "salvou a água de uma fonte da manutenção")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Agua(Guid fazendaId, long estruturaId, [FromBody] AguaDaFonteRequest corpo, CancellationToken cancelamento) =>
        Responder(new AguaDaFonteCommand(estruturaId, corpo.Capacidade, corpo.Nivel, corpo.Fundo, corpo.DataNivel, corpo.Metodo, corpo.Lotes, corpo.Envio),
            cancelamento);

    /// <summary>
    /// O carro-pipa que encheu a cisterna ou a caixa d'água (com o <c>envio</c>): os litros ficam na ficha, o valor entra
    /// nos gastos da fazenda e o nível de depois, quando informado, vira medição.
    /// </summary>
    [HttpPost("{estruturaId:long}/carros-pipa")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "lançou um carro-pipa numa cisterna")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CarroPipa(Guid fazendaId, long estruturaId, [FromBody] CarroPipaRequest corpo, CancellationToken cancelamento) =>
        Responder(new CarroPipaCommand(estruturaId, corpo.Data, corpo.Litros, corpo.Valor, corpo.Nivel, corpo.OutroGasto, corpo.Envio), cancelamento);

    /// <summary>Exclui um carro-pipa (sai das contas e fica guardado).</summary>
    [HttpDelete("{estruturaId:long}/carros-pipa/{carroPipaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "excluiu um carro-pipa de uma cisterna")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirCarroPipa(Guid fazendaId, long estruturaId, long carroPipaId, CancellationToken cancelamento) =>
        Responder(new ExcluirCarroPipaCommand(estruturaId, carroPipaId), cancelamento);

    /// <summary>Corrige quantos são e as medidas.</summary>
    [HttpPut("{estruturaId:long}/medidas")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "corrigiu as medidas de uma estrutura")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Medidas(Guid fazendaId, long estruturaId, [FromBody] MedidasDaEstruturaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new MedidasDaEstruturaCommand(estruturaId, corpo.Quantidade, corpo.Comprimento, corpo.Litros, corpo.Extensao), cancelamento);

    /// <summary>Leva parte (ou todo) o grupo para outro pasto (com o <c>envio</c>).</summary>
    [HttpPost("{estruturaId:long}/mudancas")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "levou uma estrutura para outro pasto")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Levar(Guid fazendaId, long estruturaId, [FromBody] LevarEstruturaRequest corpo, CancellationToken cancelamento) =>
        Responder(new LevarEstruturaCommand(estruturaId, corpo.Quantos, corpo.Destino, corpo.NomeNovo, corpo.Dia, corpo.Envio), cancelamento);

    /// <summary>Tira a estrutura da lista (o histórico fica guardado).</summary>
    [HttpPost("{estruturaId:long}/tirar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "tirou uma estrutura da lista")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Tirar(Guid fazendaId, long estruturaId, CancellationToken cancelamento) =>
        Responder(new TirarEstruturaCommand(estruturaId), cancelamento);

    private static async Task<FotoEnviada?> FotoAsync(IFormFile? foto, CancellationToken cancelamento)
    {
        if (foto is not { Length: > 0 }) return null;
        if (foto.Length > RepositorioRetornos.TamanhoMaximoFoto) return new FotoEnviada(foto.ContentType, foto.Length, null);
        using var memoria = new MemoryStream();
        await foto.CopyToAsync(memoria, cancelamento);
        return new FotoEnviada(foto.ContentType, foto.Length, memoria.ToArray());
    }
}
