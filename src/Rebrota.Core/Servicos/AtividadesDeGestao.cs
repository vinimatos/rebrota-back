using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Um protocolo e quando foi cadastrado, para o histórico.</summary>
public sealed record ProtocoloNaLinha(string Nome, DateTimeOffset CriadoEm);

/// <summary>
/// Os lançamentos de gestão (estoque, custos, despesas, protocolos) e as correções e exclusões deles, como
/// atividades do histórico da fazenda, sem banco e sem tela. O lançamento entra no dia dele (o dia da compra, da
/// despesa); o custo fixo e o protocolo, no dia em que foram lançados; a correção e a exclusão, no dia em que
/// aconteceram (<paramref name="dia"/> converte o instante para o dia da fazenda). Excluído continua aparecendo como
/// lançado: o histórico não apaga nada.
/// </summary>
public static class AtividadesDeGestao
{
    public static IReadOnlyList<EventoFazenda> Montar(IReadOnlyList<MovimentoEstoque> movimentos, IReadOnlyList<CustoLancado> custos,
        IReadOnlyList<DespesaLancada> despesas, IReadOnlyList<ProtocoloNaLinha> protocolos, IReadOnlyList<Alteracao> alteracoes,
        Func<DateTimeOffset, DateOnly> dia, DateOnly hoje)
    {
        var eventos = new List<EventoFazenda>();
        EventoFazenda Evento(DateOnly data, TipoAtividade tipo, string registro, string descricao, string? lote = null, string? antes = null, string? depois = null) =>
            new(data, TipoEventoFazenda.Gestao, $"{registro}: {descricao}")
            {
                Atividade = tipo, Registro = lote is null ? registro : null, Lote = lote, Descricao = lote is null ? descricao : $"{registro}: {descricao}",
                Antes = antes, Depois = depois,
            };

        foreach (var m in movimentos)
        {
            var (tipo, texto) = m.Tipo switch
            {
                TipoMovimento.Compra => (TipoAtividade.CompraDeRacao, $"{Numeros.Kg(m.Kg)} por {Numeros.Reais(m.Valor ?? 0)}"),
                TipoMovimento.Saida => (TipoAtividade.SaidaDeRacao, $"{Numeros.Kg(m.Kg)} ({m.Motivo?.Nome().ToLowerInvariant()})"),
                _ => (TipoAtividade.ContagemDeRacao, $"{Numeros.Kg(m.Kg)} contados"),
            };
            eventos.Add(Evento(m.Data, tipo, m.Produto.NomeNaTela, texto));
        }
        foreach (var (c, rastro) in custos)
            eventos.Add(Evento(dia(rastro.CriadoEm), TipoAtividade.CustoLancado, c.NomeNaTela,
                $"{Numeros.Reais(c.Valor)} {(c.TodoMes ? "por mês" : $"em {Datas.MesPorExtenso(c.Mes.Year, c.Mes.Month, hoje.Year)}")}"));
        foreach (var (d, _) in despesas)
            eventos.Add(Evento(d.Data, TipoAtividade.DespesaLancada, d.NomeNaTela, Numeros.Reais(d.Valor), d.LoteNome));
        foreach (var p in protocolos)
            eventos.Add(Evento(dia(p.CriadoEm), TipoAtividade.ProtocoloCadastrado, p.Nome, "protocolo de adaptação"));

        foreach (var a in alteracoes)
        {
            var registro = Datas.Maiuscula(a.Registro.ComArtigo().Split(' ', 2)[1]);
            var resumo = ServicoAlteracoes.Resumo(a.Registro, a.Antes, hoje);
            if (a.Operacao == OperacaoAlteracao.Excluiu)
            {
                eventos.Add(Evento(dia(a.Em), TipoAtividade.LancamentoExcluido, registro, resumo));
                continue;
            }
            var mudancas = ServicoAlteracoes.Mudancas(a, hoje);
            if (mudancas.Count == 0) continue;
            eventos.Add(Evento(dia(a.Em), TipoAtividade.LancamentoCorrigido, $"{registro} ({resumo})",
                a.Operacao == OperacaoAlteracao.Parou ? "parou de repetir" : string.Join(", ", mudancas.Select(m => m.Campo.ToLowerInvariant())),
                antes: string.Join(" · ", mudancas.Select(m => m.Antes)), depois: string.Join(" · ", mudancas.Select(m => m.Depois))));
        }
        return eventos;
    }
}
