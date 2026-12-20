using System.Globalization;
using System.Text;
using MediatR;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using static Rebrota.Api.Application.Servicos.CustosNaTela;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// "Gastos e manutenção", aba Gastos (porta de <c>Custos/Index</c>): o mês escolhido (gasto total, custos fixos por tipo
/// e a parte de cada lote pelo peso) e os gastos do mês numa lista só, o que repete todo mês e o de vez em quando.
/// </summary>
public sealed class GastosQueryHandler(ContextoDaFazenda contexto, RepositorioCustos custos, ServicoCustos regra, RepositorioDespesas despesas,
    RepositorioEstoque estoque, Relogio relogio) : IRequestHandler<GastosQuery, BaseResult<GastosDto>>
{
    public async Task<BaseResult<GastosDto>> Handle(GastosQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var mesAtual = new DateOnly(hoje.Year, hoje.Month, 1);
        // Até o mês que vem (o custo que vai começar); mês inválido: o de agora
        var mes = LerMes(q.Mes) is { } m && m <= mesAtual.AddMonths(1) && m.Year >= 2000 ? m : mesAtual;
        var fixos = (await custos.LancamentosAsync(id, cancelamento)).Where(c => !c.Rastro.Excluido).Select(c => c.Custo).ToList();
        var lotes = await custos.LotesAsync(id, cancelamento);
        var valendo = await despesas.ValendoAsync(id, cancelamento);
        var doMes = regra.DoMes(fixos, lotes, mes, valendo);
        Guid? lote = q.Lote is { } l && lotes.Any(x => x.Id == l) ? l : null;
        var gastos = ServicoCustos.GastosDoMes(fixos, valendo, mes);
        var despesasDoMes = gastos.Where(g => g.Despesa is { EhDeslocamento: false }).Sum(g => g.Valor);
        var racao = (await estoque.ComprasAsync(id, cancelamento)).Where(c => c.Data.Year == mes.Year && c.Data.Month == mes.Month).Sum(c => c.Valor);
        string LinkMes(DateOnly outro)
        {
            var partes = new List<string>();
            if (outro != mesAtual) partes.Add($"mes={TextoMes(outro)}");
            if (lote is { } x) partes.Add($"lote={x}");
            return $"/fazenda/{id}/custos" + (partes.Count == 0 ? "" : "?" + string.Join('&', partes));
        }
        return BaseResult<GastosDto>.CreateSuccess(new(hoje, contexto.SoLeitura, mes, mesAtual, mes.Year > 2000 ? LinkMes(mes.AddMonths(-1)) : null,
            mes < mesAtual.AddMonths(1) ? LinkMes(mes.AddMonths(1)) : null, doMes.Total,
            [.. doMes.PorCategoria.Select(p => new CustoPorTipoDto(p.Categoria, p.Categoria.Nome(), p.Valor))], doMes.Lotes, doMes.LotesSemPeso, lote,
            despesasDoMes, racao, doMes.Deslocamento, ServicoDeslocamento.KmTotal(gastos.Where(g => g.Despesa is not null).Select(g => g.Despesa!)),
            doMes.Total + despesasDoMes + racao + doMes.Deslocamento,
            [.. gastos.Select(g => new GastoDoMesDto(g.Nome, g.Valor, g.Fixo, g.Despesa, g.Fixo is { } f ? Quando(f) : null,
                g.Fixo is { } c ? LinkCusto(id, c.Id) : LinkDespesa(id, g.Despesa!)))],
            fixos.Count, valendo.Count));
    }
}

