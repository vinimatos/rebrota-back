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
/// O cuidado do dia a dia com o lote: o que ele come, a nota do corpo, a água, a cor do olho (cabras e ovelhas), a raça
/// e a fase das fêmeas, os animais pelo brinco e a folha da guia de trânsito. Dado do produtor (o administrador comum
/// não vê). No protótipo eram as telas <c>/lote/{id}/...</c>.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/lotes/{loteId:guid}")]
public sealed class CuidadosDoLoteController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>"O que ele come": os tipos, a referência de campo, os preços do estoque e os protocolos.</summary>
    [HttpGet("racao")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<RacaoDto>>> ParaRacao(Guid fazendaId, Guid loteId, [FromQuery] long? trocar, [FromQuery] long? corrigir,
        CancellationToken cancelamento) =>
        Responder(new RacaoQuery(loteId, trocar, corrigir), cancelamento);

    /// <summary>Começa, troca ou corrige o que o lote come (o reenvio do celular não grava de novo).</summary>
    [HttpPost("racao")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "mudou o que um lote come")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Racao(Guid fazendaId, Guid loteId, [FromBody] RacaoRequest corpo, CancellationToken cancelamento) =>
        Responder(new RacaoCommand(loteId, [.. (corpo.Itens ?? []).Select(i => new ItemRacao(i.Tipo, i.Marcado, i.Nome, i.Kg, i.Preco, i.ProtocoloId, i.PeloLote,
            i.Quantidade, i.KgSaco, i.TemUreia))],
            corpo.Desde, corpo.Envio, corpo.Trocar, corpo.Corrigir), cancelamento);

    /// <summary>
    /// A resposta de um toque sobre a comida do lote ("O que o lote come no cocho hoje?", a troca combinada e "Já
    /// passou?"): as perguntas vêm de <c>GET comida-dos-lotes/perguntas</c>.
    /// </summary>
    [HttpPost("comida/resposta")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "respondeu o que um lote come")]
    public Task<ActionResult<BaseResult<AvisoDto>>> RespostaDaComida(Guid fazendaId, Guid loteId, [FromBody] RespostaDaComidaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new RespostaDaComidaCommand(loteId, corpo.Resposta, corpo.SuplementoId, corpo.DepoisDe, corpo.TrocaId), cancelamento);

    /// <summary>A nota do corpo: as notas para escolher.</summary>
    [HttpGet("escore")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<EscoreDto>>> ParaEscore(Guid fazendaId, Guid loteId, CancellationToken cancelamento) =>
        Responder(new EscoreQuery(loteId), cancelamento);

    /// <summary>Dá a nota do corpo do lote.</summary>
    [HttpPost("escore")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "deu a nota do corpo de um lote")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Escore(Guid fazendaId, Guid loteId, [FromBody] EscoreRequest corpo, CancellationToken cancelamento) =>
        Responder(new EscoreCommand(loteId, corpo.Nota, corpo.Data, corpo.Animais, corpo.Observacao, corpo.Envio), cancelamento);

    /// <summary>A água do lote: as águas da fazenda, onde bebe hoje e a reserva (<c>nova</c>: a represa recém-cadastrada).</summary>
    [HttpGet("agua")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<AguaDoLoteDto>>> ParaAgua(Guid fazendaId, Guid loteId, [FromQuery] Guid? nova, CancellationToken cancelamento) =>
        Responder(new AguaDoLoteQuery(loteId, nova), cancelamento);

    /// <summary>Diz onde o lote bebe hoje e a reserva.</summary>
    [HttpPut("agua")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "mudou a água reserva de um lote")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Agua(Guid fazendaId, Guid loteId, [FromBody] AguaDoLoteRequest corpo, CancellationToken cancelamento) =>
        Responder(new AguaDoLoteCommand(loteId, corpo.Fontes ?? [], corpo.Reserva), cancelamento);

    /// <summary>A cor do olho (Famacha), com o histórico.</summary>
    [HttpGet("famacha")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<FamachaDto>>> ParaFamacha(Guid fazendaId, Guid loteId, CancellationToken cancelamento) =>
        Responder(new FamachaQuery(loteId), cancelamento);

    /// <summary>Lança uma conferência da cor do olho.</summary>
    [HttpPost("famacha")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "lançou a cor do olho de um lote")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Famacha(Guid fazendaId, Guid loteId, [FromBody] FamachaRequest corpo, CancellationToken cancelamento) =>
        Responder(new FamachaCommand(loteId, corpo.Notas ?? [], corpo.Data, corpo.Observacao, corpo.Envio), cancelamento);

    /// <summary>Tira a conferência lançada por engano (fica guardada).</summary>
    [HttpDelete("famacha/{conferenciaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "tirou uma conferência da cor do olho")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TirarFamacha(Guid fazendaId, Guid loteId, long conferenciaId, CancellationToken cancelamento) =>
        Responder(new TirarFamachaCommand(loteId, conferenciaId), cancelamento);

    /// <summary>"Dados para a guia de trânsito": quantos animais vão (todos, quando não vem) e para quê.</summary>
    [HttpGet("guia")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<GuiaDto>>> Guia(Guid fazendaId, Guid loteId, [FromQuery] int? animais,
        [FromQuery] FinalidadeGuia finalidade = FinalidadeGuia.Abate, CancellationToken cancelamento = default) =>
        Responder(new GuiaQuery(loteId, animais, finalidade), cancelamento);

    /// <summary>Raça, fase das fêmeas e descarte.</summary>
    [HttpGet("detalhe")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<DetalheDoLoteDto>>> ParaDetalhe(Guid fazendaId, Guid loteId, CancellationToken cancelamento) =>
        Responder(new DetalheDoLoteQuery(loteId), cancelamento);

    /// <summary>Grava a raça, a fase das fêmeas e o descarte (corrige no lugar).</summary>
    [HttpPut("detalhe")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "contou a raça e a fase das fêmeas de um lote")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Detalhe(Guid fazendaId, Guid loteId, [FromBody] DetalheDoLoteRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new DetalheDoLoteCommand(loteId, corpo.Raca, corpo.Prenhes, corpo.Paridas, corpo.Vazias, corpo.Improdutivos, corpo.PesoAbate), cancelamento);

    /// <summary>Os animais do lote pelo brinco e as médias que podem virar pesagem do lote.</summary>
    [HttpGet("animais")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<AnimaisDoLoteDto>>> Animais(Guid fazendaId, Guid loteId, CancellationToken cancelamento) =>
        Responder(new AnimaisDoLoteQuery(loteId), cancelamento);

    /// <summary>Cadastra um animal (funciona sem sinal).</summary>
    [HttpPost("animais")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "cadastrou um animal")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CadastrarAnimal(Guid fazendaId, Guid loteId, [FromBody] AnimalRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new CadastrarAnimalCommand(loteId, corpo.Brinco, corpo.Sexo, corpo.Raca, corpo.Nascimento, corpo.Envio), cancelamento);

    /// <summary>Usa a média dos animais pesados no dia como pesagem do lote.</summary>
    [HttpPost("animais/media")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "usou a média dos animais como pesagem do lote")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Media(Guid fazendaId, Guid loteId, [FromBody] MediaDosAnimaisRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new MediaDosAnimaisCommand(loteId, corpo.Dia ?? default), cancelamento);
}
