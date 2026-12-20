using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Lê do banco tudo o que a autonomia usa (EntradasAutonomia) e faz a conta num lugar só: a visão geral, a tela da
/// autonomia e o simulador mostram sempre o mesmo número. A engorda do confinamento entra pelo trato (no estoque) e pelo
/// curral (o lote bebe na fonte do curral, com os litros por cabeça do confinamento). A comida guardada que nenhum lote come
/// ainda ganha os dias pela demanda da lotação (<see cref="LotacaoDaFazendaWeb.ParaAComidaGuardadaAsync"/>).
/// </summary>
public sealed class AutonomiaDaFazendaWeb(RepositorioEstoque estoque, EstoqueDaFazenda estoqueDaFazenda, RepositorioVendaEComida campo, RepositorioAreas areas,
    RepositorioAgua agua, RepositorioGado gado, RepositorioManutencao manutencao, ServicoGanho ganho, ServicoEstoque regraEstoque, ServicoRepresa regraAgua,
    ServicoAutonomia regra, RepositorioCurrais currais, EngordasDaFazenda engordas, LotacaoDaFazendaWeb lotacao,
    RepositorioComidaDoLote comidaDoLote)
{
    public async Task<EntradasAutonomia> EntradasAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento)
    {
        var represas = (await areas.ListarDoProdutorAsync(fazendaId, cancelamento)).Where(a => a.Tipo == TipoArea.Represa).ToList();
        var leituras = represas.Count == 0 ? new Dictionary<Guid, IReadOnlyList<LeituraAgua>>()
            : await agua.LeiturasAsync([.. represas.Select(r => r.Id)], cancelamento);
        var lotes = await agua.LotesComFonteAsync(fazendaId, cancelamento);
        var reservasDeAgua = await agua.ReservasAsync(fazendaId, cancelamento);
        var outrasAguas = await agua.OutrasAguasAsync(fazendaId, cancelamento);
        var pesagens = await gado.PesagensDosLotesAsync(lotes.Select(l => l.Lote.Id), cancelamento);
        // Palma e capineira no campo: o que resta da estimativa conta como reserva de hoje (o cortado já está no estoque)
        var reservas = await campo.ReservasAsync(fazendaId, cancelamento);
        var (consumos, saidas) = await estoqueDaFazenda.ConsumosESaidasAsync(fazendaId, hoje, cancelamento);
        var noCurral = await currais.ListarAsync(fazendaId, cancelamento);
        var numeros = (await engordas.LerAsync(fazendaId, cancelamento)).Numeros;
        lotes = [.. lotes.Select(l => ServicoCurral.BebeNoCurral(l.Lote, l.RepresaId, l.EstruturaId, noCurral, numeros))];
        // As outras águas do lote (no curral, ele bebe só na do curral)
        IReadOnlyList<FonteDoLote>? Outras(LoteBebendo l) => l.LitrosCabecaDia is null ? outrasAguas.GetValueOrDefault(l.Id) : null;
        var (demanda, materiaSeca) = await lotacao.ParaAComidaGuardadaAsync(fazendaId, cancelamento);
        return new(fazendaId, hoje,
            [.. await estoqueDaFazenda.ComprasEEntradasAsync(fazendaId, cancelamento), .. ServicoVendaEComida.RestoNoCampo(reservas, hoje)],
            await estoque.ContagensAsync(fazendaId, cancelamento),
            consumos, saidas,
            [.. represas.Select(r => new RepresaParaConta(r.Id, r.Nome, (double?)r.ProfundidadeM, leituras.GetValueOrDefault(r.Id) ?? [], r.Produtor))],
            await manutencao.EstruturasAsync(fazendaId, cancelamento),
            [.. lotes.Select(l => new LoteNaConta(l.Lote with
            {
                GanhoKgDia = ganho.GanhoParaProjetar(pesagens.GetValueOrDefault(l.Lote.Id) ?? [], hoje)?.GanhoPorDia
            }, l.RepresaId, l.EstruturaId, reservasDeAgua.GetValueOrDefault(l.Lote.Id).Represa,
                reservasDeAgua.GetValueOrDefault(l.Lote.Id).Estrutura, Outras(l.Lote)))], reservas,
            DemandaKgSecoDia: demanda, MateriaSeca: materiaSeca,
            // O lote "só pasto" não pede comida; a troca combinada entra na conta dos dias do suplemento
            SoPasto: await comidaDoLote.SoPastoAsync(fazendaId, cancelamento),
            Trocas: await comidaDoLote.TrocasAsync(fazendaId, cancelamento));
    }

    public AutonomiaDaFazenda Calcular(EntradasAutonomia entradas) => regra.Montar(entradas, regraEstoque, regraAgua);

    /// <summary>Se cada fonte de água com gado secar: os lotes afetados e até quando as outras fontes dariam recebendo esses lotes.</summary>
    public IReadOnlyList<SeAFonteSecar> SeSecar(EntradasAutonomia entradas) => regra.SeSecar(entradas, regraEstoque, regraAgua);

    public async Task<AutonomiaDaFazenda> CalcularAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento) =>
        Calcular(await EntradasAsync(fazendaId, hoje, cancelamento));
}