/// <summary>Os gastos de todo mês (porta de <c>Custos/Fixos</c>): os custos fixos com filtro, a página e o histórico das correções.</summary>
public sealed class CustosFixosQueryHandler(ContextoDaFazenda contexto, RepositorioCustos custos, RepositorioAlteracoes alteracoes, Relogio relogio)
    : IRequestHandler<CustosFixosQuery, BaseResult<CustosFixosDto>>
{
    public const int PorPagina = 20;

    public async Task<BaseResult<CustosFixosDto>> Handle(CustosFixosQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var mesAtual = new DateOnly(hoje.Year, hoje.Month, 1);
        var todos = await custos.LancamentosAsync(id, cancelamento);
        var categoria = Enum.GetValues<CategoriaCusto>().Cast<CategoriaCusto?>().FirstOrDefault(c => c!.Value.Banco() == q.Categoria);
        var situacao = q.Situacao is "valendo" or "parados" or "excluidos" ? q.Situacao : null;
        var filtrados = todos.Where(c => (categoria is null || c.Custo.Categoria == categoria) && situacao switch
        {
            "valendo" => !c.Rastro.Excluido && c.Custo.ValeNo(mesAtual),
            "parados" => !c.Rastro.Excluido && c.Custo.AteMes is not null,
            "excluidos" => c.Rastro.Excluido,
            _ => !c.Rastro.Excluido,
        }).ToList();
        var totalPaginas = Math.Max(1, (filtrados.Count + PorPagina - 1) / PorPagina);
        var pagina = Math.Clamp(q.Pagina ?? 1, 1, totalPaginas);
        var lista30 = await alteracoes.ListarAsync(id, [RegistroAlterado.CustoFixo], limite: 30, cancelamento: cancelamento);
        return BaseResult<CustosFixosDto>.CreateSuccess(new(contexto.SoLeitura, TiposDeCusto, categoria?.Banco(), situacao,
            categoria is not null || situacao is not null, filtrados.Count, pagina, totalPaginas,
            [.. filtrados.Skip((pagina - 1) * PorPagina).Take(PorPagina).Select(c => Custo(id, c, mesAtual))],
            HistoricoDeAlteracoes.Montar(lista30, true, relogio.Fuso, hoje), hoje));
    }
}

/// <summary>Um custo fixo (porta do <c>OnGet</c> de <c>Custos/Lancamento</c>): novo, ou preenchido para corrigir; excluído abre só para consulta.</summary>
public sealed class CustoFixoQueryHandler(ContextoDaFazenda contexto, RepositorioCustos custos, RepositorioAlteracoes alteracoes, Frases frases, Relogio relogio)
    : IRequestHandler<CustoFixoQuery, BaseResult<CustoFixoFormDto>>
{
    public async Task<BaseResult<CustoFixoFormDto>> Handle(CustoFixoQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var mesAtual = new DateOnly(hoje.Year, hoje.Month, 1);
        var t = frases.Custos;
        var voltar = $"/fazenda/{id}/custos";
        if (q.Custo is not { } numero)
            return BaseResult<CustoFixoFormDto>.CreateSuccess(new(t.Lancar, hoje, null, null, null, TextoMes(mesAtual), true, null, null, contexto.SoLeitura,
                TiposDeCusto, [], voltar, frases.SemSinal.DescricaoCusto));
        if (await custos.ObterAsync(id, numero, cancelamento) is not { } atual) return BaseResult<CustoFixoFormDto>.NaoEncontrado("Custo não encontrado.");
        var historico = await alteracoes.ListarAsync(id, [RegistroAlterado.CustoFixo], numero, cancelamento: cancelamento);
        var soConsulta = contexto.SoLeitura || atual.Rastro.Excluido;
        var c = atual.Custo;
        return BaseResult<CustoFixoFormDto>.CreateSuccess(new(soConsulta ? c.NomeNaTela : "Corrigir custo", hoje, c.Categoria, c.Descricao, N(c.Valor),
            TextoMes(c.Mes), c.TodoMes, atual.Rastro.Versao, Custo(id, atual, mesAtual), soConsulta, TiposDeCusto,
            HistoricoDeAlteracoes.Montar(historico, false, relogio.Fuso, hoje), voltar, frases.SemSinal.DescricaoCusto));
    }
}

