using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Primeiros passos da fazenda, sem banco e sem tela: recebe o retrato do que já foi lançado e devolve cada passo com a
/// situação (feito, falta, não uso, depois de outro, deixado para depois), na ordem em que vale fazer. Nada se marca à
/// mão, menos a confirmação dos pastos, o "não uso isso" e o "fazer depois": o passo fica feito quando o dado aparece.
/// </summary>
public sealed class ServicoPrimeirosPassos(Frases frases)
{
    /// <summary>Quantos nomes o detalhe mostra ("Falta: A, B e C e mais 2.").</summary>
    public const int NomesNoDetalhe = 3;

    private FrasesPrimeirosPassos Textos => frases.PrimeirosPassos;

    /// <param name="comEquipe">Mostra o passo da equipe (só o dono e o suporte cuidam dela).</param>
    /// <param name="comDinheiro">Mostra o passo dos custos (o vaqueiro não abre as telas de dinheiro).</param>
    public GuiaPrimeirosPassos Montar(RetratoDaFazenda r, bool comEquipe = true, bool comDinheiro = true)
    {
        var semLote = r.Lotes.Count == 0;
        var passos = new List<PassoDaFazenda>
        {
            Pastos(r),
            Passo(PassoInicial.Rebanho, EtapaPasso.Essencial, r, feito: !semLote, podeNaoUsar: false),
            PorLote(PassoInicial.Pesagem, r, r.LotesSemPeso, podeNaoUsar: false),
            PorLote(PassoInicial.AguaDoLote, r, r.LotesSemAgua, podeNaoUsar: false),
            AguaGuardada(r),
            PorLote(PassoInicial.Comida, r, r.LotesSemComida, podeNaoUsar: true),
            Passo(PassoInicial.ContagemEstoque, EtapaPasso.Essencial, r, feito: r.Contagens > 0),
            Passo(PassoInicial.EstoqueMinimo, EtapaPasso.Essencial, r, feito: r.Minimos > 0,
                depois: r.ProdutosNoEstoque == 0 ? PassoInicial.ContagemEstoque : null),
        };
        // Lote de leite: o leite do dia, logo depois da pesagem
        if (r.LotesDeLeite.Count > 0)
            passos.Insert(passos.FindIndex(p => p.Tipo == PassoInicial.Pesagem) + 1, Passo(PassoInicial.Leite, EtapaPasso.Essencial, r,
                feito: r.LotesDeLeiteSemLeite.Count == 0, pendentes: r.LotesDeLeiteSemLeite, podeNaoUsar: false));
        if (comDinheiro) passos.Add(Passo(PassoInicial.CustosFixos, EtapaPasso.Recomendado, r, feito: r.CustosFixos > 0));
        passos.Add(Passo(PassoInicial.Estruturas, EtapaPasso.Recomendado, r, feito: r.Estruturas > 0));
        passos.Add(Passo(PassoInicial.ComidaNoCampo, EtapaPasso.Recomendado, r, feito: r.ReservasNoCampo > 0));
        passos.Add(Passo(PassoInicial.Saude, EtapaPasso.Recomendado, r, feito: r.EventosSaude > 0, depois: semLote ? PassoInicial.Rebanho : null));
        passos.Add(Passo(PassoInicial.NotaDoCorpo, EtapaPasso.Recomendado, r, feito: r.NotasDoCorpo > 0, depois: semLote ? PassoInicial.Rebanho : null));
        passos.Add(Passo(PassoInicial.Pluviometro, EtapaPasso.Recomendado, r, feito: r.DiasDePluviometro > 0));
        if (comEquipe) passos.Add(Passo(PassoInicial.Equipe, EtapaPasso.Recomendado, r, feito: r.Equipe > 0));

        var essenciais = passos.Where(p => p.Etapa == EtapaPasso.Essencial).ToList();
        var prontos = essenciais.Count(p => p.Pronto);
        // O deixado para depois só volta a ser o próximo quando não sobra outro: nenhum passo trava o cartão
        var proximo = passos.FirstOrDefault(p => p.Etapa == EtapaPasso.Essencial && p.Situacao == SituacaoPasso.Falta)
            ?? passos.FirstOrDefault(p => p.Situacao == SituacaoPasso.Falta)
            ?? passos.FirstOrDefault(p => p.Etapa == EtapaPasso.Essencial && p.Situacao == SituacaoPasso.Adiado)
            ?? passos.FirstOrDefault(p => p.Situacao == SituacaoPasso.Adiado);
        var preparo = !r.TemDesenho ? PreparoFazenda.SemDesenho : !r.TemFoto ? PreparoFazenda.SemFoto : PreparoFazenda.Pronta;
        return new(preparo,
            preparo switch { PreparoFazenda.SemDesenho => Textos.SemDesenho, PreparoFazenda.SemFoto => Textos.SemFoto, _ => null },
            passos, proximo, prontos, essenciais.Count,
            Preencher(Textos.Progresso, ("feitos", prontos), ("total", essenciais.Count)));
    }

