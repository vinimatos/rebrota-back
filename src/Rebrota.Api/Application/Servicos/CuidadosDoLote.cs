using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>O que "O que ele come" precisa para abrir e para gravar (porta do <c>CarregarAsync</c> de <c>Gado/Racao</c>).</summary>
/// <param name="Estoque">Os produtos do estoque da fazenda (o que deve ter e o preço da compra mais recente), para escolher e para o preço.</param>
/// <param name="JaEmUso">O que o lote já come (menos o registro em troca ou em correção): não entra de novo.</param>
/// <param name="DoLote">O que o lote come e já comeu (sem os lançados por engano), para conferir as datas.</param>
/// <param name="PesoKg">O peso médio do lote (nulo: sem pesagem), para conferir a dose de ureia.</param>
public sealed record RacaoCarregada(Suplemento? Trocando, Suplemento? Corrigindo, IReadOnlyList<ProdutoRacao> JaEmUso, IReadOnlyList<SituacaoEstoque> Estoque,
    IReadOnlyList<Protocolo> Protocolos, IReadOnlyDictionary<TipoSuplemento, string> Referencias, IReadOnlyList<Suplemento> DoLote, decimal? PesoKg);

/// <summary>Uma água da fazenda que o lote pode beber.</summary>
public sealed record AguaDaFazenda(FonteDoLote Fonte, string Nome, string Tipo);

/// <summary>
/// O que as telas de cuidado do lote dividem entre a leitura e a gravação: o registro em troca ou em correção, os tipos
/// que o lote já come, as compras do estoque e as referências de "O que ele come"; as águas da fazenda; as médias dos
/// animais pesados.
/// </summary>
public sealed class CuidadosDoLote(RepositorioGado gado, ServicoGanho ganho, ServicoPalma palma, EstoqueDaFazenda estoque, RepositorioProtocolo protocolos,
    RepositorioAreas areas, RepositorioManutencao manutencao, RepositorioAnimais animais)
{
    /// <summary>Nulo: o registro a trocar ou a corrigir não está em uso neste lote (404).</summary>
    public async Task<RacaoCarregada?> RacaoAsync(Lote lote, long? trocar, long? corrigir, DateOnly hoje, CancellationToken cancelamento)
    {
        var suplementos = await gado.SuplementosAsync(lote.Id, cancelamento);
        Suplemento? trocando = null, corrigindo = null;
        if (trocar is { } t && (trocando = suplementos.FirstOrDefault(s => s.Id == t && s.EmUso)) is null) return null;
        if (corrigir is { } c && (corrigindo = suplementos.FirstOrDefault(s => s.Id == c && s.EmUso)) is null) return null;
        var peso = (await gado.ResumoAsync(lote.Id, cancelamento))?.PesoKg;
        var referencias = Enum.GetValues<TipoSuplemento>().Select(tipo => (tipo, Texto: ganho.Referencia(tipo, peso)))
            .Where(x => x.Texto is not null).ToDictionary(x => x.tipo, x => x.Texto!);
        // Palma: a referência pública da espécie do lote e o lembrete de que ela não pode ser a única comida
        referencias[TipoSuplemento.Palma] = string.Join(" ", [.. palma.Sugestoes([lote.Categoria.Especie()]).Select(s => s.Texto), palma.SoPalma]);
        var jaEmUso = suplementos.Where(s => s.EmUso && s.Id != trocando?.Id && s.Id != corrigindo?.Id).Select(s => new ProdutoRacao(s.Tipo, s.Nome)).ToList();
        return new(trocando, corrigindo, jaEmUso, await estoque.SituacaoAsync(lote.FazendaId, hoje, cancelamento),
            await protocolos.ListarAsync(lote.FazendaId, cancelamento), referencias, suplementos, peso);
    }

    /// <summary>O preço por kg da compra mais recente do produto no estoque (nulo: não está no estoque ou não tem compra com valor).</summary>
    public static decimal? PrecoDoEstoque(IReadOnlyList<SituacaoEstoque> estoque, ProdutoRacao produto) =>
        estoque.FirstOrDefault(s => s.Produto.Chave == produto.Chave)?.PrecoKg;

    /// <summary>
    /// As águas da fazenda: as represas do produtor (a aguada achada fora da cerca não aparece) e as fontes da manutenção.
    /// </summary>
    public async Task<IReadOnlyList<AguaDaFazenda>> AguasAsync(Guid fazendaId, CancellationToken cancelamento)
    {
        var represas = (await areas.ListarDoProdutorAsync(fazendaId, cancelamento)).Where(a => a.Tipo == TipoArea.Represa);
        var fontes = (await manutencao.EstruturasAsync(fazendaId, cancelamento)).Where(e => e.Tipo.FonteDeAgua());
        return [
            .. represas.Select(a => new AguaDaFazenda(new FonteDoLote(a.Id, null), a.Nome, "Represa")),
            .. fontes.Select(e => new AguaDaFazenda(new FonteDoLote(null, e.Id), e.Nome, e.Tipo.Nome())),
        ];
    }

    /// <summary>
    /// Os dias dos últimos 30 com animais pesados (balança ou fita), mais novo primeiro, que ainda não têm pesagem do lote
    /// (o dia que já tem não oferece de novo: um segundo toque gravaria outra).
    /// </summary>
    public async Task<IReadOnlyList<(DateOnly Dia, decimal Peso, int Animais)>> MediasAsync(Guid loteId, DateOnly hoje, CancellationToken cancelamento)
    {
        var pesagens = await animais.PesagensDoLoteAsync(loteId, cancelamento);
        var diasDoLote = (await gado.PesagensAsync(loteId, cancelamento)).Select(p => p.Data).ToHashSet();
        return [.. ServicoAnimais.Validas(pesagens).Where(p => p.Data >= hoje.AddDays(-30) && !diasDoLote.Contains(p.Data)).Select(p => p.Data).Distinct()
            .Select(d => (Dia: d, Media: ServicoAnimais.MediaDoDia(pesagens, d))).Where(x => x.Media is not null)
            .Select(x => (x.Dia, x.Media!.Value.PesoMedio, x.Media.Value.Animais))];
    }
}
