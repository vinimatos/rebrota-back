using System.Globalization;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// Confinamento: os currais e as engordas (todos veem; o vaqueiro sem dinheiro), os números do confinamento da fazenda,
/// os alimentos com os preços e a conferência da dieta (telas de dinheiro). No protótipo era <c>/fazenda/{id}/confinamento</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/confinamento")]
public sealed class ConfinamentoController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A tela do confinamento.</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<ConfinamentoDto>>> Tela(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new ConfinamentoQuery(), cancelamento);

    /// <summary>O formulário de um curral novo.</summary>
    [HttpGet("currais/novo")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<CurralFormDto>>> NovoCurral(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new CurralQuery(null), cancelamento);

    /// <summary>Um curral, preenchido para corrigir.</summary>
    [HttpGet("currais/{curralId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<CurralFormDto>>> Curral(Guid fazendaId, Guid curralId, CancellationToken cancelamento) =>
        Responder(new CurralQuery(curralId), cancelamento);

    /// <summary>Cadastra um curral (com <c>envio</c>).</summary>
    [HttpPost("currais")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "cadastrou ou corrigiu um curral")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CadastrarCurral(Guid fazendaId, [FromBody] CurralRequest corpo, CancellationToken cancelamento) =>
        Responder(Curral(null, corpo), cancelamento);

    /// <summary>Corrige um curral (com a <c>versao</c>: 409 se outra pessoa corrigiu).</summary>
    [HttpPut("currais/{curralId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "cadastrou ou corrigiu um curral")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirCurral(Guid fazendaId, Guid curralId, [FromBody] CurralRequest corpo, CancellationToken cancelamento) =>
        Responder(Curral(curralId, corpo), cancelamento);

    /// <summary>Exclui um curral (com gado dentro: 409).</summary>
    [HttpDelete("currais/{curralId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "excluiu um curral")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirCurral(Guid fazendaId, Guid curralId, CancellationToken cancelamento) =>
        Responder(new ExcluirCurralCommand(curralId), cancelamento);

    private static CurralCommand Curral(Guid? curralId, CurralRequest c) => new(curralId, c.Nome, c.Comprimento, c.Largura, c.Cocho, c.CochoDoisLados,
        c.SombraComprimento, c.SombraLargura, c.Agua, c.Latitude, c.Longitude, c.Envio, c.Versao);

    /// <summary>Os números do confinamento da fazenda (<c>editar</c>: o número aberto, com o histórico).</summary>
    [HttpGet("numeros")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<NumerosDoConfinamentoDto>>> Numeros(Guid fazendaId, [FromQuery] string? editar, CancellationToken cancelamento) =>
        Responder(new NumerosDoConfinamentoQuery(editar), cancelamento);

    /// <summary>Muda um número só nesta fazenda, com o motivo.</summary>
    [HttpPut("numeros/{chave}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "mudou um número do confinamento")]
    public Task<ActionResult<BaseResult<AvisoDto>>> MudarNumero(Guid fazendaId, string chave, [FromBody] NumeroDoConfinamentoRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new MudarNumeroDoConfinamentoCommand(chave, corpo.Valor, corpo.Motivo), cancelamento);

    /// <summary>Volta o número ao do sistema (a fazenda deixa de ter número próprio).</summary>
    [HttpDelete("numeros/{chave}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "voltou um número do confinamento ao do sistema")]
    public Task<ActionResult<BaseResult<AvisoDto>>> VoltarNumero(Guid fazendaId, string chave, CancellationToken cancelamento) =>
        Responder(new VoltarNumeroDoConfinamentoCommand(chave), cancelamento);

    /// <summary>Os alimentos do confinamento, com o preço em uso, e os do catálogo para adicionar.</summary>
    [HttpGet("alimentos")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<AlimentosDto>>> Alimentos(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new AlimentosQuery(), cancelamento);

    /// <summary>"Adicionar da lista": copia um alimento do catálogo (com <c>envio</c>).</summary>
    [HttpPost("alimentos/catalogo")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "adicionou um alimento do confinamento")]
    public Task<ActionResult<BaseResult<AvisoDto>>> AdicionarAlimento(Guid fazendaId, [FromBody] AdicionarAlimentoRequest corpo, CancellationToken cancelamento) =>
        Responder(new AdicionarAlimentoCommand(corpo.Codigo, corpo.Envio), cancelamento);

    /// <summary>O formulário de um alimento que não está na lista.</summary>
    [HttpGet("alimentos/novo")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<AlimentoDto>>> NovoAlimento(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new AlimentoQuery(null), cancelamento);

    /// <summary>Um alimento da fazenda, com os preços e o histórico.</summary>
    [HttpGet("alimentos/{alimentoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<AlimentoDto>>> Alimento(Guid fazendaId, long alimentoId, CancellationToken cancelamento) =>
        Responder(new AlimentoQuery(alimentoId), cancelamento);

    /// <summary>Cadastra um alimento (com <c>envio</c>).</summary>
    [HttpPost("alimentos")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "cadastrou ou corrigiu um alimento do confinamento")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CadastrarAlimento(Guid fazendaId, [FromBody] AlimentoRequest corpo, CancellationToken cancelamento) =>
        Responder(Alimento(null, corpo), cancelamento);

    /// <summary>Corrige um alimento (com a <c>versao</c>: 409 se outra pessoa corrigiu).</summary>
    [HttpPut("alimentos/{alimentoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "cadastrou ou corrigiu um alimento do confinamento")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirAlimento(Guid fazendaId, long alimentoId, [FromBody] AlimentoRequest corpo,
        CancellationToken cancelamento) =>
        Responder(Alimento(alimentoId, corpo), cancelamento);

    /// <summary>Exclui um alimento (em uso numa engorda: 409).</summary>
    [HttpDelete("alimentos/{alimentoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "excluiu um alimento do confinamento")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirAlimento(Guid fazendaId, long alimentoId, CancellationToken cancelamento) =>
        Responder(new ExcluirAlimentoCommand(alimentoId), cancelamento);

    /// <summary>Grava o preço do quilo do alimento num dia (com <c>envio</c>).</summary>
    [HttpPost("alimentos/{alimentoId:long}/precos")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "gravou o preço de um alimento do confinamento")]
    public Task<ActionResult<BaseResult<AvisoDto>>> GravarPreco(Guid fazendaId, long alimentoId, [FromBody] PrecoDoAlimentoRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new PrecoDoAlimentoCommand(alimentoId, corpo.PrecoKg, corpo.Data, corpo.Envio), cancelamento);

    /// <summary>Exclui um preço informado errado.</summary>
    [HttpDelete("alimentos/{alimentoId:long}/precos/{precoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "excluiu um preço de alimento do confinamento")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirPreco(Guid fazendaId, long alimentoId, long precoId, CancellationToken cancelamento) =>
        Responder(new ExcluirPrecoDoAlimentoCommand(alimentoId, precoId), cancelamento);

    private static AlimentoCommand Alimento(long? alimentoId, AlimentoRequest a) => new(alimentoId, a.Nome, a.Classe, a.NaoUsual, a.Ms, a.Pb, a.Ndt, a.Fdn,
        a.Ee, a.Laudo, a.Produto, a.Envio, a.Versao);

    /// <summary>
    /// Conferir uma dieta, como no endereço do protótipo: <c>peso</c>, <c>cabecas</c>, <c>modo</c> e a parte de cada
    /// alimento em <c>p{id}</c> (ex.: <c>?peso=380&amp;cabecas=1&amp;p12=30</c>). Sem o peso, só o formulário. Não grava.
    /// </summary>
    [HttpGet("dieta")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<DietaDto>>> Dieta(Guid fazendaId, [FromQuery] string? peso, [FromQuery] string? cabecas, [FromQuery] ModoConferencia? modo,
        CancellationToken cancelamento)
    {
        var partes = new Dictionary<long, string>();
        foreach (var (chave, valor) in Request.Query)
            if (chave.Length > 1 && chave[0] == 'p' && long.TryParse(chave.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var alimento)
                && valor.FirstOrDefault() is { } texto)
                partes[alimento] = texto;
        return Responder(new DietaQuery(peso, cabecas, modo, partes, Request.Query.ContainsKey("peso")), cancelamento);
    }
}
