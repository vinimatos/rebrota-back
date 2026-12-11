using Rebrota.Core.Dados;
using Rebrota.Core.Servicos;

using Rebrota.Api.Infrastructure;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Junta do banco tudo o que a linha do tempo da fazenda precisa e a monta. Serve às duas partes do Histórico:
/// o clima (com a chuva e as leituras do satélite, para o pasto verdejando) e as atividades (só o gado e os
/// pastos: sem a chuva, que não é atividade, a consulta fica mais leve).
/// </summary>
public sealed class HistoricoDaFazenda(RepositorioGado gado, RepositorioChuva chuva, RepositorioAreas areas, RepositorioLeituras leituras,
    LinhaDoTempo linha, RepositorioDivisao divisao, Relogio relogio, RepositorioEstoque estoque, RepositorioCustos custos, RepositorioDespesas despesas,
    RepositorioProtocolo protocolos, RepositorioAlteracoes alteracoes)
{
    /// <summary>
    /// A gestão da fazenda como atividades: compras, saídas e contagens de ração, custos fixos, despesas, protocolos e
    /// as correções e exclusões desses lançamentos (<see cref="AtividadesDeGestao"/>).
    /// </summary>
    public async Task<IReadOnlyList<EventoFazenda>> GestaoAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento) =>
        AtividadesDeGestao.Montar(await estoque.MovimentosAsync(fazendaId, cancelamento), await custos.LancamentosAsync(fazendaId, cancelamento),
            await despesas.ListarAsync(fazendaId, cancelamento), await protocolos.CadastrosAsync(fazendaId, cancelamento),
            await alteracoes.ListarAsync(fazendaId, limite: 1000, cancelamento: cancelamento),
            instante => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instante, relogio.Fuso).DateTime), hoje);

    /// <summary>Os anos da linha do tempo, do mais novo para o mais antigo, e a série de chuva (vazia sem o clima).</summary>
    public async Task<(IReadOnlyList<AnoNaLinha> Anos, IReadOnlyList<ChuvaDia> Chuva)> MontarAsync(Guid fazendaId, DateOnly hoje, bool comClima,
        CancellationToken cancelamento)
    {
        // Ativos e encerrados: o histórico de quem já saiu continua valendo
        var ativos = await gado.ListarDaFazendaAsync(fazendaId, cancelamento);
        var encerrados = await gado.EncerradosAsync(fazendaId, cancelamento);
        var lotes = ativos.Select(l => (l.Id, l.Nome, l.CriadoEm)).Concat(encerrados.Select(l => (l.Id, l.Nome, l.CriadoEm))).ToList();
        var dados = new Dictionary<Guid, Core.Dominio.Lote>();
        foreach (var l in lotes) if (await gado.ObterAsync(l.Id, cancelamento) is { } lote) dados[l.Id] = lote;
        var ids = lotes.Select(l => l.Id).ToList();
        var locais = await gado.LocaisDosLotesAsync(ids, cancelamento);
        var pesagens = await gado.PesagensDosLotesAsync(ids, cancelamento);
        var suplementos = await gado.SuplementosDosLotesAsync(ids, cancelamento);
        var naLinha = new List<LoteNaLinha>();
        foreach (var l in lotes)
            naLinha.Add(new LoteNaLinha(l.Nome, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(l.CriadoEm, relogio.Fuso).DateTime),
                locais.GetValueOrDefault(l.Id) ?? [], pesagens.GetValueOrDefault(l.Id) ?? [], suplementos.GetValueOrDefault(l.Id) ?? [])
            {
                Alteracoes = await gado.AlteracoesAsync(l.Id, cancelamento),
                Lote = dados.GetValueOrDefault(l.Id),
            });

        // A área dividida sai do painel, mas o que aconteceu nela antes da divisão continua na história
        var divisoes = await divisao.DaFazendaAsync(fazendaId, cancelamento);
        var juncoes = await divisao.JuncoesDaFazendaAsync(fazendaId, cancelamento);
        // Idem para os pastos que viraram um só ao tirar a cerca
        var mudadas = await divisao.CercasMudadasAsync(fazendaId, cancelamento);
        var nomes = await areas.TrocasDeNomeAsync(fazendaId, cancelamento);

        IReadOnlyList<ChuvaDia> serie = [];
        List<AreaNaLinha> comLeituras = [];
        if (comClima)
        {
            serie = await chuva.ChuvaAsync(fazendaId, ServicoPainel.InicioDoHistorico, hoje, cancelamento);
            var divididas = divisoes.Select(d => d.AreaOriginalId).Concat(juncoes.SelectMany(j => new[] { j.AreaAId, j.AreaBId }))
                .Concat(mudadas.SelectMany(m => new[] { m.AreaAId, m.AreaBId })).ToHashSet();
            var lista = (await areas.ListarDaFazendaAsync(fazendaId, soAtivas: false, cancelamento))
                .Where(a => a.Tipo != Core.Dominio.TipoArea.Represa && (a.Ativa || divididas.Contains(a.Id))).ToList();
            var porArea = await leituras.ValidasAsync([.. lista.Select(a => a.Id)], ServicoPainel.InicioDoHistorico, cancelamento);
            comLeituras = [.. lista.Select(a => new AreaNaLinha(a.Nome, porArea[a.Id]))];
        }

        return (linha.Montar(naLinha, serie, comLeituras, hoje, divisoes, juncoes, nomes, mudadas), serie);
    }
}
