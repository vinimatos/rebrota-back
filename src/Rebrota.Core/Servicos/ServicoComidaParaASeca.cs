using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Até quando a conta da seca vai: o fim do mês em que a chuva mais vezes pegou nos invernos medidos
/// (<see cref="Mes"/>), desde o inverno <see cref="DesdeAno"/>.
/// </summary>
public sealed record AlvoDaSeca(DateOnly Data, int Mes, int DesdeAno);

/// <summary>Uma linha do cartão: a frase e a tela que abre (nulo: só texto).</summary>
public sealed record LinhaDaSeca(string Texto, string? Link = null);

/// <summary>Como está uma parte da conta: pronta, falta o produtor informar (dado pendente) ou pede atenção (risco).</summary>
public enum EstadoDaParte { Ok, Pendente, Atencao }

/// <summary>Uma parte da conta no "O capim, a comida guardada e a água", com o estado e a tela onde se resolve.</summary>
public sealed record ParteDaSeca(string Nome, EstadoDaParte Estado, string Texto, string Link);

/// <summary>
/// A água no cartão: a data mais cedo em destaque (<paramref name="Principal"/>), o risco quando ela vem antes da data da
/// conta (<paramref name="Aviso"/>: a frase dele, quando há data) e, como detalhe, a faixa inteira e a fonte que a conta
/// segue (vazio: só a frase).
/// </summary>
public sealed record AguaDaSeca(string Principal, bool Risco, string? Aviso, IReadOnlyList<string> Detalhe, string Link);

/// <summary>
/// O cartão "Comida para a seca" do Início: a resposta principal (quantos animais a comida aguenta até a chuva costumar
/// pegar, ou até quando a comida guardada dá; sem dado, o que falta), o selo (<see cref="Pendente"/>: falta dado, não é
/// risco), a ação para lançar o que falta, as partes da conta, as linhas à vista, a água e o resto no "Ver mais" (de onde
/// vem a data, o que acaba primeiro, a chance de faltar e a seca de um ano).
/// </summary>
public sealed record CartaoComidaParaASeca(string Frase, string Link, Selo Selo, string SeloTexto, IReadOnlyList<LinhaDaSeca> AVista,
    IReadOnlyList<string> Mais, TesteDeSeca? SecaDeUmAno)
{
    /// <summary>A conta não saiu por falta de dado: o selo é de pendência, não de alerta.</summary>
    public bool Pendente => Selo == Selo.SemDados;
    /// <summary>O botão principal quando falta lançar a comida guardada (nulo: não falta).</summary>
    public LinhaDaSeca? Acao { get; init; }
    public IReadOnlyList<ParteDaSeca> Partes { get; init; } = [];
    public AguaDaSeca? Agua { get; init; }
    /// <summary>De onde vem a data da conta (explicação do método, no "Ver mais").</summary>
    public LinhaDaSeca? PorQueEssaData { get; init; }
}

/// <summary>
/// Junta no Início o que já está em quatro telas: "Quanto gado a comida aguenta" (lotação), "Até quando a fazenda
/// aguenta" (autonomia), a chance de faltar e a seca longa. Não calcula nada novo de gado: escolhe a data da conta pela
/// chuva da própria fazenda e repete as frases de cada tela, com o link dela.
/// </summary>
public sealed class ServicoComidaParaASeca(Frases frases)
{
    /// <summary>Com menos dias que isso até o fim do mês em que a chuva costuma pegar, a conta vai até o fim do mês seguinte.</summary>
    public const int FolgaMinima = 15;

    private FrasesComidaParaASeca T => frases.ComidaParaASeca;

