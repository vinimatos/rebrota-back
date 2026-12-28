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

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// O detalhe da área (porta do <c>Area/Detalhe</c>): todas as frases, a régua, os dois gráficos, o mapa e os retornos de
/// campo; para quem vê o gado, as frases do gado, "Quando mudar o lote", "Altura do capim", "Pasto vedado" e a terra do pasto.
/// </summary>
public sealed class AreaDetalheQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioAreas areas, RepositorioRetornos retornos,
    ServicoPainel painel, LeituraDoPastoService regra, ServicoAtencao atencao, RepositorioGado gado, ServicoGado regraGado, RepositorioDivisao divisao,
    ServicoDivisao regraDivisao, RepositorioHoraDeMudar mudanca, ServicoHoraDeMudar regraMudanca, RepositorioCapim capim, ServicoCapim regraCapim,
    RepositorioLotacao lotacao, RepositorioVedacao vedacoes, ServicoVedacao regraVedacao, RepositorioModelos modelos,
    ServicoPrevisaoPasto previsaoPasto, RepositorioSolo solos, ServicoSolo regraSolo,
    ServicoCapimPorTerra regraCapimPorTerra, ServicoSemente regraSemente, RepositorioChuva chuva, Frases frases, Relogio relogio) : IRequestHandler<AreaDetalheQuery, BaseResult<AreaDetalheDto>>
{
    public async Task<BaseResult<AreaDetalheDto>> Handle(AreaDetalheQuery request, CancellationToken cancelamento)
    {
        if (await itens.AreaAsync(request.AreaId, cancelamento) is not { } area)
            return BaseResult<AreaDetalheDto>.NaoEncontrado(await itens.NaoEncontradaAsync(request.AreaId, "Área não encontrada.", cancelamento));
        // A água da represa fica na tela Água, no cartão dela
        if (area.Tipo == TipoArea.Represa)
            return BaseResult<AreaDetalheDto>.NaoEncontrado($"A represa fica na tela Água: /fazenda/{contexto.Id}/agua#represa-{area.Id}");

        var id = area.Id;
        var hoje = relogio.Hoje;
        var dados = await painel.DaAreaAsync(area, hoje, cancelamento);
        var situacao = dados.Situacao;
        // Previsão do modelo: só a que passou no teste no passado para esta área, alvo e prazo
        var liberadas = PortaoDoModelo.Liberadas((await modelos.MaisRecentesAsync(contexto.Id, cancelamento)).Where(p => p.AreaId == id),
            (await modelos.AvaliacoesAsync(contexto.Id, cancelamento)).Select(a => a.Avaliacao).Where(a => a.AreaId == id));
        var comoPodeFicar = new ComoPodeFicarDto(previsaoPasto.Titulo, previsaoPasto.Condicao, previsaoPasto.DaArea(liberadas, dados.Faixas, area.Tipo, hoje));
        AntesDaDivisaoDto? antes = null;
        if ((await divisao.PartesAguardandoAsync(contexto.Id, cancelamento)).FirstOrDefault(p => p.ParteId == id) is { } parte
            && await areas.ObterAsync(parte.OriginalId, cancelamento) is { } original)
            antes = ListarPastosQueryHandler.Antes(regraDivisao, parte, (await painel.DaAreaAsync(original, hoje, cancelamento)).Situacao, hoje);
        var podeVir = (await painel.OQuePodeVirAsync(contexto.Id, [area], hoje, cancelamento)).TryGetValue(id, out var linha)
            ? new PrevisaoDaAreaDto(linha.Frase, linha.Fonte) : null;

        IReadOnlyList<string> frasesDoGado = [];
        HoraDeMudarDto? horaDeMudar = null;
        CapimDto? cartaoCapim = null;
        CartaoVedacao? vedacao = null;
        SoloDoPastoDto? solo = null;
        if (contexto.VeGado)
        {
            frasesDoGado = regraGado.FrasesDaArea(regraGado.Lotacao((await gado.NasAreasAsync([id], cancelamento))[id]), situacao.Tarefas, situacao.Selo,
                area.ReservaLegal, area.Tipo);
            var noPasto = await mudanca.LotesNoPastoAsync(id, cancelamento);
            if (await painel.HoraDeMudarAsync(area, hoje, cancelamento) is { } hora)
                horaDeMudar = new(hora, regraMudanca.Faixa(hora, hoje), noPasto, (await mudanca.InformadasAsync(id, cancelamento)).Count > 0,
                    GraficoHoraDeMudar.Montar(hora, hoje));
            if (area.Tipo is TipoArea.Pasto or TipoArea.Piquete)
                cartaoCapim = await CapimAsync(id, noPasto, hoje, cancelamento);
            vedacao = regraVedacao.Cartao(await vedacoes.DaAreaAsync(id, ServicoVedacao.Anteriores + 1, cancelamento), dados.Leituras,
                EpocaDasChuvas.Da(await chuva.ChuvaAsync(contexto.Id, ServicoPainel.InicioDoHistorico, hoje, cancelamento), hoje), hoje);
            var terra = (await solos.DasAreasAsync([id], cancelamento)).GetValueOrDefault(id);
            var exames = await solos.ExamesAsync(contexto.Id, id, cancelamento);
            var capins = await CapinsDaTerraAsync(area, terra, exames, hoje, cancelamento);
            solo = SoloParaATela.DoPasto(regraSolo, frases.Solo, terra, exames, contexto.Id, hoje, SoloParaATela.QueCapim(regraCapimPorTerra, capins),
                ServicoCapimPorTerra.ServePara(area.Tipo, area.ReservaLegal) ? SoloParaATela.Semente(regraSemente.Montar(terra?.Respostas, capins)) : null);
        }

        var desenhos = await areas.DesenhosAsync([id], cancelamento);
        var mapa = DadosMapa.Montar(null, desenhos, new Dictionary<Guid, Selo> { [id] = situacao.Selo }, comLink: false);
        var lista = await retornos.ListarDaAreaAsync(id, 20, cancelamento);
        return BaseResult<AreaDetalheDto>.CreateSuccess(new(
            id, area.Numero, situacao.Nome, area.Tipo.Banco(), situacao.Tarefas, area.ReservaLegal, hoje, ListarPastosQueryHandler.Selo(situacao.Selo),
            situacao.FrasePrincipal, [.. situacao.Frases], atencao.OQueSignifica(situacao), situacao.Acao,
            situacao.DataUltimaFoto is { } foto ? regra.FraseFoto(foto, hoje) : null, situacao.DataUltimaFoto, situacao.Regua, podeVir, comoPodeFicar,
            antes, contexto.VeGado, contexto.SoLeitura, contexto.EmNomeDe, frasesDoGado, horaDeMudar, cartaoCapim, vedacao, solo,
            Graficos(dados, hoje), mapa,
            [.. lista.Select(r => new RetornoDeCampoDto(r.Id, r.Data, r.Resposta.Banco(), r.UsuarioNome, r.Comentario,
                r.TemFoto ? $"/api/v1/fazendas/{contexto.Id}/areas/{id}/retornos/{r.Id}/foto" : null))]), situacao.Nome);
    }

    /// <summary>Que capim combina com a terra, com a chuva da fazenda e o exame. A chuva só é lida quando a tela vai mostrar.</summary>
    private async Task<CapinsDaTerra?> CapinsDaTerraAsync(Area area, SoloDoPasto? terra, IReadOnlyList<ExameSolo> exames, DateOnly hoje,
        CancellationToken cancelamento)
    {
        if (terra is null || !ServicoCapimPorTerra.ServePara(area.Tipo, area.ReservaLegal)) return null;
        var serie = await chuva.ChuvaAsync(contexto.Id, ServicoPainel.InicioDoHistorico, hoje, cancelamento);
        return regraCapimPorTerra.Avaliar(terra.Respostas, ServicoChuva.MediaDoAno(serie, hoje), exames);
    }

    private async Task<CapimDto> CapimAsync(Guid id, IReadOnlyList<LoteNoPasto> noPasto, DateOnly hoje, CancellationToken cancelamento)
    {
        var medidas = await capim.MedidasAsync(id, 4, cancelamento);
        DateOnly? entrada = noPasto.Count > 0 ? noPasto.Min(l => l.Desde) : null;
        // Todas as medidas e cortes (são poucos por pasto) para o capim medido e a média por altura; a lista mostra os últimos
        var todasMedidas = await capim.MedidasAsync(id, 500, cancelamento);
        var todosCortes = await capim.CortesAsync(id, 500, cancelamento);
        var medido = regraCapim.Frases(ServicoCapim.Medido(todosCortes, hoje), ServicoCapim.PorAltura(todasMedidas, todosCortes), hoje);
        // Capim seco pelo corte (quando o corte tem o peso seco), ao lado da medida em uso; só vira medida com a confirmação
        var seco = ServicoCapim.SecoDoCorte(todosCortes, hoje) is { } doCorte
            ? regraCapim.Quadro(doCorte, (await lotacao.UltimaMedidaAsync(id, cancelamento))?.EmUso, hoje) : null;
        return new(regraCapim.Lembrete(medidas, entrada, hoje), medidas, [.. todosCortes.Take(3)], medido, seco);
    }

    private static GraficosDaAreaDto Graficos(DadosDaArea dados, DateOnly hoje)
    {
        var esteAno = GraficosDoPasto.EsteAnoContraNormal(dados.Leituras, dados.Faixas, hoje);
        var mesPorAno = GraficosDoPasto.MesEmCadaAno(dados.Leituras, dados.Faixas, hoje);
        return new(esteAno.Ano, Datas.MesesCurtos, [.. Enumerable.Range(1, 12).Select(m => new DateOnly(hoje.Year, m, 1).DayOfYear)],
            [.. esteAno.EsteAno.Select(p => new PontoDoAnoDto(p.Dia, p.Valor))],
            [.. esteAno.AnoNormal.Select(p => new FaixaDoAnoDto(p.Dia, p.P25, p.P75))],
            mesPorAno is null ? null : [.. mesPorAno.Barras.Select(b => new BarraDoAnoDto(b.Ano, b.Valor, b.Atual, b.Lado.ToString().ToLowerInvariant()))],
            mesPorAno is { } m ? new NormalDoMesDto(m.P25, m.P75) : null, mesPorAno?.AnosSemFoto ?? [], mesPorAno?.NomeMes,
            esteAno.EsteAno.Count > 0 || esteAno.AnoNormal.Count > 0);
    }
}

