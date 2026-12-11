using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

using Rebrota.Api.Infrastructure;

namespace Rebrota.Api.Application.Servicos;

/// <summary>A reprodução da fazenda pronta para a tela: as estações, os exames, a situação de agora e os números da conta.</summary>
/// <param name="CustoMesCabeca">O custo da fazenda por cabeça por mês, dos custos fixos (nulo: nada lançado).</param>
/// <param name="Arroba">A arroba do boi gordo de hoje na praça mais perto (nula: sem cotação).</param>
public sealed record ReproducaoNaTela(IReadOnlyList<EstacaoMonta> Estacoes, IReadOnlyList<DiagnosticoPrenhez> Exames, ReproducaoDaFazenda Situacao,
    decimal? CustoMesCabeca, decimal? Arroba, ParametrosPasto? Parametros = null)
{
    /// <summary>Os parâmetros do pasto em uso (sem eles, os padrões do catálogo).</summary>
    public ParametrosPasto Numeros => Parametros ?? ParametrosPasto.Padrao;

    /// <summary>Os exames que valem na estação de agora (o último de cada lote).</summary>
    public IEnumerable<DiagnosticoPrenhez> ExamesDaEstacao => Situacao.Lotes.Where(l => l.Diagnostico is not null).Select(l => l.Diagnostico!);
    public bool TemMatrizes => Situacao.Lotes.Any(l => l.Lote.Quantidade > 0);
}

/// <summary>
/// Junta o que a reprodução pede (as estações, os exames, os lotes de vacas e novilhas, o custo por cabeça e a arroba de
/// hoje) e chama a regra (<see cref="ServicoReproducao"/>). Serve à tela da reprodução e ao Início.
/// </summary>
public sealed class ReproducaoDaFazendaWeb(RepositorioReproducao repositorio, ContasDosLotes contas, PracasDaFazenda pracas, Relogio relogio,
    RepositorioParametrosPasto parametros)
{
    /// <param name="comDinheiro">Falso para o vaqueiro: não busca o custo nem a arroba.</param>
    public async Task<ReproducaoNaTela> CarregarAsync(Core.Dominio.Fazenda fazenda, bool comDinheiro, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var estacoes = await repositorio.EstacoesAsync(fazenda.Id, cancelamento);
        var exames = await repositorio.ExamesAsync(fazenda.Id, cancelamento);
        var lotes = await repositorio.LotesAsync(fazenda.Id, cancelamento);
        // A gestação do gado vem dos parâmetros do pasto (nunca mudada: os 288 dias da Embrapa)
        var numeros = await parametros.ParametrosAsync(cancelamento);
        var situacao = ServicoReproducao.Montar(estacoes, exames, lotes, hoje, numeros.Gestacao(Especie.Bovino));
        decimal? custo = null, arroba = null;
        if (comDinheiro && lotes.Count > 0)
        {
            custo = await contas.CustoPorCabecaAsync(fazenda.Id, null, null, cancelamento);
            arroba = (await pracas.CarregarAsync(fazenda, CategoriaCotacao.BoiGordo, cancelamento))?.Sugerida?.Preco;
        }
        return new(estacoes, exames, situacao, custo, arroba, numeros);
    }
}