    /// <summary>
    /// O fim do mês em que a chuva mais vezes pegou (<see cref="ServicoInverno.MesMaisComum"/>) no próximo inverno, ou no
    /// de agora se ele ainda não passou. Nulo quando a chuva deste inverno já pegou ou sem invernos medidos que bastem
    /// (aí a tela não inventa data). Faltando menos de <see cref="FolgaMinima"/> dias e a chuva sem pegar, vai para o
    /// fim do mês seguinte (a chuva atrasou), no máximo até o fim de abril, quando a época acaba.
    /// </summary>
    public static AlvoDaSeca? Alvo(IReadOnlyList<InvernoDoAno> anos, DateOnly hoje)
    {
        if (ServicoInverno.MesMaisComum(anos, hoje) is not { } mes) return null;
        var desde = anos.Where(a => a.Ano < ServicoInverno.AnoDoInverno(hoje) && a.Estado is EstadoInverno.Pegou or EstadoInverno.NaoPegou)
            .Min(a => a.Ano);
        var naEpoca = ServicoInverno.NaEpoca(hoje);
        if (naEpoca && anos.FirstOrDefault(a => a.Ano == ServicoInverno.AnoDoInverno(hoje))?.Estado == EstadoInverno.Pegou) return null;

        // O inverno que vem: o de agora, na época; senão, o que começa em outubro
        var inverno = naEpoca ? ServicoInverno.AnoDoInverno(hoje) : hoje.Year;
        var data = FimDoMes(mes >= ServicoInverno.MesInicio ? inverno : inverno + 1, mes);
        var fimDaEpoca = FimDoMes(inverno + 1, ServicoInverno.MesFim);
        while (data.DayNumber - hoje.DayNumber < FolgaMinima && data < fimDaEpoca)
            data = FimDoMes(data.AddMonths(1).Year, data.AddMonths(1).Month);
        if (data.DayNumber - hoje.DayNumber < FolgaMinima) return null;
        return new(data, mes, desde);
    }

    private static DateOnly FimDoMes(int ano, int mes) => new(ano, mes, DateTime.DaysInMonth(ano, mes));

    /// <summary>O pior dos dois selos (Crítico pesa mais que Atenção, que pesa mais que Bom).</summary>
    private static Selo Pior(Selo a, Selo b) => Peso(a) >= Peso(b) ? a : b;

    private static int Peso(Selo s) => s switch { Selo.Critico => 3, Selo.Atencao => 2, Selo.Bom or Selo.Normal => 1, _ => 0 };

    private static Selo SeloDa(Chegada c) => c switch
    {
        Chegada.NaoChega => Selo.Critico,
        Chegada.NoLimite => Selo.Atencao,
        Chegada.Chega => Selo.Bom,
        _ => Selo.SemDados,
    };

    /// <summary>Selo sem data-alvo: pelos dias até a primeira fonte acabar (como os pontos de atenção da autonomia).</summary>
    private static Selo SeloSemAlvo(AutonomiaDaFazenda a, DateOnly hoje)
    {
        var fontes = new[] { a.Comida, a.Agua }.Where(f => f is { ComConta: true }).ToList();
        if (fontes.Count == 0) return Selo.SemDados;
        if (fontes.All(f => f!.NaoAcaba || f.De is null)) return Selo.Bom;
        var dias = fontes.Where(f => !f!.NaoAcaba && f.De is not null).Min(f => f!.De!.Value.DayNumber - hoje.DayNumber);
        return dias < ServicoAutonomia.DiasUrgente ? Selo.Critico : dias < ServicoAutonomia.DiasAtencao ? Selo.Atencao : Selo.Bom;
    }

    private string TextoDoSelo(Selo s) => s switch
    {
        Selo.Critico => T.SeloFalta,
        Selo.Atencao => T.SeloLimite,
        Selo.Bom or Selo.Normal => T.SeloDa,
        _ => T.SeloSemConta,
    };

    /// <summary>
    /// A conta da lotação não pôde ser feita: há gado na conta, mas nenhum pasto com o capim medido e nenhuma comida
    /// guardada. Aí o "0 a 0" seria dado faltando, não conta (pasto medido com zero de capim é conta de verdade).
    /// </summary>
    public static bool SemComidaInformada(AjusteDeLotacao lotacao) =>
        lotacao.DemandaKgDia > 0 && lotacao.PastosMedidos.Count == 0 && lotacao.Reservas.Count == 0;

