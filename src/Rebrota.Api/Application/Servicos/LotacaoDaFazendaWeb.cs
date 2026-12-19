using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>Tudo o que a tela "Quanto gado a comida aguenta" mostra: a conta e o que ela usou.</summary>
public sealed record LotacaoNaTela(AjusteDeLotacao Conta, ParametrosPasto Parametros, IReadOnlyDictionary<string, decimal> MateriaSeca,
    IReadOnlyList<Area> Pastos, IReadOnlyDictionary<Guid, MedidaDeCapim> Medidas)
{
    /// <summary>A reta dos cortes de 1 m² com o satélite (nula: os cortes ainda não bastam).</summary>
    public CalibracaoCapim? Calibracao { get; init; }
    /// <summary>O capim pelo satélite dos pastos sem medida (a conta usa a ponta de baixo da faixa).</summary>
    public IReadOnlyDictionary<Guid, CapimDoSatelite> DoSatelite { get; init; } = new Dictionary<Guid, CapimDoSatelite>();
}

/// <summary>
/// Lê do banco o que o ajuste de lotação usa e faz a conta (<see cref="ServicoAjusteLotacao"/>): os lotes ativos com o peso
/// mais recente e o lugar (no curral, fica de fora), o descarte marcado em cada lote, o capim medido de cada pasto, o saldo
/// de palma, silagem e feno do estoque (com a palma e a capineira que ainda estão no campo, como na conta da seca) com a
/// matéria seca do catálogo dos alimentos e os parâmetros do pasto.
/// </summary>
public sealed class LotacaoDaFazendaWeb(RepositorioGado gado, RepositorioAreas areas, RepositorioLotacao lotacao, RepositorioParametrosPasto parametros,
    RepositorioIngredientes ingredientes, EstoqueDaFazenda estoque, RepositorioCapim capim, RepositorioLeituras leituras)
{
    public async Task<LotacaoNaTela> CarregarAsync(Guid fazendaId, DateOnly hoje, DateOnly? alvo, CancellationToken cancelamento)
    {
        var lotes = await gado.ListarDaFazendaAsync(fazendaId, cancelamento);
        var detalhes = await lotacao.DetalhesAsync(fazendaId, cancelamento);
        var pastos = (await areas.ListarDoProdutorAsync(fazendaId, cancelamento)).Where(a => a.Tipo != TipoArea.Represa).ToList();
        var medidas = await lotacao.UltimasMedidasAsync(fazendaId, cancelamento);
        var numeros = await parametros.ParametrosAsync(cancelamento);
        var materiaSeca = await MateriaSecaAsync(cancelamento);
        var (situacao, noCampo) = await estoque.SituacaoComCampoAsync(fazendaId, hoje, cancelamento);
        var reservas = ServicoAjusteLotacao.Reservas(situacao, materiaSeca, noCampo);

        // Pasto sem medida: o capim pelo satélite, calibrado com os cortes de 1 m² da fazenda (só quando eles bastam)
        var cortes = await capim.CortesSecosDaFazendaAsync(fazendaId, cancelamento);
        CalibracaoCapim? calibracao = null;
        var doSatelite = new Dictionary<Guid, CapimDoSatelite>();
        if (cortes.Count >= ServicoCapimPeloSatelite.MinimoPares && pastos.Count > 0)
        {
            var desde = cortes.Min(c => c.Corte.Data).AddDays(-ServicoCapimPeloSatelite.DiasDoPar);
            var lidas = await leituras.ValidasAsync([.. pastos.Select(p => p.Id)], desde, cancelamento);
            calibracao = ServicoCapimPeloSatelite.Calibrar(ServicoCapimPeloSatelite.Pares(cortes, lidas));
            if (calibracao is not null)
                foreach (var p in pastos.Where(p => !medidas.ContainsKey(p.Id)))
                    if (ServicoCapimPeloSatelite.Estimar(calibracao, p.Id, lidas.GetValueOrDefault(p.Id) ?? [], hoje) is { } estimado)
                        doSatelite[p.Id] = estimado;
        }

        var conta = ServicoAjusteLotacao.Calcular(
            [.. lotes.Select(l => new LoteParaAjuste(l.Id, l.Nome, l.Categoria, l.Quantidade, l.PesoKg, l.CurralId is not null,
                detalhes.GetValueOrDefault(l.Id)?.Improdutivos ?? 0, detalhes.GetValueOrDefault(l.Id)?.PesoAbate ?? 0))],
            [.. pastos.Select(p => medidas.GetValueOrDefault(p.Id) is { } m
                ? new PastoParaAjuste(p.Id, p.Nome, p.Tipo, p.TarefasNaTela, m.KgSecoPorTarefa, m.Data)
                : new PastoParaAjuste(p.Id, p.Nome, p.Tipo, p.TarefasNaTela, doSatelite.GetValueOrDefault(p.Id)?.De, doSatelite.GetValueOrDefault(p.Id)?.Leitura))],
            reservas, numeros, hoje, alvo);
        return new(conta, numeros, materiaSeca, pastos, medidas) { Calibracao = calibracao, DoSatelite = doSatelite };
    }

    /// <summary>
    /// Para os dias da comida guardada que nenhum lote come ainda (conta da seca): quanto o rebanho no pasto come seco por
    /// dia, a mesma demanda desta conta, e a matéria seca do catálogo.
    /// </summary>
    public async Task<(decimal DemandaKgSecoDia, IReadOnlyDictionary<string, decimal> MateriaSeca)> ParaAComidaGuardadaAsync(Guid fazendaId,
        CancellationToken cancelamento)
    {
        var lotes = await gado.ListarDaFazendaAsync(fazendaId, cancelamento);
        var numeros = await parametros.ParametrosAsync(cancelamento);
        var demanda = ServicoAjusteLotacao.Demanda(
            [.. lotes.Select(l => new LoteParaAjuste(l.Id, l.Nome, l.Categoria, l.Quantidade, l.PesoKg, l.CurralId is not null, 0, 0))], numeros);
        return (demanda, await MateriaSecaAsync(cancelamento));
    }

    /// <summary>A matéria seca (% do peso natural) da palma, da silagem e do feno no catálogo dos alimentos.</summary>
    public async Task<IReadOnlyDictionary<string, decimal>> MateriaSecaAsync(CancellationToken cancelamento) =>
        (await ingredientes.CatalogoAsync(cancelamento))
            .Where(i => i.Codigo is CodigosIngrediente.Palma or CodigosIngrediente.SilagemSorgo or CodigosIngrediente.FenoBuffel)
            .ToDictionary(i => i.Codigo, i => i.Composicao.MsPct);
}
