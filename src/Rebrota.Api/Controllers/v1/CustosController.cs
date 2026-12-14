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
/// Gastos: o mês (custos fixos, despesas, ração e idas à fazenda, a parte de cada lote), os custos fixos, as despesas, a
/// ida à fazenda com os caminhos salvos e o relatório financeiro do ano. Tela de dinheiro (o vaqueiro não vê) e dado do
/// produtor. No protótipo eram <c>/fazenda/{id}/custos</c> (+ <c>/fixos</c>, <c>/novo</c>, <c>/{custo}</c>,
/// <c>/despesas</c>, <c>/despesas/nova</c>, <c>/despesas/{despesa}</c>, <c>/deslocamento/nova</c>,
/// <c>/deslocamento/{despesa}</c>, <c>/caminhos</c>, <c>/relatorio</c>).
/// </summary>
[Route("api/v1/fazendas/{fazendaId:guid}/custos")]
public sealed class CustosController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>A aba Gastos (<c>mes</c> "2026-11"; <c>lote</c> destacado).</summary>
    [HttpGet]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<GastosDto>>> Gastos(Guid fazendaId, [FromQuery] string? mes, [FromQuery] Guid? lote, CancellationToken cancelamento) =>
        Responder(new GastosQuery(mes, lote), cancelamento);

    /// <summary>Os gastos de todo mês (<c>categoria</c>, <c>situacao</c>: valendo, parados, excluidos; <c>pagina</c>).</summary>
    [HttpGet("fixos")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<CustosFixosDto>>> Fixos(Guid fazendaId, [FromQuery] string? categoria, [FromQuery] string? situacao,
        [FromQuery] int? pagina, CancellationToken cancelamento) =>
        Responder(new CustosFixosQuery(categoria, situacao, pagina), cancelamento);

    /// <summary>Um custo fixo novo.</summary>
    [HttpGet("fixos/novo")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<CustoFixoFormDto>>> NovoCusto(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new CustoFixoQuery(null), cancelamento);

    /// <summary>Um custo fixo aberto para corrigir (excluído: só consulta), com o histórico.</summary>
    [HttpGet("fixos/{custoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<CustoFixoFormDto>>> Custo(Guid fazendaId, long custoId, CancellationToken cancelamento) =>
        Responder(new CustoFixoQuery(custoId), cancelamento);

    /// <summary>Lança um custo fixo (com o <c>envio</c>).</summary>
    [HttpPost("fixos")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "lançou ou corrigiu um custo fixo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> LancarCusto(Guid fazendaId, [FromBody] CustoFixoRequest corpo, CancellationToken cancelamento) =>
        Responder(new CustoFixoCommand(null, corpo.Categoria, corpo.Descricao, corpo.Valor, corpo.Mes, corpo.TodoMes ?? true, corpo.Envio, null), cancelamento);

    /// <summary>Corrige o custo fixo no lugar (com a <c>versao</c>: 409 se outra pessoa corrigiu antes).</summary>
    [HttpPut("fixos/{custoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "lançou ou corrigiu um custo fixo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirCusto(Guid fazendaId, long custoId, [FromBody] CustoFixoRequest corpo, CancellationToken cancelamento) =>
        Responder(new CustoFixoCommand(custoId, corpo.Categoria, corpo.Descricao, corpo.Valor, corpo.Mes, corpo.TodoMes ?? true, null, corpo.Versao), cancelamento);

    /// <summary>Para o custo que se repete (vale até este mês).</summary>
    [HttpPost("fixos/{custoId:long}/parar")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "parou um custo fixo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> PararCusto(Guid fazendaId, long custoId, CancellationToken cancelamento) =>
        Responder(new PararCustoFixoCommand(custoId), cancelamento);

    /// <summary>Exclui o custo fixo (sai dos totais, fica guardado).</summary>
    [HttpDelete("fixos/{custoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "excluiu um custo fixo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirCusto(Guid fazendaId, long custoId, CancellationToken cancelamento) =>
        Responder(new ExcluirCustoFixoCommand(custoId), cancelamento);

    /// <summary>As despesas (<c>categoria</c>; <c>lote</c> ou "fazenda"; <c>mes</c> "2026-11"; <c>excluidas</c>; <c>pagina</c>).</summary>
    [HttpGet("despesas")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<DespesasDto>>> Despesas(Guid fazendaId, [FromQuery] string? categoria, [FromQuery] string? lote, [FromQuery] string? mes,
        [FromQuery] bool excluidas, [FromQuery] int? pagina, CancellationToken cancelamento) =>
        Responder(new DespesasQuery(categoria, lote, mes, excluidas, pagina), cancelamento);

    /// <summary>Uma despesa nova (de outra tela: <c>lote</c>, <c>engorda</c>, <c>categoria</c>, <c>descricao</c>, <c>estrutura</c>, <c>obra</c>).</summary>
    [HttpGet("despesas/nova")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<DespesaFormDto>>> NovaDespesa(Guid fazendaId, [FromQuery] Guid? lote, [FromQuery] Guid? engorda,
        [FromQuery] string? categoria, [FromQuery] string? descricao, [FromQuery] long? estrutura, [FromQuery] long? obra, CancellationToken cancelamento) =>
        Responder(new DespesaQuery(null, lote, engorda, categoria, descricao, estrutura, obra), cancelamento);

    /// <summary>Uma despesa aberta para corrigir (excluída: só consulta; a ida à fazenda abre em <c>deslocamento</c>).</summary>
    [HttpGet("despesas/{despesaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<DespesaFormDto>>> Despesa(Guid fazendaId, long despesaId, CancellationToken cancelamento) =>
        Responder(new DespesaQuery(despesaId, null, null, null, null, null, null), cancelamento);

    /// <summary>Lança uma despesa (com o <c>envio</c>; antes confere se o gasto já está nas contas).</summary>
    [HttpPost("despesas")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "lançou ou corrigiu uma despesa")]
    public Task<ActionResult<BaseResult<AvisoDto>>> LancarDespesa(Guid fazendaId, [FromBody] DespesaRequest corpo, CancellationToken cancelamento) =>
        Responder(Despesa(null, corpo), cancelamento);

    /// <summary>Corrige a despesa no lugar (com a <c>versao</c>).</summary>
    [HttpPut("despesas/{despesaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "lançou ou corrigiu uma despesa")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirDespesa(Guid fazendaId, long despesaId, [FromBody] DespesaRequest corpo, CancellationToken cancelamento) =>
        Responder(Despesa(despesaId, corpo), cancelamento);

    /// <summary>Exclui a despesa (sai dos totais, fica guardada).</summary>
    [HttpDelete("despesas/{despesaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "excluiu uma despesa")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirDespesa(Guid fazendaId, long despesaId, CancellationToken cancelamento) =>
        Responder(new ExcluirDespesaCommand(despesaId, false), cancelamento);

    /// <summary>Uma ida à fazenda nova (o caminho mais usado e como foi a última ida já vêm).</summary>
    [HttpGet("deslocamento/nova")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<DeslocamentoFormDto>>> NovaIda(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new DeslocamentoQuery(null), cancelamento);

    /// <summary>Uma ida à fazenda aberta para corrigir (excluída: só consulta).</summary>
    [HttpGet("deslocamento/{idaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<DeslocamentoFormDto>>> Ida(Guid fazendaId, long idaId, CancellationToken cancelamento) =>
        Responder(new DeslocamentoQuery(idaId), cancelamento);

    /// <summary>Lança a ida à fazenda (com o <c>envio</c>).</summary>
    [HttpPost("deslocamento")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "lançou ou corrigiu uma ida à fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> LancarIda(Guid fazendaId, [FromBody] DeslocamentoRequest corpo, CancellationToken cancelamento) =>
        Responder(Ida(null, corpo), cancelamento);

    /// <summary>Corrige a ida à fazenda no lugar (com a <c>versao</c>).</summary>
    [HttpPut("deslocamento/{idaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "lançou ou corrigiu uma ida à fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirIda(Guid fazendaId, long idaId, [FromBody] DeslocamentoRequest corpo, CancellationToken cancelamento) =>
        Responder(Ida(idaId, corpo), cancelamento);

    /// <summary>Exclui a ida à fazenda (sai dos totais, fica guardada).</summary>
    [HttpDelete("deslocamento/{idaId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "excluiu uma ida à fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirIda(Guid fazendaId, long idaId, CancellationToken cancelamento) =>
        Responder(new ExcluirDespesaCommand(idaId, true), cancelamento);

    /// <summary>Os caminhos salvos da ida à fazenda.</summary>
    [HttpGet("caminhos")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<CaminhosDto>>> Caminhos(Guid fazendaId, CancellationToken cancelamento) =>
        Responder(new CaminhosQuery(), cancelamento);

    /// <summary>Salva um caminho (de onde sai e os km de ida).</summary>
    [HttpPost("caminhos")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "salvou ou corrigiu um caminho da ida à fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> SalvarCaminho(Guid fazendaId, [FromBody] CaminhoRequest corpo, CancellationToken cancelamento) =>
        Responder(new CaminhoCommand(null, corpo.Origem, corpo.KmIda), cancelamento);

    /// <summary>Corrige o caminho (as viagens já lançadas guardam os km que usaram).</summary>
    [HttpPut("caminhos/{caminhoId:long}")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "salvou ou corrigiu um caminho da ida à fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirCaminho(Guid fazendaId, long caminhoId, [FromBody] CaminhoRequest corpo, CancellationToken cancelamento) =>
        Responder(new CaminhoCommand(caminhoId, corpo.Origem, corpo.KmIda), cancelamento);

    /// <summary>Tira o caminho da lista ou o põe de volta (nada se apaga).</summary>
    [HttpPut("caminhos/{caminhoId:long}/lista")]
    [AcessoFazenda(UsoDaFazenda.Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "tirou ou voltou um caminho da ida à fazenda")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CaminhoNaLista(Guid fazendaId, long caminhoId, [FromBody] CaminhoNaListaRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new CaminhoNaListaCommand(caminhoId, corpo.Ativo), cancelamento);

    /// <summary>O relatório financeiro do ano (<c>ano</c>).</summary>
    [HttpGet("relatorio")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<ActionResult<BaseResult<RelatorioFinanceiroDto>>> Relatorio(Guid fazendaId, [FromQuery] int? ano, CancellationToken cancelamento) =>
        Responder(new RelatorioFinanceiroQuery(ano), cancelamento);

    /// <summary>A planilha do relatório do ano (CSV para o Excel em português).</summary>
    [HttpGet("relatorio/planilha")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<IActionResult> Planilha(Guid fazendaId, [FromQuery] int? ano, CancellationToken cancelamento) =>
        Arquivo(new PlanilhaFinanceiraQuery(ano), cancelamento);

    /// <summary>O relatório do ano em PDF, com a marca do Rebrota: totais, destaques, gráfico, mês a mês, por tipo e por lote.</summary>
    [HttpGet("relatorio/pdf")]
    [AcessoFazenda(UsoDaFazenda.Ler, DadosDoProdutor = true, Dinheiro = true)]
    public Task<IActionResult> Pdf(Guid fazendaId, [FromQuery] int? ano, CancellationToken cancelamento) =>
        Arquivo(new PdfFinanceiroQuery(ano), cancelamento, guardar: false);

    private static DespesaCommand Despesa(long? despesa, DespesaRequest c) => new(despesa, c.Categoria, c.Descricao, c.Valor, c.Data, c.Lote, c.Engorda, c.Obra,
        c.Dias, c.ValorDiaria, c.Estrutura, c.OutroGasto, c.Parecida, c.EscolhaCompra, c.Envio, despesa is null ? null : c.Versao);

    private static DeslocamentoCommand Ida(long? despesa, DeslocamentoRequest c) => new(despesa, c.Data, c.Valor, c.Caminho, c.Origem, c.KmIda, c.SalvarCaminho,
        c.Meio, c.Veiculo, c.SoIda, c.Consumo, c.Combustivel, c.PrecoLitro, c.Desgaste, c.Pedagio, c.Alimentacao, c.Descricao, despesa is null ? c.Envio : null,
        despesa is null ? null : c.Versao);
}
