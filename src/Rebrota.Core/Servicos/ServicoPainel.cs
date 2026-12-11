using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Uma área com a situação calculada e os dados que os gráficos usam.</summary>
public sealed record DadosDaArea(Area Area, SituacaoArea Situacao, IReadOnlyList<LeituraPonto> Leituras, IReadOnlyList<FaixaMes> Faixas);

/// <summary>Lê o banco e passa pela regra: o que o painel e o detalhe da área mostram.</summary>
public sealed class ServicoPainel(RepositorioAreas areas, RepositorioLeituras leituras, LeituraDoPastoService regra,
    RepositorioChuva chuva, ServicoChuva regraChuva, RepositorioAgua agua, ServicoRepresa regraAgua, RepositorioGado gado, ServicoGanho ganho,
    RepositorioHoraDeMudar mudanca, ServicoHoraDeMudar regraMudanca, RepositorioCurrais currais, RepositorioParametros parametros)
{
    /// <summary>
    /// A água de cada represa do produtor (<see cref="RepresaDoProdutor"/>: a aguada achada fora da cerca não entra): como está o espelho e até quando dura se não chover, com o
    /// gado marcado como bebendo nela (o lote no curral, na fonte do curral). Também devolve os lotes ativos (para o "quais
    /// lotes bebem aqui").
    /// </summary>
    public async Task<(IReadOnlyList<SituacaoRepresa> Represas, IReadOnlyList<LoteNaRepresa> Lotes)> RepresasAsync(
        Guid fazendaId, DateOnly hoje, bool mostrarGado, CancellationToken cancelamento = default)
    {
        var represas = (await areas.ListarDoProdutorAsync(fazendaId, cancelamento)).Where(a => a.Tipo == TipoArea.Represa).ToList();
        if (represas.Count == 0) return ([], []);
        var leiturasAgua = await agua.LeiturasAsync([.. represas.Select(r => r.Id)], cancelamento);
        var outras = await agua.OutrasAguasAsync(fazendaId, cancelamento);
        var lotes = (await agua.LotesComFonteAsync(fazendaId, cancelamento))
            .Select(l => new LoteNaConta(l.Lote, l.RepresaId, l.EstruturaId, Outras: outras.GetValueOrDefault(l.Lote.Id))).ToList();
        // O ganho das últimas pesagens: com ele, o gado bebe mais a cada dia (a data mais cedo da água)
        var pesagens = await gado.PesagensDosLotesAsync(lotes.Select(l => l.Lote.Id), cancelamento);
        lotes = [.. lotes.Select(l => l with
        {
            Lote = l.Lote with { GanhoKgDia = ganho.GanhoParaProjetar(pesagens.GetValueOrDefault(l.Lote.Id) ?? [], hoje)?.GanhoPorDia },
        })];
        var noCurral = await currais.ListarAsync(fazendaId, cancelamento);
        if (noCurral.Any(c => c.Lotes.Count > 0))
        {
            var numeros = await parametros.ParametrosAsync(fazendaId, cancelamento);
            lotes = [.. lotes.Select(l =>
            {
                var (lote, represa, estrutura) = ServicoCurral.BebeNoCurral(l.Lote, l.RepresaId, l.EstruturaId, noCurral, numeros);
                // No curral, bebe só na água do curral
                return lote.LitrosCabecaDia is null ? l with { Lote = lote } : new LoteNaConta(lote, represa, estrutura);
            })];
        }
        // O lote que bebe em mais de uma água entra em cada represa com a parte dele
        return ([.. represas.Select(r => regraAgua.Avaliar(r.Id, r.Nome, (double?)r.ProfundidadeM, leiturasAgua[r.Id],
            [.. lotes.Where(l => l.BebeEm(r.Id, null)).Select(l => l.NaFonte)], hoje, mostrarGado, produtor: r.Produtor))],
            mostrarGado
                ? [.. lotes.Select(l => new LoteNaRepresa(l.Lote, l.RepresaId, [.. (l.Outras ?? []).Where(f => f.Represa is not null).Select(f => f.Represa!.Value)]))]
                : []);
    }

    /// <summary>
    /// "Quando mudar o lote" do pasto (só pasto e piquete, que têm o capim seco em pé), ou nulo sem gado nele.
    /// A faixa mostrada fica guardada para cada lote do pasto (quando ele sair, o banco grava a data real).
    /// </summary>
    public async Task<HoraDeMudar?> HoraDeMudarAsync(Area area, DateOnly hoje, CancellationToken cancelamento = default)
    {
        if (area.Tipo is not (TipoArea.Pasto or TipoArea.Piquete)) return null;
        var lotes = await mudanca.LotesNoPastoAsync(area.Id, cancelamento);
        if (lotes.Count == 0) return null;
        var pesagens = await gado.PesagensDosLotesAsync(lotes.Select(l => l.Id), cancelamento);
        lotes = [.. lotes.Select(l => l with { GanhoKgDia = ganho.GanhoParaProjetar(pesagens.GetValueOrDefault(l.Id) ?? [], hoje)?.GanhoPorDia })];
        var fotos = (await leituras.ValidasAsync([area.Id], InicioDoHistorico, cancelamento)).GetValueOrDefault(area.Id) ?? [];
        var hora = regraMudanca.Calcular(fotos, await mudanca.SaidasAsync(area.Id, cancelamento), lotes, hoje);
        if (hora is { De: { } de, Ate: { } ate })
            await mudanca.RegistrarEstimativaAsync(area.Id, lotes.Select(l => l.Id), hoje, de, ate, hora.SaidasUsadas, hora.Aproximada, cancelamento);
        return hora;
    }

    /// <summary>Início da série usada para aprender a resposta à chuva (o histórico do Sentinel-2 começa em 2018).</summary>
    public static readonly DateOnly InicioDoHistorico = new(2018, 1, 1);

    /// <summary>
    /// "O que pode vir" de cada área: a previsão mais recente da fazenda cruzada com a resposta de cada
    /// área à chuva, aprendida com a chuva e o satélite da própria fazenda. Vazio sem previsão.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, (string Frase, string Fonte)>> OQuePodeVirAsync(Guid fazendaId, IReadOnlyList<Area> lista,
        DateOnly hoje, CancellationToken cancelamento = default)
    {
        var previsao = await chuva.PrevisaoAsync(fazendaId, hoje, cancelamento);
        if (previsao is null || lista.Count == 0) return new Dictionary<Guid, (string, string)>();
        var serie = await chuva.ChuvaAsync(fazendaId, InicioDoHistorico, hoje, cancelamento);
        var porArea = serie.Count == 0 ? null : await leituras.ValidasAsync([.. lista.Select(a => a.Id)], InicioDoHistorico, cancelamento);
        var resultado = new Dictionary<Guid, (string, string)>();
        foreach (var area in lista.Where(a => a.Tipo != TipoArea.Represa))
        {
            var resposta = porArea is null ? new RespostaAChuva(null, null, 0, 0) : ServicoChuva.Aprender(serie, porArea[area.Id]);
            if (regraChuva.OQuePodeVir(previsao, resposta, area.Tipo, hoje) is { } linha) resultado[area.Id] = linha;
        }
        return resultado;
    }

    /// <summary>Áreas ativas da fazenda, da mais crítica para a melhor (a primeira vai em destaque).</summary>
    public async Task<IReadOnlyList<DadosDaArea>> DaFazendaAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento = default)
    {
        var lista = await areas.ListarDaFazendaAsync(fazendaId, soAtivas: true, cancelamento);
        var dados = await AvaliarAsync(lista, hoje, cancelamento);
        return [.. dados.OrderByDescending(d => d.Situacao.Gravidade).ThenByDescending(d => d.Area.Tarefas)];
    }

    public async Task<DadosDaArea> DaAreaAsync(Area area, DateOnly hoje, CancellationToken cancelamento = default) =>
        (await AvaliarAsync([area], hoje, cancelamento))[0];

    private async Task<List<DadosDaArea>> AvaliarAsync(IReadOnlyList<Area> lista, DateOnly hoje, CancellationToken cancelamento)
    {
        if (lista.Count == 0) return [];
        var ids = lista.Select(a => a.Id).ToList();
        // Ano passado inteiro: "desde quando" olha até 12 meses para trás e a média móvel de janeiro usa dezembro
        var porArea = await leituras.ValidasAsync(ids, new DateOnly(hoje.Year - 1, 1, 1), cancelamento);
        var faixas = await leituras.FaixasAsync(ids, cancelamento);
        return [.. lista.Select(a =>
        {
            var situacao = regra.Avaliar(new AreaParaLeitura(a.Id, a.Nome, a.Tipo, a.TarefasNaTela), porArea[a.Id], faixas[a.Id], hoje);
            return new DadosDaArea(a, situacao, porArea[a.Id], faixas[a.Id]);
        })];
    }
}