/// <summary>As despesas (porta de <c>Custos/Despesas</c>): com filtro por tipo, lote e mês, a soma do que está na tela e o histórico das correções.</summary>
public sealed class DespesasQueryHandler(ContextoDaFazenda contexto, RepositorioDespesas despesas, RepositorioAlteracoes alteracoes, Relogio relogio)
    : IRequestHandler<DespesasQuery, BaseResult<DespesasDto>>
{
    public const int PorPagina = 20;

    public async Task<BaseResult<DespesasDto>> Handle(DespesasQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var todas = await despesas.ListarAsync(id, cancelamento);
        var lotes = await despesas.LotesAsync(id, cancelamento);
        var categoria = Enum.GetValues<CategoriaDespesa>().Cast<CategoriaDespesa?>().FirstOrDefault(c => c!.Value.Banco() == q.Categoria);
        var lote = q.Lote == "fazenda" || lotes.Any(l => l.Id.ToString() == q.Lote) ? q.Lote : null;
        var mes = LerMes(q.Mes);
        var filtradas = todas.Where(x => x.Rastro.Excluido == q.Excluidas
            && (categoria is null || x.Despesa.Categoria == categoria)
            && (lote is null || (lote == "fazenda" ? x.Despesa.LoteId is null : x.Despesa.LoteId?.ToString() == lote))
            && (mes is null || (x.Despesa.Data.Year == mes.Value.Year && x.Despesa.Data.Month == mes.Value.Month))).ToList();
        var totalPaginas = Math.Max(1, (filtradas.Count + PorPagina - 1) / PorPagina);
        var pagina = Math.Clamp(q.Pagina ?? 1, 1, totalPaginas);
        var lista30 = await alteracoes.ListarAsync(id, [RegistroAlterado.Despesa], limite: 30, cancelamento: cancelamento);
        return BaseResult<DespesasDto>.CreateSuccess(new(contexto.SoLeitura, TiposDeDespesa(comDeslocamento: true),
            [.. lotes.Select(l => new LoteDaDespesaDto(l.Id, l.Nome, l.Ativo))],
            [.. todas.Select(d => new DateOnly(d.Despesa.Data.Year, d.Despesa.Data.Month, 1)).Distinct().OrderDescending().Select(TextoMes)],
            categoria?.Banco(), lote, mes is { } m ? TextoMes(m) : null, q.Excluidas, categoria is not null || lote is not null || mes is not null || q.Excluidas,
            filtradas.Where(d => !d.Rastro.Excluido).Sum(d => d.Despesa.Valor), filtradas.Count, pagina, totalPaginas,
            [.. filtradas.Skip((pagina - 1) * PorPagina).Take(PorPagina).Select(d => Despesa(id, d))],
            HistoricoDeAlteracoes.Montar(lista30, true, relogio.Fuso, hoje), hoje));
    }
}

