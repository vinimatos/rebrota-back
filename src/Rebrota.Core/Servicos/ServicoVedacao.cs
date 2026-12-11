using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>O cartão do pasto vedado: a vedação aberta (se houver), as frases, se o prazo já passou, a dica da época e as anteriores.</summary>
public sealed record CartaoVedacao(Vedacao? Aberta, IReadOnlyList<string> Frases, bool NoPonto, string? Epoca, IReadOnlyList<string> Anteriores);

/// <summary>
/// Vedação de pasto (diferimento), sem banco e sem tela. O app não diz quantos quilos de capim acumularam (o satélite não
/// mede isso): compara a comida no pasto (o verde e o capim seco em pé juntos, contra o histórico do próprio pasto, a
/// mesma escala de <see cref="ServicoHoraDeMudar.Escala"/>) da foto de quando vedou com a mais recente.
/// <list type="bullet">
/// <item>A foto do começo é a última boa entre <see cref="JanelaAntes"/> dias antes e <see cref="JanelaDepois"/> dias depois
/// da vedação; a de agora é a última com pelo menos <see cref="DiasMinimos"/> dias de vedação.</item>
/// <item>Diferença menor que <see cref="Diferenca"/> (na escala de 0 a 1) é "parecida".</item>
/// <item>O prazo é do produtor; a referência da Embrapa (40 a 80 dias) fica no arquivo de frases.</item>
/// </list>
/// </summary>
public sealed class ServicoVedacao(Frases frases)
{
    /// <summary>Fim da época das chuvas (fevereiro a abril, que termina em <see cref="ServicoInverno.MesFim"/>): quando se costuma vedar.</summary>
    public const int MesInicioDeVedar = 2;
    public const int JanelaAntes = 20;
    public const int JanelaDepois = 5;
    public const int DiasMinimos = 10;
    public const double Diferenca = 0.05;
    public const int DiasMaximos = 365;
    public const int Anteriores = 3;

    private FrasesVedacao Textos => frases.Vedacao;

    /// <summary>Erros por campo ("Desde", "Dias") e o geral (""): área já vedada ou com lote.</summary>
    public Dictionary<string, string> Validar(DateOnly? desde, string? dias, bool jaVedada, bool comLote, DateOnly hoje, out int? diasLidos)
    {
        var erros = new Dictionary<string, string>();
        diasLidos = null;
        if (jaVedada) erros[""] = Textos.JaVedado;
        else if (comLote) erros[""] = Textos.ComGado;
        if (desde is null) erros["Desde"] = "Informe o dia em que vedou.";
        else if (desde > hoje) erros["Desde"] = "A vedação não pode começar depois de hoje.";
        else if (desde < hoje.AddDays(-DiasMaximos)) erros["Desde"] = "Informe uma vedação de até um ano atrás.";
        if (!string.IsNullOrWhiteSpace(dias))
        {
            if (Numeros.Ler(dias) is { } d && d == Math.Floor(d) && d is >= 1 and <= DiasMaximos) diasLidos = (int)d;
            else erros["Dias"] = "Informe os dias só com números, de 1 a 365, ou deixe em branco.";
        }
        return erros;
    }

    /// <param name="daArea">As vedações da área (a aberta, se houver, e as anteriores), como vêm do banco.</param>
    /// <param name="leituras">Fotos do pasto desde 2018.</param>
    public CartaoVedacao Cartao(IReadOnlyList<Vedacao> daArea, IReadOnlyList<LeituraPonto> leituras, DateOnly hoje)
    {
        var aberta = daArea.FirstOrDefault(v => v.Aberta);
        var anteriores = daArea.Where(v => !v.Aberta).OrderByDescending(v => v.LiberadaEm).Take(Anteriores).Select(v => Preencher(
                v.LiberadaPorLote ? Textos.HistoricoPorLote : Textos.Historico, ("de", Datas.PorExtenso(v.Desde, hoje)),
                ("ate", Datas.PorExtenso(v.LiberadaEm!.Value, hoje)), ("dias", Numeros.Inteiro(v.LiberadaEm.Value.DayNumber - v.Desde.DayNumber))))
            .ToList();
        if (aberta is null)
            return new(null, [], false, hoje.Month is >= MesInicioDeVedar and <= ServicoInverno.MesFim ? Textos.Epoca : null, anteriores);

        var dias = hoje.DayNumber - aberta.Desde.DayNumber;
        var lista = new List<string> { dias == 0 ? Textos.VedadoHoje
            : Preencher(Textos.VedadoDesde, ("data", Datas.PorExtenso(aberta.Desde, hoje)), ("dias", Numeros.Inteiro(dias))) };
        var noPonto = aberta.ProntaEm is { } pronta && pronta <= hoje;
        if (aberta.ProntaEm is { } prazo)
            lista.Add(noPonto ? Preencher(Textos.Pronto, ("data", Datas.PorExtenso(prazo, hoje)))
                : Preencher(Textos.Prazo, ("dias", Numeros.Inteiro(aberta.Dias!.Value)), ("data", Datas.PorExtenso(prazo, hoje))));
        lista.Add(FraseComida(aberta, leituras, hoje));
        return new(aberta, lista, noPonto, null, anteriores);
    }

    /// <summary>A comida no pasto agora contra a de quando vedou, pelas fotos do satélite.</summary>
    public string FraseComida(Vedacao vedacao, IReadOnlyList<LeituraPonto> leituras, DateOnly hoje)
    {
        var validas = leituras.Where(l => l.Valida && l.Data <= hoje).OrderBy(l => l.Data).ToList();
        if (validas.Count < ServicoHoraDeMudar.MinimoDeFotosNoHistorico || ServicoHoraDeMudar.Escala(validas) is not { } escala)
            return Textos.SemHistorico;
        var inicio = validas.LastOrDefault(l => l.Data >= vedacao.Desde.AddDays(-JanelaAntes) && l.Data <= vedacao.Desde.AddDays(JanelaDepois));
        var agora = validas.LastOrDefault(l => l.Data >= vedacao.Desde.AddDays(DiasMinimos) && l.Data <= (vedacao.LiberadaEm ?? hoje));
        if (inicio is null || agora is null || agora.Data <= inicio.Data) return Textos.SemFoto;
        var diferenca = escala(agora) - escala(inicio);
        var modelo = diferenca >= Diferenca ? Textos.ComidaSubiu : diferenca <= -Diferenca ? Textos.ComidaCaiu : Textos.ComidaParecida;
        return Preencher(modelo, ("data", Datas.PorExtenso(agora.Data, hoje)));
    }

    /// <summary>"O que merece sua atenção?": vedação aberta cujo prazo informado já passou.</summary>
    public IReadOnlyList<PontoDeAtencao> Pontos(IEnumerable<Vedacao> abertas, DateOnly hoje) =>
        [.. abertas.Where(v => v.Aberta && v.ProntaEm is { } p && p <= hoje).Select(v => new PontoDeAtencao(RecursoAtencao.Vedacao, 1, v.AreaId,
            v.AreaNome, Textos.AtencaoRotulo, Preencher(Textos.Atencao, ("data", Datas.PorExtenso(v.ProntaEm!.Value, hoje))),
            Textos.AtencaoPorQue, Textos.AtencaoConferir, v.ProntaEm, OrigemDado.Produtor))];
}