    /// <summary>"Falta: Garrotes, Vacas e Novilhas e mais 2." (nulo sem nada faltando).</summary>
    public string? Faltando(IReadOnlyList<ItemPendente> itens)
    {
        if (itens.Count == 0) return null;
        var nomes = itens.Take(NomesNoDetalhe).Select(i => i.Nome).ToList();
        var lista = nomes.Count == 1 ? nomes[0] : $"{string.Join(", ", nomes[..^1])} e {nomes[^1]}";
        var resto = itens.Count - nomes.Count;
        return Preencher(resto > 0 ? Textos.FaltaEMais : Textos.Falta, ("nomes", lista), ("mais", resto));
    }

    private PassoDaFazenda PorLote(PassoInicial tipo, RetratoDaFazenda r, IReadOnlyList<ItemPendente> semIsso, bool podeNaoUsar) =>
        r.Lotes.Count == 0
            ? Passo(tipo, EtapaPasso.Essencial, r, feito: false, depois: PassoInicial.Rebanho, podeNaoUsar: podeNaoUsar)
            : Passo(tipo, EtapaPasso.Essencial, r, feito: semIsso.Count == 0, pendentes: semIsso, podeNaoUsar: podeNaoUsar);

    /// <summary>Os pastos só se conferem depois que o administrador desenha a fazenda.</summary>
    private PassoDaFazenda Pastos(RetratoDaFazenda r)
    {
        var passo = Passo(PassoInicial.Pastos, EtapaPasso.Essencial, r, feito: r.TemDesenho && (r.PastosConfirmados || r.PastosMexidos), podeNaoUsar: false);
        return r.TemDesenho ? passo : passo with { Situacao = SituacaoPasso.Depois, Detalhe = Textos.SemDesenho };
    }

    /// <summary>Represas (profundidade) e cisternas ou caixas (quanto cabe). Sem nenhuma, pede para cadastrar a fonte.</summary>
    private PassoDaFazenda AguaGuardada(RetratoDaFazenda r)
    {
        if (r.Represas + r.Reservatorios == 0)
            return Passo(PassoInicial.AguaGuardada, EtapaPasso.Essencial, r, feito: false, detalhe: Textos.SemFonteDeAgua);
        IReadOnlyList<ItemPendente> faltando = [.. r.RepresasSemProfundidade, .. r.ReservatoriosSemCapacidade];
        return Passo(PassoInicial.AguaGuardada, EtapaPasso.Essencial, r, feito: faltando.Count == 0, pendentes: faltando);
    }

    private PassoDaFazenda Passo(PassoInicial tipo, EtapaPasso etapa, RetratoDaFazenda r, bool feito, PassoInicial? depois = null,
        IReadOnlyList<ItemPendente>? pendentes = null, bool podeNaoUsar = true, string? detalhe = null)
    {
        var t = Textos.DoPasso(tipo);
        var situacao = feito ? SituacaoPasso.Feito
            : podeNaoUsar && r.NaoUsa.Contains(tipo) ? SituacaoPasso.NaoUso
            : depois is not null ? SituacaoPasso.Depois
            : r.Adiados.Contains(tipo) ? SituacaoPasso.Adiado
            : SituacaoPasso.Falta;
        pendentes = situacao is SituacaoPasso.Falta or SituacaoPasso.Adiado ? pendentes ?? [] : [];
        var texto = situacao switch
        {
            SituacaoPasso.Depois => Preencher(Textos.FacaAntes, ("passo", Textos.DoPasso(depois!.Value).Titulo)),
            SituacaoPasso.Falta or SituacaoPasso.Adiado => detalhe ?? Faltando(pendentes),
            _ => null,
        };
        return new(tipo, etapa, situacao, t.Titulo, t.OQueFazer, t.PorQue, t.Botao, texto, pendentes, podeNaoUsar,
            situacao == SituacaoPasso.Depois ? depois : null);
    }
}