/// <summary>
/// Uma despesa (porta do <c>OnGet</c> de <c>Custos/Despesa</c>): nova (com o lote, a engorda, o tipo, a descrição, a
/// estrutura comprada ou a obra que vêm de outra tela) ou preenchida para corrigir; excluída abre só para consulta. A
/// ida à fazenda tem formulário próprio: aqui responde 404.
/// </summary>
public sealed class DespesaQueryHandler(ContextoDaFazenda contexto, RepositorioDespesas despesas, RepositorioAlteracoes alteracoes, RepositorioCiclos ciclos,
    RepositorioManutencao manutencao, RepositorioMelhorias melhorias, Frases frases, Relogio relogio) : IRequestHandler<DespesaQuery, BaseResult<DespesaFormDto>>
{
    /// <summary>O que a despesa pode ligar: os lotes ativos (e o dela), as engordas (as em andamento primeiro), as obras da lista (e a dela) e a estrutura da compra.</summary>
    public static async Task<(IReadOnlyList<LoteDaDespesaDto> Lotes, IReadOnlyList<CicloConfinamento> Engordas, IReadOnlyList<Melhoria> Obras, Estrutura? Estrutura)>
        LigacoesAsync(Guid id, Despesa? atual, long? estrutura, RepositorioDespesas despesas, RepositorioCiclos ciclos, RepositorioManutencao manutencao,
            RepositorioMelhorias melhorias, CancellationToken cancelamento)
    {
        var lotes = (await despesas.LotesAsync(id, cancelamento)).Where(l => l.Ativo || l.Id == atual?.LoteId).Select(l => new LoteDaDespesaDto(l.Id, l.Nome, l.Ativo))
            .ToList();
        var engordas = (await ciclos.ListarAsync(id, cancelamento)).OrderBy(c => c.Status != StatusCiclo.Andamento).ToList();
        var obras = ServicoMelhorias.Ordenar((await melhorias.ListarAsync(id, cancelamento)).Where(m => !m.Arquivada || m.Id == atual?.MelhoriaId));
        // A estrutura da compra, só na despesa nova e só uma que está na lista
        var daCompra = atual is null && estrutura is { } e ? (await manutencao.EstruturasAsync(id, cancelamento)).FirstOrDefault(x => x.Id == e) : null;
        return (lotes, engordas, obras, daCompra);
    }

    public async Task<BaseResult<DespesaFormDto>> Handle(DespesaQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var t = frases.Custos;
        DespesaLancada? atual = null;
        if (q.Despesa is { } numero && ((atual = await despesas.ObterAsync(id, numero, cancelamento)) is null || atual.Despesa.EhDeslocamento))
            return BaseResult<DespesaFormDto>.NaoEncontrado("Despesa não encontrada.");
        var (lotes, engordas, obras, estrutura) = await LigacoesAsync(id, atual?.Despesa, q.Estrutura, despesas, ciclos, manutencao, melhorias, cancelamento);
        var soConsulta = contexto.SoLeitura || atual?.Rastro.Excluido == true;
        var listaEngordas = engordas.Select(e => new EngordaNaEscolhaDto(e.Id, e.Nome, e.Status, e.Status.Nome(), e.Dados.LoteId)).ToList();
        var listaObras = obras.Select(o => new ObraNaEscolhaDto(o.Id, o.Nome, o.Situacao.Nome(), o.Arquivada)).ToList();
        var daCompra = estrutura is { } x ? new EstruturaDaCompraDto(x.Id, x.Nome) : null;
        var voltar = $"/fazenda/{id}/custos";
        if (atual is { Despesa: var d, Rastro: var r })
        {
            var historico = await alteracoes.ListarAsync(id, [RegistroAlterado.Despesa], d.Id, cancelamento: cancelamento);
            return BaseResult<DespesaFormDto>.CreateSuccess(new(soConsulta ? d.NomeNaTela : "Corrigir despesa", hoje, d.Categoria, d.Descricao, N(d.Valor), d.Data,
                d.LoteId, d.CicloId, d.MelhoriaId, r.Versao, Despesa(id, atual), soConsulta, d.CicloId is { } c && engordas.All(e => e.Id != c),
                TiposDeDespesa(comDeslocamento: false), lotes, listaEngordas, listaObras, null, HistoricoDeAlteracoes.Montar(historico, false, relogio.Fuso, hoje),
                voltar, frases.SemSinal.DescricaoDespesa));
        }
        Guid? lote = lotes.Any(l => l.Id == q.Lote && l.Ativo) ? q.Lote : null;
        Guid? engorda = null;
        if (engordas.FirstOrDefault(e => e.Id == q.Engorda) is { } escolhida)
            (engorda, lote) = (escolhida.Id, lote ?? (lotes.Any(l => l.Id == escolhida.Dados.LoteId) ? escolhida.Dados.LoteId : null));
        return BaseResult<DespesaFormDto>.CreateSuccess(new(t.NovaDespesa, hoje,
            RotulosDespesa.NoFormulario.Cast<CategoriaDespesa?>().FirstOrDefault(c => c!.Value.Banco() == q.Categoria),
            q.Descricao?.Trim() is { Length: > 0 and <= ServicoCustos.TamanhoMaximoDescricao } veio ? veio : null, null, hoje, lote, engorda,
            obras.FirstOrDefault(o => o.Id == q.Obra && !o.Arquivada)?.Id, null, null, soConsulta, false, TiposDeDespesa(comDeslocamento: false), lotes,
            listaEngordas, listaObras, daCompra, [], voltar, frases.SemSinal.DescricaoDespesa));
    }
}

