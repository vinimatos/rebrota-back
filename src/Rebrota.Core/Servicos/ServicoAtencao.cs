using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// "O que merece sua atenção?" e "O que isso significa?", sem banco e sem tela. Junta o que as outras regras
/// já calcularam (situação de cada área, água de cada represa) em pontos de atenção com o que foi visto, onde,
/// quando, por que importa e o que vale conferir. Não cria diagnóstico novo: só aparece o que tem dado por trás,
/// e a origem (satélite, estimativa, informado pelo produtor) vai junto.
/// </summary>
public sealed class ServicoAtencao(Frases frases)
{
    public ServicoAtencao() : this(Frases.Padrao) { }

    private FrasesAtencao Textos => frases.Atencao;

    /// <summary>Contagem do estoque mais velha que isso: o ponto pede uma nova para a conta ficar mais certa.</summary>
    public const int DiasContagemVelha = 15;

    /// <summary>
    /// "Sua ajuda melhora as contas" sem repetir o mesmo pedido item a item: os pedidos de profundidade viram um bloco
    /// só, com os nomes das represas; os outros ficam um por bloco. A ordem é a do primeiro pedido de cada bloco.
    /// </summary>
    public IReadOnlyList<GrupoDeAjuda> AgruparAjudas(IEnumerable<PontoDeAtencao> ajudas)
    {
        var grupos = new List<GrupoDeAjuda>();
        // Cada pedido que não é de profundidade fica no próprio bloco (a chave é a posição dele)
        foreach (var grupo in ajudas.Select((p, i) => (p, i))
                     .GroupBy(x => x.p.Recurso == RecursoAtencao.Contribuicao && x.p.PorQue == Textos.PorQueProfundidade ? -1 : x.i, x => x.p))
        {
            var itens = grupo.ToList();
            grupos.Add(itens.Count == 1
                ? new GrupoDeAjuda(itens[0].OQueVimos, itens[0].PorQue, itens[0].OQueConferir, itens)
                : new GrupoDeAjuda(Preencher(Textos.ProfundidadeVarias, ("represas", ComE(itens.Select(i => i.Onde).ToList()))),
                    itens[0].PorQue, Textos.ConferirProfundidadeVarias, itens));
        }
        return grupos;
    }

    private static string ComE(List<string> nomes) =>
        nomes.Count == 1 ? nomes[0] : string.Join(", ", nomes.Take(nomes.Count - 1)) + " e " + nomes[^1];

