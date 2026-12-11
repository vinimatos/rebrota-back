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
/// As cercas dos pastos: "Separar pastos" (dividir), "Tirar cerca" (juntar) e "Mudar cerca de lugar". Só o dono, o
/// gerente e o suporte (o vaqueiro e o administrador comum não acham). As prévias não gravam nada da fazenda (mas, como toda rota que não é GET, pedem quem grava e entram na trilha do suporte); o mapa
/// (GeoJSON em EPSG:4674) já vem montado para cada passo.
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}")]
public sealed class CercasController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>"Separar pastos": as áreas, as divisões que dá para desfazer ou refazer e as cercas começadas.</summary>
    [HttpGet("dividir")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, SemVaqueiro = true)]
    public Task<ActionResult<BaseResult<DividirDto>>> Dividir(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new DividirQuery(), cancelamento);

    /// <summary>A marcação da cerca de uma área (<c>refazer</c>: a divisão que a nova troca).</summary>
    [HttpGet("dividir/{areaId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, SemVaqueiro = true)]
    public Task<ActionResult<BaseResult<MarcarDivisaoDto>>> MarcarDivisao(Guid fazendaId, Guid areaId, [FromQuery] Guid? refazer,
        CancellationToken cancelamento) =>
        Responder(new MarcarDivisaoQuery(areaId, refazer), cancelamento);

    /// <summary>"Terminar cerca": corta sem gravar e devolve as duas partes, os nomes sugeridos e os lotes da área.</summary>
    [HttpPost("dividir/{areaId:guid}/previa")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "conferiu como fica uma área separada (sem gravar)")]
    public Task<ActionResult<BaseResult<PreviaDivisaoDto>>> PreverDivisao(Guid fazendaId, Guid areaId, [FromQuery] Guid? refazer,
        [FromBody] LinhaRequest corpo, CancellationToken cancelamento) =>
        Responder(new PreverDivisaoCommand(areaId, refazer, corpo.Linha), cancelamento);

    /// <summary>Grava a divisão (<c>refazer</c>: troca a divisão que já valia).</summary>
    [HttpPost("dividir/{areaId:guid}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "separou uma área no mapa")]
    public Task<ActionResult<BaseResult<AvisoDto>>> DividirArea(Guid fazendaId, Guid areaId, [FromQuery] Guid? refazer, [FromBody] DividirRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new DividirAreaCommand(areaId, refazer, corpo.Linha, corpo.NomeA, corpo.NomeB, corpo.ParteDoLote ?? []), cancelamento);

    /// <summary>Guarda a cerca começada enquanto se marca (sem pontos: apaga). Dá para continuar depois, até em outro celular.</summary>
    [HttpPut("dividir/{areaId:guid}/rascunho")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "guardou uma cerca começada")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Rascunho(Guid fazendaId, Guid areaId, [FromBody] LinhaRequest corpo, CancellationToken cancelamento) =>
        Responder(new GuardarRascunhoCommand(areaId, corpo.Linha), cancelamento);

    /// <summary>"Terminar cerca" que o celular barrou (entra na medição dos erros da marcação).</summary>
    [HttpPost("dividir/{areaId:guid}/tentativa")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "tentou terminar uma cerca que o celular barrou")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TentativaDivisao(Guid fazendaId, Guid areaId, [FromBody] TentativaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new RegistrarTentativaCommand("dividir", areaId, corpo.Motivo), cancelamento);

    /// <summary>"Desfazer divisão": a área volta a ser uma só, com os lotes das partes.</summary>
    [HttpPost("divisoes/{divisaoId:guid}/desfazer")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "desfez a divisão de uma área")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Desfazer(Guid fazendaId, Guid divisaoId, CancellationToken cancelamento) =>
        Responder(new DesfazerDivisaoCommand(divisaoId), cancelamento);

    /// <summary>"Tirar cerca": os pastos e as cercas entre vizinhos (<c>cerca</c> ou <c>areas</c>: os já escolhidos).</summary>
    [HttpGet("juntar")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, SemVaqueiro = true)]
    public Task<ActionResult<BaseResult<EscolherCercaDto>>> Juntar(Guid fazendaId, [FromQuery] List<Guid>? areas, [FromQuery] string? cerca,
        CancellationToken cancelamento) =>
        Responder(new EscolherCercaQuery(areas ?? [], cerca), cancelamento);

    /// <summary>"Ver como fica": o pasto junto, sem gravar.</summary>
    [HttpPost("juntar/previa")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "conferiu como fica um pasto junto (sem gravar)")]
    public Task<ActionResult<BaseResult<PreviaJuncaoDto>>> PreverJuncao(Guid fazendaId, [FromBody] CercaRequest corpo, CancellationToken cancelamento) =>
        Responder(new PreverJuncaoCommand(corpo.Areas ?? [], corpo.Cerca), cancelamento);

    /// <summary>"Tirar a cerca": grava o pasto junto (<c>nome</c>).</summary>
    [HttpPost("juntar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "tirou uma cerca (juntou dois pastos)")]
    public Task<ActionResult<BaseResult<AvisoDto>>> JuntarPastos(Guid fazendaId, [FromBody] CercaRequest corpo, CancellationToken cancelamento) =>
        Responder(new JuntarPastosCommand(corpo.Areas ?? [], corpo.Cerca, corpo.Nome), cancelamento);

    /// <summary>"Mudar cerca de lugar": os pastos e as cercas entre vizinhos.</summary>
    [HttpGet("mudar-cerca")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, SemVaqueiro = true)]
    public Task<ActionResult<BaseResult<EscolherCercaDto>>> MudarCerca(Guid fazendaId, [FromQuery] List<Guid>? areas, [FromQuery] string? cerca,
        CancellationToken cancelamento) =>
        Responder(new EscolherCercaQuery(areas ?? [], cerca), cancelamento);

    /// <summary>"Mudar esta cerca": a cerca de hoje entre os dois, pronta para arrastar (<c>linha</c>: a que já estava sendo marcada).</summary>
    [HttpPost("mudar-cerca/marcar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "abriu uma cerca para mudar de lugar (sem gravar)")]
    public Task<ActionResult<BaseResult<MarcarMudancaDto>>> MarcarMudanca(Guid fazendaId, [FromBody] CercaRequest corpo, CancellationToken cancelamento) =>
        Responder(new MarcarMudancaCommand(corpo.Areas ?? [], corpo.Cerca, corpo.Linha), cancelamento);

    /// <summary>"Terminar cerca": os dois pastos com o tamanho novo, sem gravar.</summary>
    [HttpPost("mudar-cerca/previa")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "conferiu como fica uma cerca mudada (sem gravar)")]
    public Task<ActionResult<BaseResult<PreviaMudancaDto>>> PreverMudanca(Guid fazendaId, [FromBody] CercaRequest corpo, CancellationToken cancelamento) =>
        Responder(new PreverMudancaCommand(corpo.Areas ?? [], corpo.Cerca, corpo.Linha), cancelamento);

    /// <summary>"Salvar a cerca nova" (<c>nomeA</c>, <c>nomeB</c>: cada pasto fica com o nome dele, que dá para trocar aqui).</summary>
    [HttpPost("mudar-cerca")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "mudou uma cerca de lugar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Mudar(Guid fazendaId, [FromBody] CercaRequest corpo, CancellationToken cancelamento) =>
        Responder(new MudarCercaCommand(corpo.Areas ?? [], corpo.Cerca, corpo.Linha, corpo.NomeA, corpo.NomeB), cancelamento);

    /// <summary>"Terminar cerca" que o celular barrou, em "Mudar cerca de lugar".</summary>
    [HttpPost("mudar-cerca/tentativa")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, SemVaqueiro = true, Trilha = "tentou terminar uma cerca que o celular barrou")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TentativaMudanca(Guid fazendaId, [FromBody] TentativaRequest corpo, CancellationToken cancelamento) =>
        Responder(new RegistrarTentativaCommand("mudar", null, corpo.Motivo), cancelamento);
}
