using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

using Rebrota.Api.Infrastructure;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// O preço da arroba nas praças, para a venda e o simulador: a categoria pedida (sem cotação dela, a do boi gordo, e a
/// tela diz isso), da praça mais perto da fazenda para a mais longe, com a validade da cotação da fazenda.
/// </summary>
public sealed class PracasDaFazenda(RepositorioCotacoes cotacoes, RepositorioParametros parametros, Relogio relogio)
{
    /// <summary>Nulo sem categoria: o lote não se vende pela arroba do boi (bezerro, cabras, ovelhas).</summary>
    public async Task<PrecosNasPracas?> CarregarAsync(Core.Dominio.Fazenda fazenda, CategoriaCotacao? categoria, CancellationToken cancelamento)
    {
        if (categoria is not { } pedida) return null;
        var hoje = relogio.Hoje;
        var precos = await cotacoes.PrecosNasPracasAsync(fazenda.Id, pedida, hoje, cancelamento);
        var usada = pedida;
        if (precos.Count == 0 && pedida != CategoriaCotacao.BoiGordo)
        {
            usada = CategoriaCotacao.BoiGordo;
            precos = await cotacoes.PrecosNasPracasAsync(fazenda.Id, usada, hoje, cancelamento);
        }
        var validade = (int)(await parametros.ParametrosAsync(fazenda.Id, cancelamento)).CotacaoValidadeDias;
        var resultado = ServicoCotacao.PracasPerto(usada, precos, fazenda.Municipio, fazenda.Uf, hoje, validade);
        return usada == pedida ? resultado : resultado with { SemPrecoDe = pedida };
    }

    /// <summary>
    /// As praças da venda de um lote: as da categoria em que ele se vende (<see cref="ServicoCotacao.CategoriaParaVenda"/>)
    /// e, para bezerros, que ainda não têm cotação, as do boi gordo só para comparar, sem a sugerida no campo
    /// (<see cref="PrecosNasPracas.ReferenciaParaBezerro"/>). Nulo para cabras e ovelhas.
    /// </summary>
    public async Task<PrecosNasPracas?> ParaVendaAsync(Core.Dominio.Fazenda fazenda, CategoriaLote categoria, CancellationToken cancelamento)
    {
        if (categoria != CategoriaLote.Bezerro) return await CarregarAsync(fazenda, ServicoCotacao.CategoriaParaVenda(categoria), cancelamento);
        var doBoi = await CarregarAsync(fazenda, CategoriaCotacao.BoiGordo, cancelamento);
        return doBoi is null ? null : doBoi with { Sugerida = null, ReferenciaParaBezerro = true };
    }
}

/// <summary>
/// O que a partial _PracasArroba mostra: as praças, o campo que o "Usar" preenche e, no simulador, compacta (só a mais
/// perto à vista, as outras em "ver outras praças").
/// </summary>
public sealed record PracasNaTela(PrecosNasPracas Precos, string CampoId, DateOnly Hoje, bool Compacta = false);