/// <summary>As fotos da área: do retorno de campo e do capim (medida ou corte).</summary>
public sealed class FotosDaAreaQueryHandler(ItensDaFazenda itens, RepositorioRetornos retornos, RepositorioCapim capim) :
    IRequestHandler<FotoDoRetornoQuery, BaseResult<ArquivoDto>>,
    IRequestHandler<FotoDoCapimQuery, BaseResult<ArquivoDto>>
{
    public async Task<BaseResult<ArquivoDto>> Handle(FotoDoRetornoQuery request, CancellationToken cancelamento)
    {
        if (await itens.AreaAsync(request.AreaId, cancelamento) is null
            || await retornos.FotoAsync(request.RetornoId, request.AreaId, cancelamento) is not { } foto)
            return BaseResult<ArquivoDto>.NaoEncontrado("Foto não encontrada.");
        return BaseResult<ArquivoDto>.CreateSuccess(new(foto.Conteudo, foto.Tipo));
    }

    public async Task<BaseResult<ArquivoDto>> Handle(FotoDoCapimQuery request, CancellationToken cancelamento)
    {
        if (await itens.AreaAsync(request.AreaId, cancelamento) is null
            || await capim.FotoAsync(request.De, request.FotoId, request.AreaId, cancelamento) is not { } foto)
            return BaseResult<ArquivoDto>.NaoEncontrado("Foto não encontrada.");
        return BaseResult<ArquivoDto>.CreateSuccess(new(foto.Conteudo, foto.Tipo));
    }
}

