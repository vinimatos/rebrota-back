using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

using Rebrota.Api.Infrastructure;

namespace Rebrota.Api.Application.Servicos;

/// <summary>O que a tela "Mercado do boi" e o resumo do Início leem do banco, carregado do mesmo jeito nos dois.</summary>
/// <param name="Praca">A praça do preço principal, da região da fazenda; nula: nenhuma na região.</param>
/// <param name="Historico">Os preços da praça desde um mês antes do começo do gráfico (vazio sem praça).</param>
/// <param name="CurvaBolsa">A curva do último pregão, se ainda vale mostrar (<see cref="ServicoBoiNaBolsa.QueVale(IReadOnlyList{PrecoFuturo}, DateOnly)"/>).</param>
/// <param name="Diferenca">Quanto a praça costuma ficar da bolsa (nula: sem praça, sem bolsa ou sem dia comparado).</param>
public sealed record MercadoLido(PracaComPreco? Praca, IReadOnlyList<PracaComPreco> OutrasPracas, IReadOnlyList<PrecoDoDia> Historico,
    TendenciaDoPreco? Tendencia, IReadOnlyList<PrecoFuturo> CurvaBolsa, DiferencaDaRegiao? Diferenca)
{
    /// <summary>
    /// As linhas do resumo (<see cref="ServicoResumoDoMercado"/>) com os lotes de corte que já têm conta (os que não têm a
    /// compra ficam de fora: sem conta, não há lucro nem prejuízo para dizer).
    /// </summary>
    public IReadOnlyList<LinhaDoResumo> Resumo(IEnumerable<ContaNaTela> contas, DateOnly hoje, FrasesMercado t) =>
        ServicoResumoDoMercado.Montar(Praca, Tendencia,
            [.. contas.Where(c => c.Resultado is not null)
                .Select(c => new LoteNoMercado(c.Lote.Id, c.Lote.Nome, c.Resultado!.Situacao, c.Resultado.PrecoEquilibrio, c.Resultado.DataVenda))],
            CurvaBolsa, Diferenca, hoje, t);

    /// <summary>
    /// O cartão do preço (<c>_PrecoDoBoi</c>), igual na tela do mercado e no Início: a praça, como andou e a cotação da bolsa
    /// (B3) do mês, que leva a <paramref name="linkBolsa"/>.
    /// </summary>
    public PrecoDoBoi Preco(DateOnly hoje, FrasesMercado t, string linkBolsa)
    {
        var bolsa = ServicoBoiNaBolsa.Curva(CurvaBolsa, Diferenca, hoje);
        return new(Praca, Tendencia, bolsa.Count > 0 ? ServicoBoiNaBolsa.Agora(bolsa[0], CurvaBolsa[0].Pregao, hoje, t) : null, linkBolsa, hoje);
    }

    /// <summary>O cenário da bolsa numa linha (<see cref="ServicoBoiNaBolsa.Cenario"/>); nulo sem bolsa atual.</summary>
    public string? CenarioBolsa(DateOnly hoje, FrasesMercado t) => CurvaBolsa.Count == 0 ? null
        : ServicoBoiNaBolsa.Cenario(ServicoBoiNaBolsa.Curva(CurvaBolsa, Diferenca, hoje), CurvaBolsa.Max(c => c.Pregao), Praca, hoje, t);
}

/// <summary>O que o cartão do preço do boi mostra (partial <c>_PrecoDoBoi</c>).</summary>
/// <param name="Bolsa">A linha da bolsa (B3) do mês, já com o preço e o fechamento; nula: a bolsa não está disponível.</param>
/// <param name="LinkBolsa">Para onde a linha da bolsa leva (o bloco da bolsa na tela do mercado).</param>
public sealed record PrecoDoBoi(PracaComPreco? Praca, TendenciaDoPreco? Tendencia, string? Bolsa, string LinkBolsa, DateOnly Hoje);

/// <summary>Carrega o <see cref="MercadoLido"/> da fazenda: a praça da região e o histórico dela, a bolsa e a diferença.</summary>
public sealed class MercadoDaFazenda(PracasDaFazenda pracas, RepositorioCotacoes cotacoes, RepositorioPrecoFuturo futuros, Relogio relogio)
{
    public async Task<MercadoLido> CarregarAsync(Core.Dominio.Fazenda fazenda, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var (praca, outras) = ServicoMercado.PracasDaRegiao(await pracas.CarregarAsync(fazenda, CategoriaCotacao.BoiGordo, cancelamento), fazenda.Uf);
        IReadOnlyList<PrecoDoDia> historico = [];
        TendenciaDoPreco? tendencia = null;
        if (praca is not null)
        {
            // Um mês a mais antes do começo do gráfico: a comparação com um mês atrás precisa dele no começo do mês
            var desde = ServicoMercado.InicioDoHistorico(hoje).AddDays(-(ServicoMercado.DiasAntes + ServicoMercado.FolgaDias));
            historico = await cotacoes.HistoricoDaPracaAsync(praca.Cotacao.Uf, praca.Cotacao.PracaChave, CategoriaCotacao.BoiGordo,
                desde, hoje, cancelamento);
            tendencia = ServicoMercado.Tendencia(historico, hoje);
        }

        // O boi na bolsa: a curva do último pregão e, com a praça da região, quanto ela costuma ficar da bolsa
        var curva = ServicoBoiNaBolsa.QueVale(await futuros.UltimaCurvaAsync(hoje, cancelamento), hoje);
        var diferenca = curva.Count > 0 && praca is not null
            ? ServicoBoiNaBolsa.Diferenca(historico, await futuros.MesDoPregaoAsync(hoje.AddDays(-ServicoBoiNaBolsa.JanelaDias), hoje, cancelamento), hoje)
            : null;
        return new(praca, outras, historico, tendencia, curva, diferenca);
    }
}