/// <summary>
/// A ida à fazenda (porta do <c>OnGet</c> de <c>Custos/Deslocamento</c>): nova (o caminho mais usado, como foi a última
/// ida) ou a viagem como foi, para corrigir. Despesa de outro tipo: 404 (abre no formulário dela).
/// </summary>
public sealed class DeslocamentoQueryHandler(ContextoDaFazenda contexto, RepositorioDespesas despesas, RepositorioDeslocamento deslocamento,
    RepositorioAlteracoes alteracoes, Frases frases, Relogio relogio) : IRequestHandler<DeslocamentoQuery, BaseResult<DeslocamentoFormDto>>
{
    public async Task<BaseResult<DeslocamentoFormDto>> Handle(DeslocamentoQuery q, CancellationToken cancelamento)
    {
        var fazenda = contexto.Fazenda;
        var id = fazenda.Id;
        var hoje = relogio.Hoje;
        var t = frases.Deslocamento;
        DespesaLancada? atual = null;
        if (q.Despesa is { } numero && ((atual = await despesas.ObterAsync(id, numero, cancelamento)) is null || !atual.Despesa.EhDeslocamento))
            return BaseResult<DeslocamentoFormDto>.NaoEncontrado("Ida à fazenda não encontrada.");
        var soConsulta = contexto.SoLeitura || atual?.Rastro.Excluido == true;
        var viagem = atual?.Despesa.Viagem;
        var caminhos = (await deslocamento.TrajetosAsync(id, cancelamento)).Where(c => c.Ativo || c.Id == viagem?.TrajetoId).ToList();
        var veiculos = (await deslocamento.EquipamentosAsync(id, cancelamento)).Where(e => e.Ativo || e.Id == viagem?.EquipamentoId).ToList();
        var idas = (await despesas.ValendoAsync(id, cancelamento)).Where(x => x.EhDeslocamento && x.Id != atual?.Despesa.Id).ToList();
        List<SugestaoDaViagemDto> sugestoes = [];
        IReadOnlyList<Municipio> municipios = [];
        if (!soConsulta)
        {
            sugestoes.AddRange(Enum.GetValues<MeioDaViagem>().Where(m => m != MeioDaViagem.VeiculoFazenda)
                .Select(m => new SugestaoDaViagemDto(m.Banco(), ServicoDeslocamento.Sugestao(idas, m, null))));
            sugestoes.AddRange(veiculos.Select(e => new SugestaoDaViagemDto($"veiculo_{e.Id}", ServicoDeslocamento.Sugestao(idas, MeioDaViagem.VeiculoFazenda, e))));
            municipios = await deslocamento.MunicipiosAsync(fazenda.Uf, cancelamento);
        }
        var meios = Enum.GetValues<MeioDaViagem>().Select(m => new MeioDaViagemDto(m, m.Nome())).ToList();
        var voltar = $"/fazenda/{id}/custos";
        var linkCaminhos = $"/fazenda/{id}/custos/caminhos";
        if (atual is { Despesa: var d, Rastro: var r })
        {
            var v = d.Viagem ?? new Viagem();
            long caminho = v.TrajetoId ?? 0;
            string? origem = null, kmIda = null;
            // Os km da viagem como foram: sem caminho salvo, ou com o caminho mudado depois, vão para "Outro caminho"
            var salvo = caminhos.FirstOrDefault(c => c.Id == v.TrajetoId);
            if (salvo is null || v.Km is not { } km || ServicoDeslocamento.Km(salvo.KmIda, v.SoIda) != km)
                (caminho, origem, kmIda) = (0, v.Origem, v.Km is { } k ? N(v.SoIda ? k : k / 2) : null);
            // O valor que veio da conta fica em branco: mudar os km refaz a conta
            var valor = !v.ValorDeclarado && v.CustoCalculado is not null ? null : N(d.Valor);
            var historico = await alteracoes.ListarAsync(id, [RegistroAlterado.Despesa], d.Id, cancelamento: cancelamento);
            return BaseResult<DeslocamentoFormDto>.CreateSuccess(new(soConsulta ? t.Titulo : t.TituloCorrigir, hoje, d.Data, valor, caminho, origem, kmIda, false,
                v.Meio, v.EquipamentoId, v.SoIda, N(v.ConsumoKmL), v.Combustivel, N(v.PrecoLitro), false, N(v.DesgasteKm), N(v.Pedagio), N(v.Alimentacao),
                d.Descricao, r.Versao, Despesa(id, atual), soConsulta, caminhos, veiculos, meios, sugestoes, municipios,
                HistoricoDeAlteracoes.Montar(historico, false, relogio.Fuso, hoje), voltar, linkCaminhos));
        }
        // O caminho mais usado vem marcado; sem caminho salvo, "Outro caminho"
        var maisUsado = idas.Where(x => x.Viagem?.TrajetoId is not null).GroupBy(x => x.Viagem!.TrajetoId)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault(c => caminhos.Any(x => x.Id == c && x.Ativo));
        // Como foi a última ida (com o mesmo veículo da fazenda, se ainda está na lista)
        var ultima = idas.OrderByDescending(x => x.Data).ThenByDescending(x => x.Id).Select(x => x.Viagem).FirstOrDefault(v => v?.Meio is not null);
        var meio = ultima?.Meio;
        var veiculo = meio == MeioDaViagem.VeiculoFazenda ? veiculos.FirstOrDefault(e => e.Ativo && e.Id == ultima?.EquipamentoId) : null;
        var sugestao = ServicoDeslocamento.Sugestao(idas, meio, veiculo);
        return BaseResult<DeslocamentoFormDto>.CreateSuccess(new(t.Titulo, hoje, hoje, null, maisUsado ?? caminhos.FirstOrDefault(c => c.Ativo)?.Id ?? 0, null, null,
            true, meio, veiculo?.Id, false, N(sugestao.ConsumoKmL), sugestao.Combustivel, N(sugestao.PrecoLitro), sugestao.PrecoLitro is not null, null, null, null,
            null, null, null, soConsulta, caminhos, veiculos, meios, sugestoes, municipios, [], voltar, linkCaminhos));
    }
}