/// <summary>"Quando você tirou o gado deste pasto?" (porta do <c>OnGet</c> de <c>Area/Saidas</c>): pasto ou piquete.</summary>
public sealed class SaidasQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioHoraDeMudar mudanca, Relogio relogio)
    : IRequestHandler<SaidasQuery, BaseResult<SaidasDto>>
{
    public const int Vezes = 3;

    public async Task<BaseResult<SaidasDto>> Handle(SaidasQuery request, CancellationToken cancelamento)
    {
        if (await itens.AreaAsync(request.AreaId, cancelamento) is not { Tipo: TipoArea.Pasto or TipoArea.Piquete } area)
            return BaseResult<SaidasDto>.NaoEncontrado(await itens.NaoEncontradaAsync(request.AreaId, "Pasto não encontrado.", cancelamento));
        var contadas = await mudanca.InformadasAsync(area.Id, cancelamento);
        return BaseResult<SaidasDto>.CreateSuccess(new(area.Nome, relogio.Hoje, [.. Enumerable.Range(0, Vezes).Select(i => i < contadas.Count
            ? new SaidaContadaDto(contadas[i].Mes.Month, contadas[i].Mes.Year, contadas[i].Parte, false)
            : new SaidaContadaDto(null, null, null, false))], contexto.EmNomeDe), area.Nome);
    }
}
