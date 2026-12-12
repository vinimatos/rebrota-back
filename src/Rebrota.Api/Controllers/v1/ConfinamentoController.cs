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
/// os alimentos com os preços, a conferência da dieta, o plano de cada engorda, começar e comparar (telas de dinheiro) e
/// o trato do dia (o vaqueiro também lança). No protótipo era <c>/fazenda/{id}/confinamento</c>.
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

    /// <summary>O formulário de uma engorda nova (padrões: terminação, boi gordo, entra hoje, sai pelo peso).</summary>
    [HttpGet("engordas/nova")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<EngordaFormDto>>> NovaEngorda(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new EngordaFormQuery(null), cancelamento);

    /// <summary>Uma engorda planejada, preenchida para corrigir (a que já começou: 409).</summary>
    [HttpGet("engordas/{cicloId:guid}/editar")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<EngordaFormDto>>> EditarEngorda(Guid fazendaId, Guid cicloId, CancellationToken cancelamento) =>
        Responder(new EngordaFormQuery(cicloId), cancelamento);

    /// <summary>Planeja uma engorda (com <c>envio</c>); as fases da adaptação saem da dieta final.</summary>
    [HttpPost("engordas")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "planejou ou corrigiu uma engorda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> PlanejarEngorda(Guid fazendaId, [FromBody] EngordaRequest corpo, CancellationToken cancelamento) =>
        Responder(Engorda(null, corpo), cancelamento);

    /// <summary>Corrige uma engorda planejada (com a <c>versao</c>: 409 se outra pessoa corrigiu ou se ela já começou).</summary>
    [HttpPut("engordas/{cicloId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "planejou ou corrigiu uma engorda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirEngorda(Guid fazendaId, Guid cicloId, [FromBody] EngordaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(Engorda(cicloId, corpo), cancelamento);

    /// <summary>Exclui uma engorda (sai das telas, fica guardada).</summary>
    [HttpDelete("engordas/{cicloId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "excluiu uma engorda planejada")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirEngorda(Guid fazendaId, Guid cicloId, CancellationToken cancelamento) =>
        Responder(new ExcluirEngordaCommand(cicloId), cancelamento);

    private static EngordaCommand Engorda(Guid? cicloId, EngordaRequest e) => new(cicloId, e.Nome, e.Modalidade, e.Categoria, e.Lote, e.Curral, e.Cabecas,
        e.PesoEntrada, e.DataEntrada, e.Gmd, e.Objetivo, e.PesoAlvo, e.DataSaida, e.Praca, e.Consumo, e.Reposicao, e.Diaria, e.Partes, e.Envio, e.Versao);

    /// <summary>O plano de uma engorda: a conta, o cocho de cada fase, o peso do lote, como foi e os alertas.</summary>
    [HttpGet("engordas/{cicloId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<PlanoDaEngordaDto>>> Plano(Guid fazendaId, Guid cicloId, CancellationToken cancelamento) =>
        Responder(new PlanoDaEngordaQuery(cicloId), cancelamento);

    /// <summary>Lança o preço da arroba oferecido ao produtor (entra nas cotações da fazenda, com <c>envio</c>).</summary>
    [HttpPost("engordas/{cicloId:guid}/preco")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "lançou o preço da arroba oferecido ao produtor")]
    public Task<ActionResult<BaseResult<AvisoDto>>> PrecoOferecido(Guid fazendaId, Guid cicloId, [FromBody] PrecoOferecidoRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new PrecoOferecidoCommand(cicloId, corpo.PrecoArroba, corpo.Data, corpo.Envio), cancelamento);

    /// <summary>Atualiza o que já foi feito na entrada do lote (só em andamento: 409 nas outras).</summary>
    [HttpPut("engordas/{cicloId:guid}/entrada")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "atualizou a entrada do lote numa engorda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Entrada(Guid fazendaId, Guid cicloId, [FromBody] EntradaDaEngordaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new EntradaDaEngordaCommand(cicloId, corpo.Feito), cancelamento);

    /// <summary>O formulário para começar a engorda planejada (a que já começou: 409).</summary>
    [HttpGet("engordas/{cicloId:guid}/comecar")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<ComecarEngordaDto>>> Comecar(Guid fazendaId, Guid cicloId, CancellationToken cancelamento) =>
        Responder(new ComecarEngordaQuery(cicloId), cancelamento);

    /// <summary>Começa a engorda: o lote vai para o curral no dia da entrada, com o peso de entrada.</summary>
    [HttpPost("engordas/{cicloId:guid}/comecar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "começou uma engorda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ComecarEngorda(Guid fazendaId, Guid cicloId, [FromBody] ComecarEngordaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new ComecarEngordaCommand(cicloId, corpo.Lote, corpo.Curral, corpo.Data, corpo.PesoEntrada, corpo.Entrada), cancelamento);

    /// <summary>O trato do dia (<c>data</c>: outro dia já passado). O vaqueiro também abre; fora de andamento vem <c>semTrato</c>.</summary>
    [HttpGet("engordas/{cicloId:guid}/hoje")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<TratoDoDiaDto>>> Hoje(Guid fazendaId, Guid cicloId, [FromQuery] DateOnly? data, CancellationToken cancelamento) =>
        Responder(new TratoDoDiaQuery(cicloId, data), cancelamento);

    /// <summary>Lança (com <c>envio</c>) ou corrige (com a <c>versao</c>) o trato de um dia. O vaqueiro também lança.</summary>
    [HttpPost("engordas/{cicloId:guid}/tratos")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "lançou ou corrigiu o trato do dia de uma engorda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Trato(Guid fazendaId, Guid cicloId, [FromBody] TratoRequest corpo, CancellationToken cancelamento) =>
        Responder(new TratoCommand(cicloId, corpo.Data, corpo.Cocho, corpo.Fezes, corpo.Doentes, corpo.Bebedouro, corpo.Sobra, corpo.Kg, corpo.Envio,
            corpo.Versao), cancelamento);

    /// <summary>
    /// "Vender, segurar ou confinar?" de uma engorda planejada: <c>lote</c> escolhe o lote no pasto; <c>lote=</c> vazio, um
    /// lote como o do plano; sem <c>lote</c>, o lote do plano. A que já começou: 409.
    /// </summary>
    [HttpGet("engordas/{cicloId:guid}/comparar")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<CompararEngordaDto>>> Comparar(Guid fazendaId, Guid cicloId, [FromQuery] string? lote, CancellationToken cancelamento) =>
        Responder(new CompararEngordaQuery(cicloId, Guid.TryParse(lote, out var escolhido) ? escolhido : null, Request.Query.ContainsKey("lote")),
            cancelamento);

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
