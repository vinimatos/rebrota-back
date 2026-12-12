using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Configurations;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// A consulta por CAR e pela localização (porta de <c>Pages/Consulta</c>): técnico de campo, agente de crédito,
/// administrador e suporte (política <see cref="AutenticacaoConfig.PoliticaConsulta"/>; o produtor recebe 403).
/// </summary>
[Route("api/v1/consulta")]
[Authorize(Policy = AutenticacaoConfig.PoliticaConsulta)]
public sealed class ConsultaController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    private const long LimiteDoFormulario = RepositorioRetornos.TamanhoMaximoFoto + 1024 * 1024;

    /// <summary>A tela: o que o relatório traz, os pontos à espera, as respostas dos produtores e "Minhas consultas" (<c>?busca&amp;filtro</c>).</summary>
    [HttpGet]
    public Task<ActionResult<BaseResult<ConsultasDto>>> Consultas([FromQuery] string? busca, [FromQuery] string? filtro, CancellationToken cancelamento) =>
        Responder(new ConsultasQuery(busca, filtro), cancelamento);

    /// <summary>Consultar pelo número do CAR: o aviso com o link do relatório (reaproveitada: <c>jaRegistrado</c>). Erro no campo <c>numero</c>.</summary>
    [HttpPost]
    public Task<ActionResult<BaseResult<AvisoDto>>> Consultar([FromBody] ConsultarCarRequest corpo, CancellationToken cancelamento) =>
        Responder(new ConsultarCarCommand(corpo.Numero, corpo.DeNovo), cancelamento);

    /// <summary>O ponto marcado na fazenda: grava e busca o CAR. O aviso leva ao relatório ou ao ponto; o mesmo <c>envio</c> volta com <c>jaRegistrado</c>.</summary>
    [HttpPost("local")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Marcar([FromBody] MarcarPontoRequest corpo, CancellationToken cancelamento) =>
        Responder(new MarcarPontoCommand(corpo.Lat, corpo.Lon, corpo.Precisao, corpo.MarcadoEm, corpo.Nota, corpo.Envio), cancelamento);

    /// <summary>Um ponto marcado: esperando a busca, os CARs para escolher, nenhum ou já consultado (com o link).</summary>
    [HttpGet("local/{localId:guid}")]
    public Task<ActionResult<BaseResult<PontoDaConsultaDto>>> Ponto(Guid localId, CancellationToken cancelamento) =>
        Responder(new PontoDaConsultaQuery(localId), cancelamento);

    /// <summary>Buscar de novo o CAR do ponto (o SICAR estava fora do ar ou passou do limite por hora). Só quem marcou.</summary>
    [HttpPost("local/{localId:guid}/buscar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> BuscarDeNovo(Guid localId, CancellationToken cancelamento) =>
        Responder(new BuscarPontoDeNovoCommand(localId), cancelamento);

    /// <summary>Escolher um dos CARs achados em volta do ponto: faz a consulta dele. Fora da lista: campo <c>codigo</c>.</summary>
    [HttpPost("local/{localId:guid}/escolher")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Escolher(Guid localId, [FromBody] EscolherCarRequest corpo, CancellationToken cancelamento) =>
        Responder(new EscolherCarDoPontoCommand(localId, corpo.Codigo), cancelamento);

    /// <summary>
    /// O relatório de uma consulta: o relatório montado, os mapas, os pontos marcados no local, as anotações e, para quem
    /// consultou, os envios ao produtor, as fazendas da equipe e os pedidos para ver os dados. De outra pessoa: 404.
    /// </summary>
    [HttpGet("{consultaId:guid}")]
    public Task<ActionResult<BaseResult<RelatorioDaConsultaDto>>> Relatorio(Guid consultaId, CancellationToken cancelamento) =>
        Responder(new RelatorioDaConsultaQuery(consultaId), cancelamento);

    /// <summary>Enviar o relatório ao produtor, pelo celular dele ou por uma fazenda da equipe (o dono recebe). Já está com ele: <c>jaRegistrado</c>.</summary>
    [HttpPost("{consultaId:guid}/envios")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Enviar(Guid consultaId, [FromBody] EnviarRelatorioRequest corpo, CancellationToken cancelamento) =>
        Responder(new EnviarRelatorioCommand(consultaId, corpo.Celular, corpo.FazendaId, corpo.Envio), cancelamento);

    /// <summary>Retirar um envio do relatório. Já respondido ou retirado: 409.</summary>
    [HttpDelete("{consultaId:guid}/envios/{envioId:long}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Retirar(Guid consultaId, long envioId, CancellationToken cancelamento) =>
        Responder(new RetirarEnvioCommand(consultaId, envioId), cancelamento);

    /// <summary>Agente de crédito: pedir para ver os dados da fazenda (o produtor escolhe as partes no aceite). Já pediu: <c>jaRegistrado</c>.</summary>
    [HttpPost("{consultaId:guid}/pedidos-de-dados")]
    public Task<ActionResult<BaseResult<AvisoDto>>> PedirDados(Guid consultaId, [FromBody] EnviarRelatorioRequest corpo, CancellationToken cancelamento) =>
        Responder(new PedirDadosCommand(consultaId, corpo.Celular, corpo.FazendaId, corpo.Envio), cancelamento);

    /// <summary>Anotar a visita: texto e foto opcional (<c>multipart</c>), com o <c>envio</c>. As anotações não se alteram nem se apagam.</summary>
    [HttpPost("{consultaId:guid}/notas")]
    [RequestSizeLimit(LimiteDoFormulario)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<AvisoDto>>> Anotar(Guid consultaId, [FromForm] AnotarVisitaRequest corpo, CancellationToken cancelamento) =>
        await Responder(new AnotarVisitaCommand(consultaId, corpo.Texto, corpo.Envio, await FotoAsync(corpo.Foto, cancelamento)), cancelamento);

    /// <summary>A foto de uma anotação: quem fez a consulta e o administrador.</summary>
    [HttpGet("{consultaId:guid}/notas/{notaId:long}/foto")]
    public Task<IActionResult> FotoDaNota(Guid consultaId, long notaId, CancellationToken cancelamento) =>
        Arquivo(new FotoDaNotaQuery(consultaId, notaId), cancelamento);

    /// <summary>"Fazendas que autorizaram": as que valem e os outros pedidos. Só o agente de crédito (os outros perfis: 404).</summary>
    [HttpGet("fazendas")]
    public Task<ActionResult<BaseResult<FazendasQueAutorizaramDto>>> Fazendas(CancellationToken cancelamento) =>
        Responder(new FazendasQueAutorizaramQuery(), cancelamento);

    /// <summary>
    /// O retrato da fazenda: só as partes autorizadas, ao vivo enquanto vale. Cada abertura do agente grava uma leitura por
    /// parte; o administrador abre sem gravar. Sem autorização valendo, ou de outro agente: 404.
    /// </summary>
    [HttpGet("fazendas/{autorizacaoId:long}")]
    public Task<ActionResult<BaseResult<RetratoDaFazendaDto>>> Retrato(long autorizacaoId, CancellationToken cancelamento) =>
        Responder(new RetratoDaFazendaQuery(autorizacaoId), cancelamento);

    /// <summary>Desistir de um pedido ou autorização. Não deu: 409.</summary>
    [HttpPost("fazendas/{autorizacaoId:long}/desistir")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Desistir(long autorizacaoId, CancellationToken cancelamento) =>
        Responder(new DesistirDaAutorizacaoCommand(autorizacaoId), cancelamento);

    /// <summary>Pedir de novo pela mesma fazenda (renovação). Já pediu: <c>jaRegistrado</c>; limite por hora ou o banco recusou: 409.</summary>
    [HttpPost("fazendas/{autorizacaoId:long}/pedir-de-novo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> PedirDeNovo(long autorizacaoId, [FromBody] PedirDeNovoRequest corpo, CancellationToken cancelamento) =>
        Responder(new PedirDeNovoCommand(autorizacaoId, corpo.Envio), cancelamento);

    private static async Task<FotoEnviada?> FotoAsync(IFormFile? foto, CancellationToken cancelamento)
    {
        if (foto is not { Length: > 0 }) return null;
        if (foto.Length > RepositorioRetornos.TamanhoMaximoFoto) return new FotoEnviada(foto.ContentType, foto.Length, null);
        using var memoria = new MemoryStream();
        await foto.CopyToAsync(memoria, cancelamento);
        return new FotoEnviada(foto.ContentType, foto.Length, memoria.ToArray());
    }
}
