using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

using Rebrota.Api.Infrastructure;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Os avisos do mercado de uma fazenda (<see cref="ServicoAvisosDoMercado"/>), só para quem pediu: junta as contas dos
/// lotes pela arroba de hoje (as mesmas da tela, <see cref="ContasDosLotes"/>), o preço guardado de cada lote e o boi
/// magro, grava um aviso para cada pessoa no sino e depois os preços novos. A chave do aviso (por pessoa e dia, ou mês no
/// boi magro) impede repetir quando a rodada roda de novo.
/// </summary>
public sealed class AvisosDoMercado(RepositorioAvisosDoMercado avisos, RepositorioNotificacoes notificacoes, ContasDosLotes contas,
    PracasDaFazenda pracas, RepositorioCotacoes cotacoes, RepositorioParametros parametros, Frases frases, Relogio relogio)
{
    public async Task NotificarAsync(Fazenda fazenda, CancellationToken cancelamento)
    {
        var pessoas = await avisos.DestinatariosAsync(fazenda.Id, cancelamento);
        if (pessoas.Count == 0) return;
        var hoje = relogio.Hoje;
        var numeros = await parametros.ParametrosAsync(fazenda.Id, cancelamento);
        var t = frases.Mercado.Avisos;

        var lotes = (await contas.DaFazendaAsync(fazenda, cancelamento))
            .Where(c => c.Resultado is not null)
            .Select(c => new LoteParaAviso(c.Lote.Id, c.Lote.Nome, c.Resultado!));
        var rodada = ServicoAvisosDoMercado.Lotes(lotes, await avisos.BasesAsync(fazenda.Id, cancelamento), hoje, numeros);
        var dosLotes = ServicoAvisosDoMercado.TextoDosLotes(rodada.Avisos, fazenda.Id, t);
        var daTroca = await TrocaAsync(fazenda, hoje, (int)numeros.CotacaoValidadeDias, cancelamento) is { } troca
            ? ServicoAvisosDoMercado.TextoDaTroca(troca, fazenda.Id, t) : null;

        var novas = new List<NovaNotificacao>();
        foreach (var pessoa in pessoas)
        {
            if (dosLotes is not null)
                novas.Add(new(TipoNotificacao.Mercado, rodada.Avisos.Count == 1
                        ? ServicoAvisosDoMercado.ChaveDoLote(pessoa, rodada.Avisos[0].LoteId, hoje)
                        : ServicoAvisosDoMercado.ChaveDosLotes(pessoa, hoje),
                    hoje, dosLotes.Titulo, dosLotes.Texto, dosLotes.Link, pessoa));
            if (daTroca is not null)
                novas.Add(new(TipoNotificacao.Mercado, ServicoAvisosDoMercado.ChaveDaTroca(pessoa, hoje), hoje, daTroca.Titulo, daTroca.Texto,
                    daTroca.Link, pessoa));
        }
        // O aviso primeiro: se falhar, o preço guardado continua o de antes e a próxima rodada avisa
        await notificacoes.GravarAsync(fazenda.Id, novas, cancelamento);
        await avisos.GravarRodadaAsync(fazenda.Id, rodada, hoje, cancelamento);
    }

    /// <summary>O boi magro mais em conta que a média dos meses (nulo: não está, ou falta preço), como na tela do mercado.</summary>
    private async Task<AvisoDaTroca?> TrocaAsync(Fazenda fazenda, DateOnly hoje, int validade, CancellationToken cancelamento)
    {
        var (praca, _) = ServicoMercado.PracasDaRegiao(await pracas.CarregarAsync(fazenda, CategoriaCotacao.BoiGordo, cancelamento), fazenda.Uf);
        var magros = await cotacoes.ParaContasAsync(fazenda.Id, CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca, cancelamento);
        if (praca is null || ServicoMercado.Troca(magros, praca, fazenda.Uf, hoje, validade) is not { Magro.PesoReferenciaKg: { } peso } troca)
            return null;
        var desde = ServicoMercado.InicioDoHistorico(hoje);
        var gordo = ServicoMercado.Historico(await cotacoes.HistoricoDaPracaAsync(praca.Cotacao.Uf, praca.Cotacao.PracaChave, CategoriaCotacao.BoiGordo,
            desde, hoje, cancelamento), hoje);
        var magroPorMes = await cotacoes.MagroPorMesAsync(fazenda.Uf.Trim().ToUpperInvariant(), peso, desde, hoje, cancelamento);
        return ServicoAvisosDoMercado.Troca(troca, magroPorMes, gordo, hoje);
    }
}