/// <summary>Os caminhos salvos da ida à fazenda (porta do <c>OnGet</c> de <c>Custos/Caminhos</c>).</summary>
public sealed class CaminhosQueryHandler(ContextoDaFazenda contexto, RepositorioDeslocamento deslocamento) : IRequestHandler<CaminhosQuery, BaseResult<CaminhosDto>>
{
    public async Task<BaseResult<CaminhosDto>> Handle(CaminhosQuery request, CancellationToken cancelamento) =>
        BaseResult<CaminhosDto>.CreateSuccess(new(contexto.SoLeitura, await deslocamento.TrajetosAsync(contexto.Id, cancelamento),
            $"/fazenda/{contexto.Id}/custos/deslocamento/nova"));
}

/// <summary>
/// O relatório financeiro do ano (porta de <c>Custos/Relatorio</c>): custos fixos, despesas, ração comprada e idas à
/// fazenda, mês a mês, por tipo e as despesas de cada lote, o que se destaca (com o mesmo período do ano anterior), o
/// relatório em PDF e a planilha para baixar. Só soma o que está lançado.
/// </summary>
public sealed class RelatorioFinanceiroQueryHandlers(ContextoDaFazenda contexto, RelatoriosDaFazenda relatorios, Frases frases, Relogio relogio) :
    IRequestHandler<RelatorioFinanceiroQuery, BaseResult<RelatorioFinanceiroDto>>,
    IRequestHandler<PlanilhaFinanceiraQuery, BaseResult<ArquivoDto>>,
    IRequestHandler<PdfFinanceiroQuery, BaseResult<ArquivoDto>>
{
    private sealed record Montado(IReadOnlyList<int> Anos, RelatorioAnual Relatorio, IReadOnlyList<string> Destaques);

    private async Task<Montado> MontarAsync(int? ano, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var (fixos, gastos, compras) = await relatorios.GastosAsync(contexto.Id, cancelamento);
        var anos = RelatorioFinanceiro.Anos(fixos, gastos, compras, hoje);
        var relatorio = RelatorioFinanceiro.Montar(ano is { } a && anos.Contains(a) ? a : hoje.Year, fixos, gastos, compras, hoje);
        var anterior = RelatorioFinanceiro.MesmoPeriodoDoAnoAnterior(relatorio.Ano, fixos, gastos, compras, hoje);
        return new(anos, relatorio, RelatorioFinanceiro.Destaques(relatorio, anterior, frases.RelatorioGastos));
    }

    public async Task<BaseResult<RelatorioFinanceiroDto>> Handle(RelatorioFinanceiroQuery q, CancellationToken cancelamento)
    {
        var (anos, r, destaques) = await MontarAsync(q.Ano, cancelamento);
        var rota = $"/api/v1/fazendas/{contexto.Id}/custos/relatorio";
        return BaseResult<RelatorioFinanceiroDto>.CreateSuccess(new(anos, r.Ano,
            [.. r.Meses.Select(m => new MesDoRelatorioFinanceiroDto(Datas.Maiuscula(Datas.NomeDoMes(m.Mes)), m, m.Total))], r.Fixos, r.Despesas, r.Racao,
            r.Deslocamento, r.Km, r.Total, r.PorTipo, r.PorLote, $"{rota}/planilha?ano={r.Ano}", destaques, $"{rota}/pdf?ano={r.Ano}", relogio.Hoje));
    }

    /// <summary>O PDF com a marca do Rebrota; o nome do arquivo leva a fazenda e o ano ("gastos-fazenda-boa-vista-2026.pdf").</summary>
    public async Task<BaseResult<ArquivoDto>> Handle(PdfFinanceiroQuery q, CancellationToken cancelamento)
    {
        var (_, r, destaques) = await MontarAsync(q.Ano, cancelamento);
        var fazenda = contexto.Fazenda;
        var lugar = string.Join(" - ", new[] { fazenda.Municipio, fazenda.Uf }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var tamanho = Formatos.TarefasEHectares(fazenda.TarefasNaTela, fazenda.AreaHa);
        var pdf = PdfDoRelatorioFinanceiro.Gerar(r, destaques,
            new CabecalhoDoRelatorio(fazenda.Nome, lugar.Length > 0 ? lugar : null, tamanho, relogio.Hoje, relogio.Agora.UtcDateTime),
            frases.RelatorioGastos, frases.Custos);
        return BaseResult<ArquivoDto>.CreateSuccess(new(pdf, "application/pdf",
            $"gastos-{NomeDeArquivo(fazenda.Nome)}-{r.Ano.ToString(CultureInfo.InvariantCulture)}.pdf"));
    }

    /// <summary>"Fazenda Boa Vista" → "fazenda-boa-vista" (sem acento nem espaço, para qualquer aparelho abrir).</summary>
    internal static string NomeDeArquivo(string nome)
    {
        var semAcento = new StringBuilder();
        foreach (var c in nome.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) semAcento.Append(c);
        var junto = System.Text.RegularExpressions.Regex.Replace(semAcento.ToString().ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return junto.Length == 0 ? "fazenda" : junto[..Math.Min(junto.Length, 60)].TrimEnd('-');
    }

    /// <summary>Ponto e vírgula, vírgula decimal, UTF-8 com BOM: abre certo no Excel em português.</summary>
    public async Task<BaseResult<ArquivoDto>> Handle(PlanilhaFinanceiraQuery q, CancellationToken cancelamento)
    {
        var (_, r, _) = await MontarAsync(q.Ano, cancelamento);
        static string V(decimal v) => v.ToString("0.00", Numeros.PtBr);
        static string K(decimal v) => v.ToString("0.#", Numeros.PtBr);
        static string C(string texto) => texto.Contains(';') || texto.Contains('"') ? $"\"{texto.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : texto;
        var csv = new StringBuilder();
        csv.AppendLine("Mês;Custos fixos;Despesas;Ração comprada;Idas à fazenda;Km das idas;Total");
        foreach (var m in r.Meses)
            csv.AppendLine(Numeros.PtBr,
                $"{Datas.Maiuscula(Datas.NomeDoMes(m.Mes))};{V(m.Fixos)};{V(m.Despesas)};{V(m.Racao)};{V(m.Deslocamento)};{K(m.Km)};{V(m.Total)}");
        csv.AppendLine(Numeros.PtBr, $"Total do ano;{V(r.Fixos)};{V(r.Despesas)};{V(r.Racao)};{V(r.Deslocamento)};{K(r.Km)};{V(r.Total)}");
        csv.AppendLine().AppendLine("Grupo;Tipo;Valor no ano");
        foreach (var t in r.PorTipo) csv.AppendLine(Numeros.PtBr, $"{C(t.Grupo)};{C(t.Tipo)};{V(t.Valor)}");
        csv.AppendLine().AppendLine("Lote;Despesas no ano");
        foreach (var l in r.PorLote) csv.AppendLine(Numeros.PtBr, $"{C(l.Nome)};{V(l.Valor)}");
        return BaseResult<ArquivoDto>.CreateSuccess(new([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())], "text/csv; charset=utf-8",
            $"gastos_{r.Ano.ToString(CultureInfo.InvariantCulture)}.csv"));
    }
}
