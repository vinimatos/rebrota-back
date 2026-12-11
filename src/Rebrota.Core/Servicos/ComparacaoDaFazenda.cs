using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>A comparação de duas fotos de uma fazenda, com o que ela precisa para o mapa e a escolha das datas.</summary>
public sealed record DadosDaComparacao(IReadOnlyList<DadosDaArea> Areas, IReadOnlyList<FotoDaFazenda> Fotos, ComparacaoDeFotos? Comparacao);

/// <summary>Lê o banco (leituras, faixas, chuva, onde os lotes estiveram) e passa pelo <see cref="ServicoMudancaDoPasto"/>.</summary>
public sealed class ComparacaoDaFazenda(ServicoPainel painel, RepositorioChuva chuva, RepositorioGado gado, RepositorioLeituras leituras,
    ServicoMudancaDoPasto regra)
{
    /// <param name="comGado">Falso para quem não vê o rebanho (administrador comum): a comparação sai sem o gado.</param>
    public async Task<DadosDaComparacao> MontarAsync(Guid fazendaId, DateOnly? de, DateOnly? ate, AtalhoComparacao? atalho, bool comGado,
        DateOnly hoje, CancellationToken cancelamento = default)
    {
        var areas = (await painel.DaFazendaAsync(fazendaId, hoje, cancelamento)).Where(d => d.Area.Tipo != TipoArea.Represa).ToList();
        var paraComparar = areas.Select(d => new AreaParaComparar(d.Area.Id, d.Area.Nome, d.Area.Tipo, d.Leituras, d.Faixas)).ToList();
        var fotos = ServicoMudancaDoPasto.Fotos(paraComparar);
        if (ServicoMudancaDoPasto.Escolher(fotos, de, ate, atalho) is not { } datas) return new(areas, fotos, null);

        var dias = await chuva.ChuvaAsync(fazendaId, datas.De, datas.Ate, cancelamento);
        var ocupacoes = comGado ? await gado.OcupacoesAsync(fazendaId, datas.De, cancelamento) : null;
        return new(areas, fotos, regra.Comparar(paraComparar, dias, ocupacoes, datas.De, datas.Ate, hoje));
    }

    /// <summary>Gera as notificações da última foto, das chuvas fortes recentes e a dos dois satélites. Devolve quantas são novas.</summary>
    public async Task<int> NotificarAsync(Guid fazendaId, RepositorioNotificacoes notificacoes, DateOnly hoje, CancellationToken cancelamento = default)
    {
        var dados = await MontarAsync(fazendaId, null, null, null, comGado: true, hoje, cancelamento);
        var lista = new List<NovaNotificacao>();
        if (dados.Comparacao is { } comparacao) lista.AddRange(regra.Notificacoes(fazendaId, comparacao, hoje));
        var recentes = await chuva.ChuvaAsync(fazendaId, hoje.AddDays(-ServicoMudancaDoPasto.DiasParaAvisarChuva), hoje, cancelamento);
        lista.AddRange(regra.NotificacoesDeChuva(fazendaId, recentes, hoje));
        lista.AddRange(regra.NotificacaoDoisSatelites(fazendaId, await leituras.TemFotoDoLandsatAsync(fazendaId, cancelamento), hoje));
        return await notificacoes.GravarAsync(fazendaId, lista, cancelamento);
    }
}