    /// <summary>Os pontos de atenção da fazenda, do mais urgente para o menos.</summary>
    /// <param name="estoque">Estoque de ração (só para quem vê o gado): o produto acabando ou acabado vira ponto.</param>
    /// <param name="outros">Pontos já montados por outras regras (saúde, manutenção, autonomia), ordenados junto.</param>
    public IReadOnlyList<PontoDeAtencao> Montar(IReadOnlyList<SituacaoArea> areas, IReadOnlyList<SituacaoRepresa> represas, DateOnly hoje,
        IReadOnlyList<SituacaoEstoque>? estoque = null, IEnumerable<PontoDeAtencao>? outros = null)
    {
        var pontos = new List<PontoDeAtencao>();
        foreach (var a in areas)
        {
            if (a.Selo is Selo.Atencao or Selo.Critico && a.Situacao is { } situacao)
            {
                var porQue = a.Tipo == TipoArea.Caatinga ? Textos.PorQueCaatingaSeca
                    : situacao == Situacao.MuitoAbaixo ? Textos.PorQuePastoMuitoSeco
                    : Textos.PorQuePastoSeco;
                pontos.Add(new(RecursoAtencao.Pasto, a.Gravidade, a.AreaId, a.Nome, a.Selo.Nome(), a.FrasePrincipal, porQue,
                    a.Acao ?? Textos.ConferirPasto, a.DataUltimaFoto, OrigemDado.Satelite,
                    a.Tipo == TipoArea.Caatinga ? null : Textos.MaisCertezaPasto));
            }
            else if (a.Selo == Selo.SemDados && a.DataUltimaFoto is { } data && a.Tipo != TipoArea.Represa)
                pontos.Add(new(RecursoAtencao.Imagem, 1, a.AreaId, a.Nome, Textos.SemImagemRotulo,
                    Preencher(Textos.SemImagem, ("data", Datas.PorExtenso(data, hoje))), Textos.PorQueSemImagem,
                    Textos.ConferirSemImagem, data, OrigemDado.Satelite));
        }

        foreach (var r in represas)
        {
            var ponto = r.Nivel switch
            {
                NivelAgua.Acabando => new PontoDeAtencao(RecursoAtencao.Agua, 4, r.AreaId, r.Nome, r.Selo(), r.FrasePrincipal,
                    Textos.PorQueAguaAcabando, Textos.ConferirAguaAcabando, r.DataFoto, OrigemDado.Estimativa,
                    r.PedirProfundidade ? Textos.MaisCertezaProfundidade : null),
                // Vazia pelo que o produtor informou: não é dúvida da foto
                NivelAgua.Seca when r.PeloProdutor => new PontoDeAtencao(RecursoAtencao.Agua, 3, r.AreaId, r.Nome, r.Selo(), r.FrasePrincipal,
                    Textos.PorQueAguaVaziaInformada, Textos.ConferirAguaVaziaInformada, r.DataFoto, OrigemDado.Produtor),
                NivelAgua.Seca => new PontoDeAtencao(RecursoAtencao.Agua, 3, r.AreaId, r.Nome, r.Selo(), r.FrasePrincipal,
                    Textos.PorQueAguaNaoIdentificada, Textos.ConferirAguaNaoIdentificada, r.DataFoto, OrigemDado.Satelite),
                NivelAgua.Atencao => new PontoDeAtencao(RecursoAtencao.Agua, 3, r.AreaId, r.Nome, r.Selo(), r.FrasePrincipal,
                    Textos.PorQueAguaAtencao, Textos.ConferirAguaAtencao, r.DataFoto, OrigemDado.Estimativa,
                    r.PedirProfundidade ? Textos.MaisCertezaProfundidade : null),
                _ => null,
            };
            if (ponto is not null) pontos.Add(ponto);
            // A profundidade só melhora uma conta que existe: represa sem medição suficiente não pede
            if (r.PedirProfundidade && r.Nivel is not NivelAgua.SemDados)
                pontos.Add(new(RecursoAtencao.Contribuicao, 0, r.AreaId, r.Nome, Textos.ProfundidadeRotulo,
                    Preencher(Textos.Profundidade, ("represa", r.Nome)), Textos.PorQueProfundidade, Textos.ConferirProfundidade,
                    null, OrigemDado.Produtor));
        }

        // Ração acabando (pela conta do estoque): estimativa, por isso "conte o que tem"
        foreach (var s in (estoque ?? []).Where(s => s is { Nivel: NivelEstoque.Acabando or NivelEstoque.Acabou, ConsumoKgDia: > 0 }))
            pontos.Add(new(RecursoAtencao.Estoque, 3, Guid.Empty, s.Produto.NomeNaTela, frases.Estoque.AtencaoRotulo, s.Frase,
                frases.Estoque.AtencaoPorQue, frases.Estoque.AtencaoConferir, s.UltimaContagem, OrigemDado.Estimativa,
                s.UltimaContagem is { } contou
                    ? hoje.DayNumber - contou.DayNumber > DiasContagemVelha ? Preencher(frases.Estoque.MaisCertezaContagem, ("data", Datas.PorExtenso(contou, hoje))) : null
                    : frases.Estoque.MaisCertezaSemContagem));

        // Chegou ao estoque mínimo que o produtor definiu (o que já está acabando tem o ponto de cima, sem repetir)
        foreach (var s in (estoque ?? []).Where(s => s is { AbaixoDoMinimo: true, FraseMinimo: not null }
            && !(s.Nivel is NivelEstoque.Acabando or NivelEstoque.Acabou && s.ConsumoKgDia > 0)))
            pontos.Add(new(RecursoAtencao.Estoque, 2, Guid.Empty, s.Produto.NomeNaTela, frases.Estoque.MinimoRotulo, s.FraseMinimo!,
                frases.Estoque.MinimoPorQue, frases.Estoque.AtencaoConferir, s.UltimaContagem, OrigemDado.Estimativa,
                s.UltimaContagem is null ? frases.Estoque.MaisCertezaSemContagem : null));

        pontos.AddRange(outros ?? []);

        // Mais urgente primeiro; no empate, a água vem antes (sem água o gado não espera)
        return [.. pontos.OrderByDescending(p => p.Gravidade).ThenBy(p => p.Recurso == RecursoAtencao.Agua ? 0 : 1)];
    }

    /// <summary>
    /// "O que isso significa?": a situação em palavras do dia a dia (mais ou menos folha verde que o costume da
    /// época). Na caatinga lembra que perder folha na seca é natural. Nula sem situação (sem foto ou sem anos).
    /// </summary>
    public string? OQueSignifica(SituacaoArea area) =>
        area.Situacao is { } situacao
            ? (area.Tipo == TipoArea.Caatinga ? Textos.Significado.Caatinga : Textos.Significado.Pasto).De(situacao)
            : null;
}
