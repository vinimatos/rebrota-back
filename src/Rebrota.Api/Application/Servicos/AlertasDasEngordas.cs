using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Os alertas das engordas em andamento (<see cref="ServicoAlertasDaEngorda"/>) com a mesma conta da autonomia: a água
/// da fonte onde o lote bebe e o estoque com o que as engordas comem (o resto da palma e da capineira no campo conta).
/// Servem à visão geral, ao plano e ao trato do dia.
/// </summary>
public sealed class AlertasDasEngordas(EngordasDaFazenda engordas, AutonomiaDaFazendaWeb autonomia, ServicoEstoque regraEstoque, Frases frases)
{
    /// <param name="podeVerDinheiro">Falso para o vaqueiro: sem o alerta do preço e sem os reais do ganho abaixo do plano.</param>
    /// <param name="pronta">A autonomia já calculada na tela (para não refazer a conta).</param>
    public async Task<IReadOnlyList<(EngordaDaFazenda Engorda, AlertasDaEngorda Alertas)>> AvaliarAsync(Guid fazendaId, DateOnly hoje, bool podeVerDinheiro,
        CancellationToken cancelamento, (EntradasAutonomia Entradas, AutonomiaDaFazenda Conta)? pronta = null)
    {
        var lidas = await engordas.LerAsync(fazendaId, cancelamento);
        var emAndamento = lidas.Lista.Where(e => e.Conta.EmAndamento).ToList();
        if (emAndamento.Count == 0) return [];
        var entradas = pronta?.Entradas ?? await autonomia.EntradasAsync(fazendaId, hoje, cancelamento);
        var conta = pronta?.Conta ?? autonomia.Calcular(entradas);
        var estoque = regraEstoque.Calcular(entradas.Compras, entradas.Contagens, entradas.Consumos, hoje, entradas.Saidas);
        return [.. emAndamento.Select(e => (e, ServicoAlertasDaEngorda.Avaliar(e.Conta, e.Projetado.Projecao, e.Lote,
            ServicoAlertasDaEngorda.AguaDoLote(conta, entradas, e.Conta.Ciclo.Dados.LoteId!.Value), estoque, entradas.Consumos, lidas.Produtos,
            lidas.Numeros, frases.Confinamento, hoje, podeVerDinheiro, e.Projetado.Ganho, e.Projetado.Planejada)))];
    }

    /// <summary>Os alertas de uma engorda (nenhum quando ela não está em andamento).</summary>
    public async Task<AlertasDaEngorda> DaEngordaAsync(Guid fazendaId, Guid cicloId, DateOnly hoje, bool podeVerDinheiro, CancellationToken cancelamento) =>
        (await AvaliarAsync(fazendaId, hoje, podeVerDinheiro, cancelamento)).FirstOrDefault(x => x.Engorda.Conta.Ciclo.Id == cicloId).Alertas
        ?? AlertasDaEngorda.Nenhum;
}