    /// <summary>
    /// Monta o cartão. <paramref name="lotacao"/> é a conta da lotação até <paramref name="alvo"/> (nula sem alvo) e
    /// <paramref name="resposta"/> a frase dela na tela; as frases da autonomia vêm de <see cref="ServicoAutonomia.FrasesDoCartao"/>.
    /// Só apresentação: nenhuma conta muda aqui.
    /// </summary>
    public CartaoComidaParaASeca Montar(Guid fazendaId, DateOnly hoje, AlvoDaSeca? alvo, AjusteDeLotacao? lotacao, RespostaLotacao? resposta,
        AutonomiaDaFazenda conta, (string Comida, string Agua, string? Primeiro) autonomia, string? chanceDeFaltar, TesteDeSeca? secaDeUmAno,
        bool chuvaPegou)
    {
        var linkAutonomia = $"/fazenda/{fazendaId}/autonomia";
        var linkEstoque = $"/fazenda/{fazendaId}/estoque";
        var linkLotacao = alvo is null ? $"/fazenda/{fazendaId}/lotacao" : $"/fazenda/{fazendaId}/lotacao?ate={alvo.Data:yyyy-MM-dd}";
        var aVista = new List<LinhaDaSeca>();
        LinhaDaSeca? porQueEssaData = null;
        string frase, link;
        Selo selo;
        var semComida = false;
        var semCapim = false;
        // A comida (ou o suplemento) que já acabou pela conta: a frase dela e o botão de conferir o estoque
        var acabou = conta.ComidaNaTela is { } naTela && ServicoAutonomia.JaAcabou(naTela, hoje);
        if (alvo is not null && lotacao is not null && resposta is { Selo: { } seloLotacao })
        {
            link = linkLotacao;
            porQueEssaData = new(Preencher(T.PorQueEssaData, ("desde", alvo.DesdeAno), ("mes", Datas.NomeDoMes(alvo.Mes)),
                ("data", Datas.PorExtenso(alvo.Data, hoje))), $"/fazenda/{fazendaId}/chuva");
            if (SemComidaInformada(lotacao))
            {
                // Sem comida informada a conta daria "0 a 0": diz o que falta, com selo de pendência (não de alerta). Com o
                // suplemento lançado ou só sal mineral (gado no pasto), o que falta é medir o capim, não lançar comida
                semComida = conta.Suplemento is null && conta.NoPastoCom is null && !acabou;
                semCapim = !semComida && !acabou;
                frase = acabou ? autonomia.Comida
                    : conta.Suplemento is not null ? T.SemContaSuplemento
                    : conta.NoPastoCom is { } sal ? Preencher(T.SemContaSoPasto, ("nome", sal.Nome.ToLowerInvariant()))
                    : T.SemConta;
                selo = Selo.SemDados;
            }
            else
            {
                frase = resposta.Frase;
                // A água até a mesma data entra no selo: comida que dá não adianta sem água
                var seloAgua = SeloDa(ServicoSecaLonga.Chega(conta.Agua, alvo.Data));
                selo = seloAgua == Selo.SemDados ? seloLotacao : Pior(seloLotacao, seloAgua);
            }
        }
        else
        {
            link = linkAutonomia;
            selo = SeloSemAlvo(conta, hoje);
            semComida = conta.ComidaNaTela is null && conta.DiasGuardada is null && conta.NoPastoCom is null && selo == Selo.SemDados;
            semCapim = conta.ComidaNaTela is null && conta.DiasGuardada is null && conta.NoPastoCom is not null;
            frase = semComida ? T.SemConta : autonomia.Comida;
            if (chuvaPegou) aVista.Add(new(T.ChuvaPegou));
            else if (alvo is null) aVista.Add(new(T.SemData, linkLotacao));
            else if (resposta is not null) aVista.Add(new(resposta.Frase, linkLotacao));
        }
        if (frase != autonomia.Comida) aVista.Add(new(autonomia.Comida, linkAutonomia));

        var mais = new List<string>();
        if (autonomia.Primeiro is { } primeiro) mais.Add(primeiro);
        if (chanceDeFaltar is { } chance) mais.Add(chance);
        mais.Add(T.Fontes);
        var agua = Agua(conta.Agua, autonomia.Agua, alvo, hoje, linkAutonomia);
        return new(frase, link, selo, TextoDoSelo(selo), aVista, mais, secaDeUmAno)
        {
            Acao = semComida ? new(T.LancarComida, linkAutonomia) : semCapim ? new(T.MedirCapim, $"{linkLotacao}#capim")
                : acabou ? new(T.ConferirEstoque, linkEstoque) : null,
            Partes = Partes(lotacao, conta, agua, linkLotacao, linkAutonomia, acabou ? linkEstoque : null),
            Agua = agua,
            PorQueEssaData = porQueEssaData,
        };
    }

