using MediatR;
using Rebrota.Api.Application;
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
/// O Início da fazenda (porta do <c>Fazenda/Index</c> do protótipo). Responde, nesta ordem, "como está a fazenda?"
/// (resumo), "como estão as pastagens, a água, o rebanho, o dinheiro e o planejamento?" (o painel, cada linha levando à
/// sua tela, o que pede atenção primeiro) e "o que merece minha atenção?". Só mostra o que tem dado por trás.
/// </summary>
public sealed class InicioQueryHandler(ContextoDaFazenda contexto, IUsuarioAtual usuario, Relogio relogio, ServicoPainel painel,
    LeituraDoPastoService regra, ServicoAtencao atencao, RepositorioChuva chuva, PrevisaoTrimestre trimestre, RepositorioClima clima,
    ContextoClimatico contextoClimatico, RepositorioGado gado, EstoqueDaFazenda estoque, ServicoGado regraGado, RepositorioSaude saude,
    ServicoSaude regraSaude, RepositorioManutencao manutencao, ServicoManutencao regraManutencao, RepositorioParametros parametros,
    RepositorioVedacao vedacoes, ServicoVedacao regraVedacao, RepositorioEscore escores, ServicoEscore regraEscore, RepositorioLeite leite,
    ServicoLeite regraLeite, AutonomiaDaFazendaWeb autonomia, ServicoAutonomia regraAutonomia, RepositorioAutonomia memoria,
    ServicoInverno inverno, ServicoCalor calor, ServicoVerminose verminose, RepositorioModelos modelos, ServicoPrevisaoPasto previsaoPasto,
    ServicoChanceDeFaltar chance, ServicoSecaLonga secaLonga, LotacaoDaFazendaWeb lotacaoDaFazenda, ServicoTelaLotacao telaLotacao,
    ServicoComidaParaASeca comidaParaASeca, RepositorioLeituras leituras, ServicoCapimPeloSatelite capimPeloSatelite,
    RepositorioNotificacoes notificacoes, PrimeirosPassosDaFazenda primeirosPassos, RepositorioEnvioCar enviosCar,
    AlertasDasEngordas alertasDasEngordas, CalendarioDaFazenda calendarioDaFazenda, ServicoPainelGerencial regraPainel,
    RelatoriosDaFazenda relatorios, RepositorioVendaEComida vendasGado, Frases frases, CarNaFazendaWeb carNaFazenda,
    ContasDosLotes contasDosLotes, MercadoDaFazenda mercado, ServicoResultadoDoLote regraConta, ReproducaoDaFazendaWeb reproducao,
    ServicoReproducao regraReproducao, UreiaNaChuvaDaFazenda ureiaNaChuva) : IRequestHandler<InicioQuery, BaseResult<InicioDto>>
{
    /// <summary>Dias em que a faixa "foto nova" fica no alto (some antes, quando a pessoa abre).</summary>
    public const int DiasDaFaixaDeFotoNova = 7;

    public async Task<BaseResult<InicioDto>> Handle(InicioQuery request, CancellationToken cancelamento)
    {
        var fazenda = contexto.Fazenda;
        var id = fazenda.Id;
        var hoje = relogio.Hoje;
        var veGado = contexto.VeGado;
        var soLeitura = contexto.SoLeitura;
        var comDinheiro = !contexto.SemDinheiro;
        var podeSimular = !soLeitura && comDinheiro;

        PrimeirosPassosDto? passos = null;
        if (PrimeirosPassosDaFazenda.Ve(contexto.Acesso)
            && await primeirosPassos.MontarAsync(fazenda, contexto.Acesso, cancelamento) is { EssenciaisFeitos: false } guia)
            passos = new(guia, [.. guia.Passos.Select(p => new PassoDto(p, PrimeirosPassosDaFazenda.Link(id, p)))]);

        var avisos = await notificacoes.DoUsuarioAsync(usuario.Id, id, cancelamento);
        var fotoNova = avisos.FirstOrDefault(n => !n.Lida && n.Tipo == TipoNotificacao.FotoNova && hoje.DayNumber - n.Data.DayNumber <= DiasDaFaixaDeFotoNova);
        var doisSatelites = avisos.FirstOrDefault(n => !n.Lida && n.Tipo == TipoNotificacao.DoisSatelites);

        AlertaCarDto? alertaCar = null;
        if (comDinheiro && await enviosCar.DaFazendaAsync(id, cancelamento) is [var relatorioCar, ..]
            && await carNaFazenda.AlertaAsync(relatorioCar, cancelamento) is { } alerta)
            alertaCar = new(alerta.Titulo, alerta.Texto, $"/fazenda/{id}/credito/car/{relatorioCar.Id}", carNaFazenda.Textos.AlertaVer);

        var dadosAreas = (await painel.DaFazendaAsync(id, hoje, cancelamento)).Where(d => d.Area.Tipo != TipoArea.Represa).ToList();
        IReadOnlyList<SituacaoArea> areas = [.. dadosAreas.Select(d => d.Situacao)];
        var resumo = areas.Count > 0 ? regra.Resumir(areas, hoje) : null;

        // Previsão do modelo (só a que passou no teste no passado): a primeira linha da área mais crítica que tiver
        var liberadas = PortaoDoModelo.Liberadas(await modelos.MaisRecentesAsync(id, cancelamento),
            (await modelos.AvaliacoesAsync(id, cancelamento)).Select(a => a.Avaliacao));
        var comoPodeFicar = areas.Select(a => (a.Nome, Linhas: previsaoPasto.DaArea(liberadas.Where(p => p.AreaId == a.AreaId),
                dadosAreas.First(d => d.Area.Id == a.AreaId).Faixas, a.Tipo, hoje)))
            .Where(x => x.Linhas.Count > 0).Select(x => $"{x.Nome}: {char.ToLowerInvariant(x.Linhas[0].Frase[0])}{x.Linhas[0].Frase[1..]}")
            .FirstOrDefault();

        var (represas, _) = await painel.RepresasAsync(id, hoje, veGado, cancelamento);
        var situacaoEstoque = veGado ? await estoque.SituacaoAsync(id, hoje, cancelamento) : [];
        var outros = new List<PontoDeAtencao>();

        // Pasto que perde força: o auge do verde a cada inverno caindo, descontada a chuva (leituras desde 2018)
        if (dadosAreas.Count > 0)
        {
            var historico = await leituras.ValidasAsync([.. dadosAreas.Select(d => d.Area.Id)], new DateOnly(2018, 1, 1), cancelamento);
            var chuvaDoHistorico = await chuva.ChuvaAsync(id, new DateOnly(2018, 1, 1), hoje, cancelamento);
            outros.AddRange(dadosAreas
                .Select(d => ServicoCapimPeloSatelite.PerdeForca(d.Area.Id, d.Area.Nome, historico.GetValueOrDefault(d.Area.Id) ?? [], chuvaDoHistorico, hoje))
                .OfType<PerdaDeForca>().Select(p => capimPeloSatelite.Ponto(p, hoje)));
        }

        IReadOnlyList<LoteResumo> lotesAtivos = [];
        IReadOnlyDictionary<Guid, IReadOnlyList<Pesagem>> pesagens = new Dictionary<Guid, IReadOnlyList<Pesagem>>();
        IReadOnlyList<Vedacao> vedadas = [];
        (string Comida, string Agua, string? Primeiro)? frasesAutonomia = null;
        FonteDaFazenda? comidaDaConta = null;
        AutonomiaDaFazenda? contaDaAutonomia = null;
        AjusteDeLotacao? contaDaLotacao = null;
        IReadOnlyList<ContaNaTela>? contasDoGado = null;
        string? chanceDeFaltar = null;
        TesteDeSeca? secaDeUmAno = null;
        CartaoComidaParaASeca? cartaoSeca = null;
        var semRebanho = false;
        var temLeite = false;
        decimal? leiteDia = null;

        if (veGado)
        {
            // Saúde do rebanho: dose atrasada ou desta semana, remédio vencendo e lote perdendo peso
            lotesAtivos = await gado.ListarDaFazendaAsync(id, cancelamento);
            pesagens = await gado.PesagensDosLotesAsync(lotesAtivos.Select(l => l.Id), cancelamento);
            var perdendo = lotesAtivos.Select(l => (l.Id, l.Nome, Data: ServicoSaude.PerdendoPeso(pesagens.GetValueOrDefault(l.Id) ?? [])))
                .Where(x => x.Data is not null).Select(x => (x.Id, x.Nome, x.Data!.Value)).ToList();
            var ativos = lotesAtivos.Select(l => l.Id).ToHashSet();
            var eventosAtivos = (await saude.EventosAsync(id, cancelamento)).Where(e => ativos.Contains(e.LoteId)).ToList();
            outros.AddRange(regraSaude.Pontos(eventosAtivos, await saude.RemediosAsync(id, cancelamento), perdendo, hoje));
            // Época de verme: chuva que molhou o chão no último mês e lote sem vermífugo recente
            outros.AddRange(verminose.Pontos([.. lotesAtivos.Select(l => new LoteParaVerme(l.Id, l.Nome, l.Categoria))], eventosAtivos,
                await chuva.ChuvaAsync(id, hoje.AddDays(-ServicoVerminose.DiasDeChuva), hoje, cancelamento), hoje));
            // Ureia na chegada das chuvas: só o lote em que o produtor informou ureia (quem não informou vê a nota da tela Chuva)
            outros.AddRange(await ureiaNaChuva.PontosAsync(id, hoje, lotesAtivos, cancelamento));
            // Leite: o lote de leite que deu bem menos leite nesta semana do que na anterior
            var lotesDeLeite = lotesAtivos.Where(l => l.Finalidade == FinalidadeLote.Leite).ToList();
            temLeite = lotesDeLeite.Count > 0;
            if (temLeite)
            {
                var producoes = await leite.DaFazendaAsync(id, hoje.AddDays(-2 * ServicoLeite.DiasDaMedia), cancelamento);
                var comLeite = lotesDeLeite.Select(l => new LoteComLeite(l.Id, l.Nome, [.. producoes.Where(p => p.LoteId == l.Id)])).ToList();
                outros.AddRange(regraLeite.Pontos(comLeite, hoje));
                leiteDia = ServicoLeite.LitrosDiaDaFazenda(comLeite, hoje);
            }
            // Nota do corpo: vaca e novilha abaixo do alvo, ou nota caindo
            outros.AddRange(regraEscore.Pontos(await escores.UltimasDaFazendaAsync(id, cancelamento), hoje));
            // Pasto vedado com o prazo que o produtor pensou já vencido
            vedadas = await vedacoes.AbertasAsync(id, cancelamento);
            outros.AddRange(regraVedacao.Pontos(vedadas, hoje));
            // Manutenção: problema em aberto, revisão vencida e cocho do pasto que não dá para o gado de lá
            var estruturas = ServicoManutencao.Situacao(await manutencao.EstruturasAsync(id, cancelamento),
                await manutencao.OcorrenciasAsync(id, cancelamento), hoje);
            outros.AddRange(regraManutencao.Pontos(estruturas, hoje));
            if (estruturas.Any(s => s.Estrutura.Tipo == TipoEstrutura.Cocho && s.Estrutura.AreaId is not null))
                outros.AddRange(regraManutencao.PontosDoCocho(ServicoManutencao.CochoNosPastos(estruturas,
                    await manutencao.GadoNosPastosAsync(id, cancelamento), await parametros.ParametrosAsync(id, cancelamento))));
            semRebanho = lotesAtivos.Count == 0;
            if (lotesAtivos.Count > 0)
            {
                // Calor no gado: dias de calor forte na previsão da semana
                if (await chuva.PrevisaoAsync(id, hoje, cancelamento) is { } previsao)
                    outros.AddRange(calor.Pontos(ServicoCalor.DiasQuentes(previsao, hoje, temLeite), previsao.EmitidaEm, hoje, temLeite));
                // Autonomia: até quando a comida guardada e a água dão sem chuva (guardada uma por dia, para comparar depois)
                var entradas = await autonomia.EntradasAsync(id, hoje, cancelamento);
                var conta = autonomia.Calcular(entradas);
                frasesAutonomia = regraAutonomia.FrasesDoCartao(conta, hoje);
                comidaDaConta = conta.Comida;
                contaDaAutonomia = conta;
                var chuvaDesde2018 = await chuva.ChuvaAsync(id, new DateOnly(2018, 1, 1), hoje, cancelamento);
                var chances = ServicoChanceDeFaltar.Calcular(conta, chuvaDesde2018, hoje);
                chanceDeFaltar = chances.MinBy(c => c.Acaba) is { } primeira ? chance.Frase(primeira, hoje) : null;
                secaDeUmAno = secaLonga.Testar(conta, hoje).Count > 0 ? secaLonga.Testar(conta, hoje, ServicoSecaLonga.DiasDoCartao) : null;
                // Comida para a seca: a conta da lotação até o fim do mês em que a chuva mais vezes pegou aqui
                var invernos = ServicoInverno.AnoAAno(chuvaDesde2018, hoje);
                var alvoDaSeca = ServicoComidaParaASeca.Alvo(invernos, hoje);
                var ajuste = alvoDaSeca is null ? null : (await lotacaoDaFazenda.CarregarAsync(id, hoje, alvoDaSeca.Data, cancelamento)).Conta;
                contaDaLotacao = ajuste;
                var chuvaPegou = ServicoInverno.NaEpoca(hoje)
                    && invernos.FirstOrDefault(a => a.Ano == ServicoInverno.AnoDoInverno(hoje))?.Estado == EstadoInverno.Pegou;
                cartaoSeca = comidaParaASeca.Montar(id, hoje, alvoDaSeca, ajuste, ajuste is null ? null : telaLotacao.Resposta(ajuste, dizerQuem: true),
                    conta, frasesAutonomia.Value, chanceDeFaltar, secaDeUmAno, chuvaPegou);
                var pontosAutonomia = regraAutonomia.Pontos(conta, hoje);
                outros.AddRange(pontosAutonomia);
                // Engorda do confinamento: água do curral, comida até a saída e preço abaixo do custo (o vaqueiro não vê o preço);
                // a água da fonte que já está nos pontos da autonomia não se repete
                foreach (var (engorda, alertas) in await alertasDasEngordas.AvaliarAsync(id, hoje, comDinheiro, cancelamento, (entradas, conta)))
                    outros.AddRange(ServicoAlertasDaEngorda.Pontos(alertas with
                    {
                        Alertas = [.. alertas.Alertas.Where(a => a.Fonte is null || !pontosAutonomia.Any(p => p.Onde == a.Fonte))],
                    }, engorda.Conta.Ciclo, frases.Confinamento, hoje));
                // Lote do pasto ganhando menos que a meta da conta, com o que custa (só quem vê dinheiro)
                if (comDinheiro)
                {
                    contasDoGado = await contasDosLotes.DaFazendaAsync(fazenda, cancelamento);
                    outros.AddRange(contasDoGado.Where(c => c.GanhoAbaixo is not null)
                        .Select(c => regraConta.PontoGanhoAbaixo(c.Lote.Id, c.Lote.Nome, c.GanhoAbaixo!, hoje)));
                }
                if (!soLeitura) await memoria.GravarAsync(id, hoje, conta, cancelamento);
            }

            // Reprodução: diagnóstico na hora ou atrasado e as vazias da estação (o custo delas só para quem vê dinheiro)
            var rep = await reproducao.CarregarAsync(fazenda, comDinheiro, cancelamento);
            outros.AddRange(regraReproducao.Pontos(rep.Situacao, rep.CustoMesCabeca, comDinheiro, hoje));

            // Veranico na previsão enquanto a chuva ainda não pegou
            if (ServicoInverno.NaEpoca(hoje))
            {
                var historico = await chuva.ChuvaAsync(id, new DateOnly(ServicoInverno.AnoDoInverno(hoje), ServicoInverno.MesInicio, 1), hoje, cancelamento);
                outros.AddRange(inverno.Pontos(ServicoInverno.Analisar(historico, ServicoInverno.AnoDoInverno(hoje)),
                    ServicoInverno.Veranico(await chuva.PrevisaoAsync(id, hoje, cancelamento), hoje), hoje));
            }
        }
        var pontos = atencao.Montar(areas, represas, hoje, situacaoEstoque, outros);

        var serie = await chuva.ChuvaAsync(id, hoje.AddDays(-60), hoje, cancelamento);
        var temDadoDeChuva = serie.Count > 0;
        var resumoChuva = ServicoChuva.Resumo(serie, hoje);
        var doPluviometro = resumoChuva.Ultima is { } ultima
            && (await chuva.PluviometroAsync(id, ultima.Data, cancelamento)).Any(c => c.Data == ultima.Data);
        var frasesTrimestre = trimestre.Frase(await chuva.SazonalAsync(id, cancelamento), hoje);
        var notasClima = contextoClimatico.Notas(await clima.DoPeriodoAsync(fazenda.Uf, hoje, hoje, cancelamento), fazenda.Uf, hoje, hoje);

        var rebanho = veGado ? regraGado.Lotacao(lotesAtivos.Select(l => new LoteParaLotacao(l.Quantidade, l.PesoKg))) : null;

        // O painel: as entradas, todas de regras e consultas que as outras telas já usam
        var nasAreas = veGado && areas.Count > 0 ? await gado.NasAreasAsync(areas.Select(a => a.AreaId), cancelamento) : null;
        bool ComGado(SituacaoArea a) => nasAreas is not null && nasAreas.TryGetValue(a.AreaId, out var l) && l.Sum(x => x.Quantidade) > 0;
        var comGado = areas.Where(ComGado).ToList();
        var areasEmAtencao = areas.Count(a => a.Selo is Selo.Atencao or Selo.Critico);
        var pastagens = new EntradasPastagens(areas.Count, areasEmAtencao, resumo?.Frase is not null,
            nasAreas is null ? null : comGado.Count, nasAreas is null ? null : areas.Count(a => a.Tipo == TipoArea.Pasto && !ComGado(a)), vedadas.Count);
        var pior = represas.OrderBy(r => r.Nivel switch
        {
            NivelAgua.Acabando => 0, NivelAgua.Seca => 1, NivelAgua.Atencao => 2, NivelAgua.Boa => 3, _ => 4,
        }).FirstOrDefault();
        var agua = new EntradasAgua(represas.Count,
            pior is not null ? new RepresaNoPainel(pior.Nome, pior.Selo(), pior.Nivel is NivelAgua.Acabando or NivelAgua.Seca or NivelAgua.Atencao) : null,
            represas.Max(r => r.DataFoto), frasesAutonomia?.Agua);
        EntradasRebanho? entradasRebanho = rebanho is { } lotacao
            ? new(lotacao, comGado.Count, comGado.Sum(a => a.Tarefas), pesagens.Values.SelectMany(p => p).Select(p => (DateOnly?)p.Data).Max(), leiteDia)
            : null;

        EntradasFinanceiro? financeiro = null;
        GadoQueDa? ganhos = null;
        PrecoDoBoi? precoMercado = null;
        string? cenarioMercado = null;
        if (veGado && comDinheiro)
        {
            var (fixos, gastos, compras) = await relatorios.GastosAsync(id, cancelamento);
            bool NoAno(DateOnly data) => data.Year == hoje.Year && data <= hoje;
            var vendas = (await vendasGado.VendasAsync(id, cancelamento)).Where(v => NoAno(v.Data)).Sum(v => v.Valor)
                + (await leite.VendasValendoAsync(id, cancelamento)).Where(v => NoAno(v.Data)).Sum(v => v.Valor);
            financeiro = new(RelatorioFinanceiro.Montar(hoje.Year, fixos, gastos, compras, hoje), vendas);
            // Quanto o gado vai dar (os mesmos números da página de cada lote)
            var contas = contasDoGado ?? await contasDosLotes.DaFazendaAsync(fazenda, cancelamento);
            ganhos = GadoQueDa.Montar(contas, regraConta, frases.ResultadoLote);
            // O mercado: o preço da região com a bolsa (B3) do mês; o comparativo com a bolsa fica recolhido
            var lido = await mercado.CarregarAsync(fazenda, cancelamento);
            precoMercado = lido.Preco(hoje, frases.Mercado, $"/fazenda/{id}/mercado#bolsa");
            cenarioMercado = lido.CenarioBolsa(hoje, frases.Mercado);
        }
        EntradasPlanejamento? planejamento = null;
        if (veGado)
        {
            var calendario = await calendarioDaFazenda.MontarAsync(id, hoje, cancelamento, lotesAtivos, vedadas);
            planejamento = new(frasesAutonomia?.Comida, calendario.Etapas.FirstOrDefault(e => e.Agora)?.Titulo,
                temDadoDeChuva ? resumoChuva.Mes : null, podeSimular, comidaDaConta, contaDaAutonomia);
        }
        var entradasPainel = new EntradasPainel(hoje, pastagens, agua, entradasRebanho, financeiro, planejamento, pontos);
        var grupos = regraPainel.Montar(entradasPainel);
        var visao = regraPainel.Visao(entradasPainel);

        string LinkPainel(DestinoPainel destino) => LinkDoPainel(id, destino, soLeitura);
        // A comida, o capim e a água sem chuva: os quadros da tela da seca e o do Pasto (a conta da lotação: os dias do capim
        // não dependem da data-alvo, então sem ela a conta sai sem alvo). Só onde o número "Comida para o gado" leva à tela da
        // seca (sem animais, ele convida a cadastrar lote e fica como está). Cada quadro abre a sua tela
        SemChuvaNoInicioDto? semChuva = null;
        if (contaDaAutonomia is { } contaSeca && visao.Numeros.Any(n => n is { Numero: NumeroPainel.Autonomia, Destino: DestinoPainel.Autonomia }))
        {
            var lotacaoAgora = contaDaLotacao ?? (await lotacaoDaFazenda.CarregarAsync(id, hoje, null, cancelamento)).Conta;
            var rodape = new[] { contaSeca.ComidaNaTela is { } naTela ? regraAutonomia.TrocaCurta(contaSeca, naTela) : null, regraAutonomia.GuardadaCurta(contaSeca) }
                .OfType<string>().Select(x => x.TrimEnd('.')).ToList();
            var lados = regraAutonomia.RespostaComPasto(contaSeca, lotacaoAgora, hoje).Select(l => l with
            {
                Link = l.Tipo switch
                {
                    ParteDaResposta.Pasto => $"/fazenda/{id}/lotacao",
                    ParteDaResposta.Agua => LinkPainel(DestinoPainel.Agua),
                    _ => LinkPainel(DestinoPainel.Autonomia),
                },
            }).ToList();
            semChuva = new(lados, rodape.Count == 0 ? null : string.Join(". ", rodape) + ".", LinkPainel(DestinoPainel.Autonomia));
        }
        string LinkPonto(PontoDeAtencao ponto) => LinkDoPonto(id, ponto, comDinheiro);
        PontoDeAtencaoDto Ponto(PontoDeAtencao p) => new(p, LinkPonto(p));

        var dto = new InicioDto(
            hoje,
            ObterFazendaQueryHandler.Acesso(fazenda, contexto.Acesso),
            veGado,
            podeSimular,
            new VisaoGeralDto(
                [.. visao.Numeros.Select(n => new NumeroNoPainelDto(n.Numero, n.Rotulo, n.Valor, n.Falta, n.Acao, n.Destino, LinkPainel(n.Destino), n.Detalhe))],
                visao.Atencao,
                visao.Financeiro is { } f ? new FinanceiroNoPainelDto(f.Frase, f.Acao, f.Destino, LinkPainel(f.Destino), f.Barras) : null),
            [.. grupos.Select(g => new GrupoNoPainelDto(g.Grupo, g.Titulo, g.Atencao, g.SeloAtencao,
                [.. g.Indicadores.Select(i => new IndicadorDto(i.Rotulo, i.Valor, i.Destino, LinkPainel(i.Destino)))], ServicoPainelGerencial.Visiveis))],
            [.. pontos.Select(Ponto)],
            [.. atencao.AgruparAjudas(pontos.Where(p => p.Gravidade == 0)).Select(a => new GrupoDeAjudaDto(a.Titulo, a.PorQue, a.OQueConferir, [.. a.Itens.Select(Ponto)]))],
            passos,
            fotoNova,
            doisSatelites,
            alertaCar,
            areas,
            resumo,
            areasEmAtencao,
            comoPodeFicar,
            [.. represas.Select(r => new RepresaDto(r, r.Selo()))],
            temDadoDeChuva ? new ChuvaDoInicioDto(resumoChuva.Mes, resumoChuva.Ultimos30, resumoChuva.Ultima, doPluviometro, serie.Max(c => c.Data)) : null,
            frasesTrimestre is { } t ? new FraseComFonteDto(t.Frase, t.Fonte) : null,
            notasClima,
            frasesAutonomia is { } a ? new AutonomiaDoCartaoDto(a.Comida, a.Agua, a.Primeiro) : null,
            chanceDeFaltar,
            secaDeUmAno,
            cartaoSeca,
            semRebanho,
            rebanho,
            temLeite,
            leiteDia,
            ganhos,
            precoMercado,
            cenarioMercado,
            semChuva);
        return BaseResult<InicioDto>.CreateSuccess(dto, "Início da fazenda.");
    }

    /// <summary>A tela que cada linha do painel abre (quem só lê vai à lista, não ao cadastro).</summary>
    public static string LinkDoPainel(Guid fazendaId, DestinoPainel destino, bool soLeitura) => destino switch
    {
        DestinoPainel.Pastos => $"/fazenda/{fazendaId}/pastos",
        DestinoPainel.Agua => $"/fazenda/{fazendaId}/agua",
        DestinoPainel.Autonomia => $"/fazenda/{fazendaId}/autonomia",
        DestinoPainel.Gado => $"/fazenda/{fazendaId}/gado",
        DestinoPainel.PesoDoGado => $"/fazenda/{fazendaId}/gado#peso",
        DestinoPainel.NovoLote => soLeitura ? $"/fazenda/{fazendaId}/gado" : $"/fazenda/{fazendaId}/gado/novo",
        DestinoPainel.Relatorio => $"/fazenda/{fazendaId}/custos/relatorio",
        DestinoPainel.Vendas => $"/fazenda/{fazendaId}/vendas",
        DestinoPainel.Atencao => "#titulo-atencao",
        DestinoPainel.Calendario => $"/fazenda/{fazendaId}/calendario",
        DestinoPainel.Chuva => $"/fazenda/{fazendaId}/chuva",
        DestinoPainel.Simulador => $"/fazenda/{fazendaId}/simulador",
        DestinoPainel.NovaDespesa => soLeitura ? $"/fazenda/{fazendaId}/custos/relatorio" : $"/fazenda/{fazendaId}/custos/despesas",
        DestinoPainel.NovaRepresa => soLeitura ? $"/fazenda/{fazendaId}/agua" : $"/fazenda/{fazendaId}/agua/nova-represa",
        _ => $"/fazenda/{fazendaId}",
    };

    /// <summary>A tela que cada ponto de atenção abre.</summary>
    public static string LinkDoPonto(Guid fazendaId, PontoDeAtencao ponto, bool comDinheiro) => ponto.Recurso switch
    {
        RecursoAtencao.Agua => $"/fazenda/{fazendaId}/agua#represa-{ponto.AreaId}",
        // O pedido de ajuda (a profundidade) abre o cartão já na pergunta
        RecursoAtencao.Contribuicao => LinksDaFazenda.CompletarRepresa(fazendaId, ponto.AreaId),
        RecursoAtencao.Estoque => $"/fazenda/{fazendaId}/estoque",
        RecursoAtencao.Saude => $"/fazenda/{fazendaId}/saude",
        RecursoAtencao.Rebanho => $"/lote/{ponto.AreaId}",
        RecursoAtencao.Manutencao => $"/fazenda/{fazendaId}/manutencao",
        RecursoAtencao.Autonomia => $"/fazenda/{fazendaId}/autonomia",
        RecursoAtencao.Clima => $"/fazenda/{fazendaId}/chuva#inverno",
        RecursoAtencao.Calor => $"/fazenda/{fazendaId}/gado",
        RecursoAtencao.Vedacao => $"/area/{ponto.AreaId}#titulo-vedacao",
        RecursoAtencao.Reproducao => $"/fazenda/{fazendaId}/gado/reproducao",
        RecursoAtencao.Confinamento => comDinheiro ? $"/fazenda/{fazendaId}/confinamento/plano/{ponto.AreaId}"
            : $"/fazenda/{fazendaId}/confinamento/hoje/{ponto.AreaId}",
        _ => $"/fazenda/{fazendaId}/pastos#area-{ponto.AreaId}",
    };
}
