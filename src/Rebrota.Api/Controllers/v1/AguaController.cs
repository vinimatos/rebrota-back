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

/// <summary>
/// A água da fazenda: as represas (do satélite e as cadastradas pelo produtor), o que ele informa sobre cada uma e a
/// qualidade da água. Represa de outra fazenda responde 404.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/agua")]
public sealed class AguaController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>As fichas das represas, a que pede mais atenção primeiro, com os lotes que bebem em cada uma.</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<AguaDto>>> Obter(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new AguaQuery(), cancelamento);

    /// <summary>Marca (ou desmarca) que a fazenda tem água salobra ou dessalinizador.</summary>
    [HttpPut("salobra")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "marcou se a água da fazenda é salobra")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Salobra(Guid fazendaId, [FromBody] SalobraRequest corpo, CancellationToken cancelamento) =>
        Responder(new MarcarAguaSalobraCommand(corpo.Salobra), cancelamento);

    /// <summary>O formulário de represa nova: os pastos, o mapa e o código do envio.</summary>
    [HttpGet("represas/nova")]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<NovaRepresaDto>>> Nova(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new NovaRepresaQuery(), cancelamento);

    /// <summary>Cadastra a represa que o satélite não vê. Funciona sem sinal: o <c>envio</c> vira o id da represa.</summary>
    [HttpPost("represas")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "cadastrou uma represa")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Cadastrar(Guid fazendaId, [FromBody] NovaRepresaRequest corpo, CancellationToken cancelamento) =>
        Responder(new CadastrarRepresaCommand(corpo.Nome, corpo.Pasto, corpo.Tamanho, corpo.Profundidade, corpo.Nivel, corpo.Envio,
            corpo.Latitude, corpo.Longitude, corpo.SemPonto), cancelamento);

    /// <summary>"Não é represa? Tirar da lista" (nada se apaga).</summary>
    [HttpPost("represas/{represaId:guid}/tirar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "tirou uma represa da lista")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Tirar(Guid fazendaId, Guid represaId, CancellationToken cancelamento) =>
        Responder(new TirarRepresaCommand(represaId), cancelamento);

    /// <summary>A represa tirada volta para a lista.</summary>
    [HttpPost("represas/{represaId:guid}/voltar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "voltou uma represa para a lista")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Voltar(Guid fazendaId, Guid represaId, CancellationToken cancelamento) =>
        Responder(new VoltarRepresaCommand(represaId), cancelamento);

    /// <summary>Quantos metros tem no meio quando cheia (como a pessoa digitou: "2,5").</summary>
    [HttpPut("represas/{represaId:guid}/profundidade")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "informou a profundidade de uma represa")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Profundidade(Guid fazendaId, Guid represaId, [FromBody] ProfundidadeRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new ProfundidadeRepresaCommand(represaId, corpo.Profundidade), cancelamento);

    /// <summary>Quais lotes bebem na represa.</summary>
    [HttpPut("represas/{represaId:guid}/lotes")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "marcou quais lotes bebem numa represa")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Lotes(Guid fazendaId, Guid represaId, [FromBody] LotesDaRepresaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new LotesDaRepresaCommand(represaId, corpo.Lotes ?? []), cancelamento);

    /// <summary>"Como está a água hoje?" da represa que o satélite não vê.</summary>
    [HttpPut("represas/{represaId:guid}/nivel")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "informou o nível de uma represa")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Nivel(Guid fazendaId, Guid represaId, [FromBody] NivelRequest corpo, CancellationToken cancelamento) =>
        Responder(new NivelRepresaCommand(represaId, corpo.Nivel, corpo.Envio), cancelamento);

    /// <summary>A represa do satélite está (ou não) coberta de plantas.</summary>
    [HttpPut("represas/{represaId:guid}/coberta")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "marcou uma represa como coberta de plantas")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Coberta(Guid fazendaId, Guid represaId, [FromBody] CobertaRequest corpo, CancellationToken cancelamento) =>
        Responder(new CobertaRepresaCommand(represaId, corpo.Coberta), cancelamento);

    /// <summary>Tamanho quando cheia da represa cadastrada (em tarefas; vazio apaga).</summary>
    [HttpPut("represas/{represaId:guid}/tamanho")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "informou o tamanho de uma represa")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Tamanho(Guid fazendaId, Guid represaId, [FromBody] TamanhoRequest corpo, CancellationToken cancelamento) =>
        Responder(new TamanhoRepresaCommand(represaId, corpo.Tamanho), cancelamento);

    /// <summary>A marca de hoje da represa cadastrada e o mapa para marcar o lugar certo.</summary>
    [HttpGet("represas/{represaId:guid}/ponto")]
    [AcessoFazenda(UsoDaFazenda.Ler)]
    public Task<ActionResult<BaseResult<MarcarRepresaDto>>> Ponto(Guid fazendaId, Guid represaId, CancellationToken cancelamento) =>
        Responder(new MarcarRepresaQuery(represaId), cancelamento);

    /// <summary>Marca o lugar certo da represa cadastrada (toque no mapa ou GPS).</summary>
    [HttpPut("represas/{represaId:guid}/ponto")]
    [AcessoFazenda(UsoDaFazenda.Gravar, Trilha = "marcou no mapa o lugar de uma represa")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Marcar(Guid fazendaId, Guid represaId, [FromBody] PontoRequest corpo, CancellationToken cancelamento) =>
        Responder(new MarcarRepresaCommand(represaId, corpo.Latitude, corpo.Longitude), cancelamento);

    /// <summary>As análises de laboratório, a ficha e o sal de cada fonte e os pastos longe da água.</summary>
    [HttpGet("qualidade")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true)]
    public Task<ActionResult<BaseResult<QualidadeAguaDto>>> Qualidade(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new QualidadeAguaQuery(), cancelamento);

    /// <summary>Guarda uma análise como veio no laudo. Funciona sem sinal (campo <c>envio</c>).</summary>
    [HttpPost("qualidade")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "guardou uma análise da água")]
    public Task<ActionResult<BaseResult<AvisoDto>>> RegistrarAnalise(Guid fazendaId, [FromBody] AnaliseAguaRequest corpo, CancellationToken cancelamento) =>
        Responder(new RegistrarAnaliseAguaCommand(corpo.Fonte, corpo.Data, corpo.Laboratorio, corpo.Salinidade, corpo.Ph, corpo.Solidos,
            corpo.Conclusao, corpo.Observacao, corpo.Envio), cancelamento);

    /// <summary>A ficha da fonte no dia (o que se vê na beira da água). Responder de novo no mesmo dia troca a do dia.</summary>
    [HttpPut("qualidade/ficha")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "respondeu a ficha de uma fonte de água")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Ficha(Guid fazendaId, [FromBody] FichaFonteRequest corpo, CancellationToken cancelamento) =>
        Responder(new SalvarFichaFonteCommand(corpo.Fonte, corpo.Data, corpo.Respostas), cancelamento);

    /// <summary>Guarda a leitura do medidor de sal. Funciona sem sinal (campo <c>envio</c>).</summary>
    [HttpPost("qualidade/sal")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "mediu o sal da água")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Sal(Guid fazendaId, [FromBody] MedidaSalRequest corpo, CancellationToken cancelamento) =>
        Responder(new RegistrarMedidaSalCommand(corpo.Fonte, corpo.Data, corpo.Valor, corpo.Unidade, corpo.Envio), cancelamento);

    /// <summary>Exclui uma medida do sal.</summary>
    [HttpDelete("qualidade/sal/{medidaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "excluiu uma medida do sal da água")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirSal(Guid fazendaId, long medidaId, CancellationToken cancelamento) =>
        Responder(new ExcluirMedidaSalCommand(medidaId), cancelamento);

    /// <summary>Exclui uma análise.</summary>
    [HttpDelete("qualidade/{analiseId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Trilha = "excluiu uma análise da água")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirAnalise(Guid fazendaId, long analiseId, CancellationToken cancelamento) =>
        Responder(new ExcluirAnaliseAguaCommand(analiseId), cancelamento);
}
