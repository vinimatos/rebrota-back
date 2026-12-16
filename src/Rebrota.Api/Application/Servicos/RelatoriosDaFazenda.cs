using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>Os gastos lançados da fazenda, como o relatório financeiro os soma (<see cref="RelatorioFinanceiro"/>).</summary>
/// <param name="Gastos">Despesas lançadas, mais a saúde do rebanho e a manutenção como despesas (sem lançar duas vezes).</param>
public sealed record GastosDaFazenda(IReadOnlyList<CustoFixo> Fixos, IReadOnlyList<Despesa> Gastos, IReadOnlyList<CompraRacao> Compras);

/// <summary>O que o relatório de seca usa: a chuva desde 2018 e as leituras válidas de cada área (sem represa).</summary>
public sealed record SecaDaFazenda(IReadOnlyList<ChuvaDia> Chuva, IReadOnlyList<AreaDoRelatorio> Areas);

/// <summary>
/// Os dados dos relatórios feitos para terceiros (seca e financeiro), lidos num lugar só: as telas do produtor e o
/// retrato do agente de crédito (<see cref="RetratoDaFazendaWeb"/>) mostram sempre a mesma conta.
/// </summary>
public sealed class RelatoriosDaFazenda(RepositorioCustos custos, RepositorioDespesas despesas, RepositorioEstoque estoque, RepositorioSaude saude,
    RepositorioManutencao manutencao, RepositorioChuva chuva, RepositorioAreas areas, RepositorioLeituras leituras, ServicoManutencao regrasManutencao)
{
    public static readonly DateOnly InicioDaSeca = new(2018, 1, 1);

    public async Task<GastosDaFazenda> GastosAsync(Guid fazendaId, CancellationToken cancelamento)
    {
        var (fixos, lancadas, compras) = (await custos.ListarAsync(fazendaId, cancelamento), await despesas.ValendoAsync(fazendaId, cancelamento),
            await estoque.ComprasAsync(fazendaId, cancelamento));
        // Custos da saúde do rebanho, da manutenção e dos carros-pipa entram como despesas do relatório, sem estarem lançados
        // como despesa (não somam duas vezes)
        var estruturas = await manutencao.EstruturasAsync(fazendaId, cancelamento);
        IReadOnlyList<Despesa> gastos = [.. lancadas, .. ServicoSaude.ComoDespesas(await saude.EventosAsync(fazendaId, cancelamento)),
            .. ServicoManutencao.ComoDespesas(await manutencao.OcorrenciasAsync(fazendaId, cancelamento), estruturas),
            .. regrasManutencao.ComoDespesas(await manutencao.CarrosPipaAsync(fazendaId, cancelamento: cancelamento), estruturas)];
        return new(fixos, gastos, compras);
    }

    /// <summary>
    /// Os custos lançados na manutenção (consertos e carros-pipa) e na saúde do rebanho, que entram nas contas sem estar nas despesas, com o link de
    /// onde foram lançados: a despesa nova com o mesmo valor avisa antes de contar duas vezes.
    /// </summary>
    public async Task<IReadOnlyList<GastoDeOutraTela>> DeOutrasTelasAsync(Guid fazendaId, CancellationToken cancelamento)
    {
        var estruturas = await manutencao.EstruturasAsync(fazendaId, cancelamento);
        var daManutencao = (await manutencao.OcorrenciasAsync(fazendaId, cancelamento)).Where(o => o.Custo is > 0)
            .Select(o => new GastoDeOutraTela(ServicoManutencao.ComoDespesas([o], estruturas).Single(), OrigemDoGasto.Manutencao,
                $"/fazenda/{fazendaId}/manutencao/{o.EstruturaId}"));
        var dosCarrosPipa = (await manutencao.CarrosPipaAsync(fazendaId, cancelamento: cancelamento)).Where(p => p.Valor is > 0)
            .Select(p => new GastoDeOutraTela(regrasManutencao.ComoDespesas([p], estruturas).Single(), OrigemDoGasto.Manutencao,
                $"/fazenda/{fazendaId}/manutencao/{p.EstruturaId}"));
        var daSaude = ServicoSaude.ComoDespesas(await saude.EventosAsync(fazendaId, cancelamento))
            .Select(d => new GastoDeOutraTela(d, OrigemDoGasto.Saude, $"/fazenda/{fazendaId}/saude"));
        return [.. daManutencao, .. dosCarrosPipa, .. daSaude];
    }

    public async Task<SecaDaFazenda> SecaAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento)
    {
        var pastos = (await areas.ListarDoProdutorAsync(fazendaId, cancelamento)).Where(a => a.Tipo != TipoArea.Represa)
            .OrderBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        var validas = await leituras.ValidasAsync([.. pastos.Select(a => a.Id)], InicioDaSeca, cancelamento);
        return new(await chuva.ChuvaAsync(fazendaId, InicioDaSeca, hoje, cancelamento),
            [.. pastos.Select(a => new AreaDoRelatorio(a.Nome, validas.GetValueOrDefault(a.Id) ?? []))]);
    }
}