    /// <summary>
    /// A linha da água: a data mais cedo em destaque ("no mínimo 26 dias, até 6 de janeiro"), o risco quando ela vem antes
    /// da data da conta (sem data, quando vem em menos de <see cref="ServicoAutonomia.DiasAtencao"/> dias) e, como
    /// detalhe, a faixa inteira e a fonte que a conta segue. Sem data mais cedo (sem dado, não acaba, já acabou), a frase
    /// da autonomia como está.
    /// </summary>
    private AguaDaSeca Agua(FonteDaFazenda? fonte, string fraseAutonomia, AlvoDaSeca? alvo, DateOnly hoje, string link)
    {
        if (fonte is not { ComConta: true, NaoAcaba: false, De: { } de }) return new(fraseAutonomia, false, null, [], link);
        var dias = de.DayNumber - hoje.DayNumber;
        var risco = alvo is not null ? de < alvo.Data : dias < ServicoAutonomia.DiasAtencao;
        var aviso = risco && alvo is not null ? Preencher(T.AguaAntes, ("data", Datas.PorExtenso(alvo.Data, hoje))) : null;
        if (dias <= 0) return new(fraseAutonomia, true, aviso, [], link);
        var data = Datas.PorExtenso(de, hoje);
        var principal = dias == 1 ? Preencher(T.AguaMinimoUm, ("data", data)) : Preencher(T.AguaMinimo, ("dias", dias), ("data", data));
        return new(principal, risco, aviso, [fraseAutonomia, Preencher(T.AguaQual, ("fonte", fonte.Nome))], link);
    }

    /// <summary>
    /// O capim (medido ou não; só com a conta da lotação), a comida guardada (lançada, acabou pela conta ou não lançada) e a
    /// água (dá, pode faltar ou falta informar), com os dados que o cartão já tem.
    /// </summary>
    /// <param name="linkEstoqueAcabou">O estoque, quando a comida da tela já acabou pela conta (nulo: não acabou).</param>
    private List<ParteDaSeca> Partes(AjusteDeLotacao? lotacao, AutonomiaDaFazenda conta, AguaDaSeca agua, string linkLotacao,
        string linkAutonomia, string? linkEstoqueAcabou)
    {
        var partes = new List<ParteDaSeca>();
        if (lotacao is not null)
            partes.Add(lotacao.PastosMedidos.Count > 0
                ? new(T.ParteCapim, EstadoDaParte.Ok, T.CapimOk, linkLotacao)
                : new(T.ParteCapim, EstadoDaParte.Pendente, T.CapimFalta, $"{linkLotacao}#capim"));
        // A comida guardada que nenhum lote come ainda (o silo fechado) também está lançada
        var comidaLancada = conta.Comida is not null || conta.Guardadas is { Count: > 0 } || lotacao is { Reservas.Count: > 0 };
        // Gado no pasto com suplemento: a comida dele está lançada (o capim é a outra parte da conta). A que já acabou pela
        // conta (sem outra guardada) pede para conferir o estoque
        partes.Add(linkEstoqueAcabou is not null && conta.Guardadas is not { Count: > 0 } && lotacao is not { Reservas.Count: > 0 }
            ? new(T.ParteComida, EstadoDaParte.Atencao, T.ComidaAcabou, linkEstoqueAcabou)
            : comidaLancada ? new(T.ParteComida, EstadoDaParte.Ok, T.ComidaOk, linkAutonomia)
            : conta.Suplemento is not null ? new(T.ParteComida, EstadoDaParte.Ok, T.ComidaSuplemento, linkAutonomia)
            : conta.NoPastoCom is not null ? new(T.ParteSoPasto, EstadoDaParte.Pendente, T.ComidaSoPasto, linkAutonomia)
            : new(T.ParteComida, EstadoDaParte.Pendente, T.ComidaFalta, linkAutonomia));
        partes.Add(conta.Agua is null
            ? new(T.ParteAgua, EstadoDaParte.Pendente, T.AguaFalta, linkAutonomia)
            : agua.Risco
                ? new(T.ParteAgua, EstadoDaParte.Atencao, T.AguaAtencao, linkAutonomia)
                : new(T.ParteAgua, EstadoDaParte.Ok, T.AguaOk, linkAutonomia));
        return partes;
    }

    public string Titulo => T.Titulo;
    public string Intro => T.Intro;
    public string VerConta => T.VerConta;
    public string VerAutonomia => T.VerAutonomia;
    public string Simular => T.Simular;
    public string PartesRotulo => T.PartesRotulo;
    public string AguaFaixa => T.AguaFaixa;
}
