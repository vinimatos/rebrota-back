using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

public enum AnoDeChuva { Bom, Normal, Seco }

/// <summary>
/// Um cenário de chuva: até quando segurar o gado na comida da seca, se a chuva pegar como no inverno
/// <see cref="Exemplo"/> (o ano em que o inverno começou; <see cref="NaoPegou"/>: a época acabou sem a chuva pegar).
/// </summary>
public sealed record CenarioDeChuva(AnoDeChuva Ano, DateOnly Ate, int Exemplo, bool NaoPegou);

/// <summary>
/// Ano bom, normal e seco pela chuva da própria fazenda (invernos completos desde 2018): o dia em que a chuva pegou mais
/// cedo, o do meio e o mais tarde (o inverno em que ela não pegou conta como o fim de abril). Cada data passa para o
/// inverno que vem (ou o de agora, se ainda não pegou). Não usa coeficiente de fora: só as datas medidas aqui.
/// </summary>
public sealed class ServicoCenariosDeChuva(Frases frases)
{
    private FrasesCenariosDeChuva T => frases.CenariosDeChuva;

    /// <summary>Dias desde 1º de outubro do inverno (a posição na época).</summary>
    private static int DiaDaEpoca(DateOnly data, int inverno) => data.DayNumber - new DateOnly(inverno, ServicoInverno.MesInicio, 1).DayNumber;

    /// <summary>
    /// Os três cenários, do ano bom ao seco. Vazio com menos de <see cref="ServicoInverno.AnosMinimosNoResumo"/>
    /// invernos completos ou com a chuva deste inverno já pegando. Cenário cuja data já passou sem a chuva pegar sai da
    /// lista (este ano já é mais seco que ele).
    /// </summary>
    public static IReadOnlyList<CenarioDeChuva> Cenarios(IReadOnlyList<InvernoDoAno> anos, DateOnly hoje)
    {
        var atual = ServicoInverno.AnoDoInverno(hoje);
        var naEpoca = ServicoInverno.NaEpoca(hoje);
        if (naEpoca && anos.FirstOrDefault(a => a.Ano == atual)?.Estado == EstadoInverno.Pegou) return [];
        var completos = anos.Where(a => a.Ano < atual && a.Estado is EstadoInverno.Pegou or EstadoInverno.NaoPegou)
            .Select(a => (a.Ano, NaoPegou: a.Estado == EstadoInverno.NaoPegou,
                Dia: a.Estado == EstadoInverno.Pegou ? DiaDaEpoca(a.Data!.Value, a.Ano) : DiaDaEpoca(new DateOnly(a.Ano + 1, ServicoInverno.MesFim, 30), a.Ano)))
            .OrderBy(a => a.Dia).ThenBy(a => a.Ano).ToList();
        if (completos.Count < ServicoInverno.AnosMinimosNoResumo) return [];

        var inverno = naEpoca ? atual : hoje.Year;
        var inicio = new DateOnly(inverno, ServicoInverno.MesInicio, 1);
        var escolhidos = new[] { (AnoDeChuva.Bom, completos[0]), (AnoDeChuva.Normal, completos[completos.Count / 2]), (AnoDeChuva.Seco, completos[^1]) };
        return [.. escolhidos.Select(e => new CenarioDeChuva(e.Item1, inicio.AddDays(e.Item2.Dia), e.Item2.Ano, e.Item2.NaoPegou))
            .Where(c => c.Ate > hoje)];
    }

    /// <summary>"Ano bom (a chuva pegou em 2 de dezembro, como em 2021)".</summary>
    public string Rotulo(CenarioDeChuva c, DateOnly hoje) => Preencher(c.NaoPegou ? T.RotuloNaoPegou : T.Rotulo,
        ("ano", Nome(c.Ano)), ("data", Datas.PorExtenso(c.Ate, hoje)), ("exemplo", $"{c.Exemplo}/{c.Exemplo + 1}"));

    public string Nome(AnoDeChuva a) => a switch { AnoDeChuva.Bom => T.AnoBom, AnoDeChuva.Normal => T.AnoNormal, _ => T.AnoSeco };

    /// <summary>"Ano seco: a comida deste lote até 30 de abril custa cerca de R$ 12.300."</summary>
    public string Comida(CenarioDeChuva c, decimal reais, DateOnly hoje) => Preencher(T.Comida, ("ano", Nome(c.Ano)),
        ("data", Datas.PorExtenso(c.Ate, hoje)), ("valor", ServicoProjecao.Redondo(reais, 10)));

    /// <summary>A frase de segurar até a chuva do cenário, com o que deixa a mais ou a menos que vender hoje.</summary>
    public string Segurar(CenarioDeChuva c, OpcaoSegurar s, FrasesConfinamento tc, DateOnly hoje)
    {
        var frase = Preencher(T.Segurar, ("rotulo", Rotulo(c, hoje)), ("resultado", ServicoComparador.Diferenca(s.Resultado, tc)));
        return s.AcabaAntes is { } acaba
            ? $"{frase} {Preencher(T.AcabaAntes, ("oque", acaba.OQue), ("data", Datas.PorExtenso(acaba.Quando, hoje)))}"
            : frase;
    }

    /// <summary>
    /// Segurar até a chuva de cada cenário, uma frase por ano. O que acaba antes, quando é o mesmo em todos (a mesma água
    /// na mesma data), sai uma vez só no <c>Aviso</c>, em vez de repetido em cada linha (tela limpa).
    /// </summary>
    public (IReadOnlyList<string> Linhas, string? Aviso) SegurarNosCenarios(
        IReadOnlyList<(CenarioDeChuva Cenario, OpcaoSegurar Segurar)> itens, FrasesConfinamento tc, DateOnly hoje)
    {
        var acaba = itens.Select(i => i.Segurar.AcabaAntes).ToList();
        (string OQue, DateOnly Quando)? comum = acaba.Count > 1 && acaba[0] is { } primeiro && acaba.All(a => a == primeiro) ? primeiro : null;
        var linhas = itens.Select(i => comum is null ? Segurar(i.Cenario, i.Segurar, tc, hoje)
            : Preencher(T.Segurar, ("rotulo", Rotulo(i.Cenario, hoje)), ("resultado", ServicoComparador.Diferenca(i.Segurar.Resultado, tc)))).ToList();
        var aviso = comum is { } c ? Preencher(T.AcabaAntesEmTodos, ("oque", c.OQue), ("data", Datas.PorExtenso(c.Quando, hoje))) : null;
        return (linhas, aviso);
    }

    public string Titulo => T.Titulo;
    public string Intro => T.Intro;
    public string ComidaTitulo => T.ComidaTitulo;
}
