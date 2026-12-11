using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Se a comida ou a água chega ao fim da seca: <see cref="Chega"/> pela data mais cedo da faixa (gado ganhando peso),
/// <see cref="NoLimite"/> quando o fim da seca cai dentro da faixa, <see cref="NaoChega"/> quando acaba antes até pela data
/// mais tarde, e <see cref="SemDado"/> quando falta lançar o que a conta precisa.
/// </summary>
public enum Chegada { Chega, NoLimite, NaoChega, SemDado }

/// <summary>Uma duração de seca: os dias, o nome curto ("1 ano") e com o que ela se parece ("como a seca de 2012").</summary>
public sealed record DuracaoDeSeca(int Dias, string Rotulo, string Lembra, string LembraCurto = "");

/// <summary>Uma seca de tantos dias a partir de hoje: até quando vai e se a comida e a água chegam.</summary>
public sealed record TesteDeSeca(DuracaoDeSeca Duracao, DateOnly Ate, Chegada Comida, Chegada Agua);

/// <summary>
/// Seca longa, sem banco e sem tela. No semiárido já houve seca de um ano e mais (2012 a 2017, 1979 a 1983): a Autonomia
/// diz até quando a comida guardada e a água dão; aqui a mesma conta é posta contra secas de 3 meses a 2 anos, para o
/// produtor ver até onde a fazenda aguenta. A conta vai até <see cref="ServicoRepresa.DiasMaximos"/> dias.
/// </summary>
public sealed class ServicoSecaLonga(Frases frases)
{
    /// <summary>As secas da tabela da Autonomia: de uma estiagem comum a dois anos.</summary>
    public static readonly int[] DoTeste = [90, 180, 365, 730];

    /// <summary>A seca do cartão da Visão geral: um ano, como a de 2012.</summary>
    public const int DiasDoCartao = 365;

    private FrasesSecaLonga Textos => frases.SecaLonga;

    /// <summary>As durações que o simulador oferece, da mais curta à mais longa.</summary>
    public IReadOnlyList<DuracaoDeSeca> Duracoes => [.. Textos.Duracoes.Select(d => new DuracaoDeSeca(d.Dias, d.Rotulo, d.Lembra, string.IsNullOrEmpty(d.LembraCurto) ? d.Lembra : d.LembraCurto)).OrderBy(d => d.Dias)];

    /// <summary>A duração com esses dias (ou uma sem nome, em dias, quando não é uma das conhecidas).</summary>
    public DuracaoDeSeca Duracao(int dias) => Duracoes.FirstOrDefault(d => d.Dias == dias) ?? new(dias, $"{dias} dias", "");

    public static Chegada Chega(FonteDaFazenda? f, DateOnly fimDaSeca)
    {
        if (f is null || f.SemDado is not null) return Chegada.SemDado;
        if (f.NaoAcaba || f.De is not { } de || de >= fimDaSeca) return Chegada.Chega;
        return (f.Ate ?? de) >= fimDaSeca ? Chegada.NoLimite : Chegada.NaoChega;
    }

    /// <summary>A fazenda contra cada seca do teste. Vazio quando nem a comida nem a água têm conta.</summary>
    public IReadOnlyList<TesteDeSeca> Testar(AutonomiaDaFazenda a, DateOnly hoje)
    {
        if (Chega(a.Comida, hoje) == Chegada.SemDado && Chega(a.Agua, hoje) == Chegada.SemDado) return [];
        return [.. DoTeste.Select(dias => Testar(a, hoje, dias))];
    }

    public TesteDeSeca Testar(AutonomiaDaFazenda a, DateOnly hoje, int dias)
    {
        var fim = hoje.AddDays(dias);
        return new(Duracao(dias), fim, Chega(a.Comida, fim), Chega(a.Agua, fim));
    }

    /// <summary>"Numa seca de 1 ano, como a seca de 2012: comida não chega; água chega."</summary>
    public string Resumo(TesteDeSeca t) => Preencher(Textos.Resumo, ("duracao", t.Duracao.Rotulo), ("lembra", t.Duracao.Lembra),
        ("comida", Texto(t.Comida)), ("agua", Texto(t.Agua)));

    /// <summary>O resumo do cartão da Visão geral (seca de um ano), ou nulo quando nem a comida nem a água têm conta.</summary>
    public string? ResumoDoCartao(AutonomiaDaFazenda a, DateOnly hoje) =>
        Testar(a, hoje) is { Count: > 0 } ? Resumo(Testar(a, hoje, DiasDoCartao)) : null;

    public string Texto(Chegada c) => c switch
    {
        Chegada.Chega => Textos.Chega,
        Chegada.NoLimite => Textos.NoLimite,
        Chegada.NaoChega => Textos.NaoChega,
        _ => Textos.SemDado,
    };

    public string Titulo => Textos.Titulo;
    public string Explicacao => Textos.Explicacao;
    public string HistoriaTitulo => Textos.HistoriaTitulo;
    public IReadOnlyList<string> Historia => Textos.Historia;
    public string HistoriaNota => Textos.HistoriaNota;
}
