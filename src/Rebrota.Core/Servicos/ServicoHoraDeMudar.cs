using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// "Quando mudar o lote", sem banco e sem tela. Não estima quilos de capim (o satélite não mede isso): compara a
/// comida no pasto de hoje com a do dia em que o gado costuma sair dali, sempre com os números do próprio pasto.
/// <list type="bullet">
/// <item><b>Comida no pasto</b>: o verde (NDVI) e o capim seco em pé (NDTI) juntos, porque na seca o verde cai em
/// tudo. Cada um vira 0 a 1 contra o histórico do próprio pasto (0 = o mais baixo que ele já teve, 1 = o mais
/// alto, pelos percentis 5 e 95), e a comida é a média dos dois.</item>
/// <item><b>Onde o gado costuma sair</b>: a comida nas últimas saídas (do histórico do app, exatas, ou contadas
/// pelo produtor, aproximadas). Precisa de pelo menos <see cref="MinimoDeSaidas"/>.</item>
/// <item><b>Ritmo</b>: a reta das fotos desde que o lote entrou. Com o gado ganhando peso, ele come mais a cada
/// dia: a data mais cedo da faixa usa o ganho de agora, a mais tarde não (na seca o ganho cai).</item>
/// </list>
/// Sem dado suficiente, a resposta é "sem dado", com o motivo; nunca uma data chutada.
/// </summary>
public sealed class ServicoHoraDeMudar(Frases frases)
{
    /// <summary>Fotos boas do pasto necessárias para saber o mais alto e o mais baixo que ele já teve.</summary>
    public const int MinimoDeFotosNoHistorico = 20;
    public const int MinimoDeSaidas = 2;
    /// <summary>Só as saídas mais recentes contam (o pasto muda com os anos).</summary>
    public const int MaximoDeSaidas = 5;
    /// <summary>Saída contada pelo produtor: a foto pode estar até tantos dias antes ou depois do dia do meio da parte do mês.</summary>
    public const int JanelaAproximadaDias = 7;
    /// <summary>Saída do histórico do app: a foto pode ser de até tantos dias antes da saída (depois, o pasto já descansou).</summary>
    public const int JanelaExataDias = 10;
    public const int MinimoDeFotosNoRitmo = 3;
    public const int MinimoDeDiasNoRitmo = 10;
    /// <summary>O ritmo usa no máximo as fotos destes últimos dias (com o lote no pasto).</summary>
    public const int JanelaDoRitmoDias = 60;
    /// <summary>Foto mais velha que isso não diz o ritmo de hoje.</summary>
    public const int FotoRecenteDias = 20;
    /// <summary>Queda menor que isso por dia (na escala de 0 a 1) é "não está caindo".</summary>
    public const double QuedaMinimaPorDia = 0.001;
    /// <summary>Mais longe que isso no ritmo de agora: sem data (o ritmo de hoje não vale por meses).</summary>
    public const int DiasMaximos = 120;
    /// <summary>Faixa de saída mais estreita que isso é alargada (as datas contadas são aproximadas).</summary>
    public const double LarguraMinimaDaFaixa = 0.05;

    private FrasesHoraDeMudar Textos => frases.HoraDeMudar;

    /// <summary>Saídas de 2018 em diante (início das fotos do satélite).</summary>
    public static readonly DateOnly InicioDasFotos = new(2018, 1, 1);

    /// <param name="leituras">Fotos boas do pasto desde 2018.</param>
    /// <param name="saidas">Saídas exatas (histórico do app) e aproximadas (contadas), em qualquer ordem.</param>
    /// <param name="lotes">Gado no pasto agora (vazio: sem gado, sem hora de mudar).</param>
    public HoraDeMudar Calcular(IReadOnlyList<LeituraPonto> leituras, IReadOnlyList<SaidaDoPasto> saidas,
        IReadOnlyList<LoteNoPasto> lotes, DateOnly hoje)
    {
        var validas = leituras.Where(l => l.Valida && l.Data <= hoje).OrderBy(l => l.Data).ToList();
        HoraDeMudar Sem(ResultadoHoraDeMudar r, string frase, int usadas = 0, bool aprox = false, double? baixa = null, double? alta = null,
            IReadOnlyList<PontoDeComida>? pontos = null, PontoDeComida? agora = null) =>
            new(r, null, null, usadas, aprox, baixa, alta, pontos ?? [], agora, [frase]);

        if (lotes.Count == 0) return Sem(ResultadoHoraDeMudar.SemSaidas, Textos.SemSaidas);
        var conhecidas = saidas.Where(s => s.Data <= hoje && s.Data >= InicioDasFotos).ToList();
        if (conhecidas.Count == 0) return Sem(ResultadoHoraDeMudar.SemSaidas, Textos.SemSaidas);
        if (validas.Count < MinimoDeFotosNoHistorico) return Sem(ResultadoHoraDeMudar.PoucoHistorico, Textos.PoucoHistorico);

        var comida = Escala(validas);
        if (comida is null) return Sem(ResultadoHoraDeMudar.PoucoHistorico, Textos.PoucoHistorico);

        // A comida em cada saída: a foto boa mais perto do dia (saída exata: só antes dela)
        var noPonto = conhecidas.OrderByDescending(s => s.Data)
            .Select(s => (Saida: s, Foto: FotoDaSaida(validas, s)))
            .Where(x => x.Foto is not null)
            .Take(MaximoDeSaidas)
            .Select(x => (x.Saida, Valor: comida(x.Foto!)))
            .ToList();
        if (noPonto.Count < MinimoDeSaidas)
            return Sem(conhecidas.Count < MinimoDeSaidas ? ResultadoHoraDeMudar.SemSaidas : ResultadoHoraDeMudar.SaidasSemFoto,
                conhecidas.Count < MinimoDeSaidas ? Textos.UmaSaida : Textos.SaidasSemFoto);
        var aproximada = noPonto.Any(x => x.Saida.Aproximada);
        var (baixa, alta) = (noPonto.Min(x => x.Valor), noPonto.Max(x => x.Valor));
        if (alta - baixa < LarguraMinimaDaFaixa)
        {
            var meio = (alta + baixa) / 2;
            (baixa, alta) = (meio - LarguraMinimaDaFaixa / 2, meio + LarguraMinimaDaFaixa / 2);
        }

        // O ritmo: as fotos desde que o lote entrou, até 60 dias para trás
        var entrada = lotes.Min(l => l.Desde);
        var ultima = validas[^1];
        var desde = new[] { entrada, ultima.Data.AddDays(-JanelaDoRitmoDias) }.Max();
        var ritmo = validas.Where(l => l.Data >= desde).Select(l => new PontoDeComida(l.Data, comida(l))).ToList();
        var grafico = validas.Where(l => l.Data >= entrada.AddDays(-30)).Select(l => new PontoDeComida(l.Data, comida(l))).ToList();
        int usadas = noPonto.Count;
        if (hoje.DayNumber - ultima.Data.DayNumber > FotoRecenteDias || ritmo.Count < MinimoDeFotosNoRitmo
            || ritmo[^1].Data.DayNumber - ritmo[0].Data.DayNumber < MinimoDeDiasNoRitmo)
            return Sem(ResultadoHoraDeMudar.PoucasFotos, Textos.PoucasFotos, usadas, aproximada, baixa, alta, grafico);

        var (inclinacao, agoraValor) = Reta(ritmo);
        var agora = new PontoDeComida(ultima.Data, Math.Clamp(agoraValor, 0, 1));
        if (agora.Comida <= alta)
            return Sem(ResultadoHoraDeMudar.JaNoPonto, Textos.JaNoPonto, usadas, aproximada, baixa, alta, grafico, agora);
        if (inclinacao > -QuedaMinimaPorDia)
            return Sem(ResultadoHoraDeMudar.NaoEstaCaindo, Textos.NaoEstaCaindo, usadas, aproximada, baixa, alta, grafico, agora);

        // Dias até o topo da faixa (o gado costuma sair já ali) e até o fundo; com ganho de peso, o topo chega antes
        var diasAlta = (alta - agora.Comida) / inclinacao;
        var diasBaixa = (baixa - agora.Comida) / inclinacao;
        var diasAltaComGanho = diasAlta / FatorDoGanho(lotes, diasAlta);
        var de = new[] { agora.Data.AddDays((int)Math.Floor(diasAltaComGanho)), hoje }.Max();
        var ate = new[] { agora.Data.AddDays((int)Math.Ceiling(diasBaixa)), de }.Max();
        if (ate <= hoje)
            return Sem(ResultadoHoraDeMudar.JaNoPonto, Textos.JaNoPonto, usadas, aproximada, baixa, alta, grafico, agora);
        if (de.DayNumber - hoje.DayNumber > DiasMaximos)
            return Sem(ResultadoHoraDeMudar.Longe, Textos.Longe, usadas, aproximada, baixa, alta, grafico, agora);

        var ganhando = lotes.Any(l => l is { GanhoKgDia: > 0, PesoKg: > 0 });
        List<string> linhas =
        [
            ganhando ? Textos.Explicacao + " " + Textos.ComGanho : Textos.Explicacao,
            Preencher(aproximada ? Textos.BaseAproximada : Textos.Base, ("n", usadas)),
        ];
        return new(ResultadoHoraDeMudar.Previsao, de, ate, usadas, aproximada, baixa, alta, grafico, agora, linhas);
    }

    /// <summary>"entre 18 e 27 de dezembro"</summary>
    public string Faixa(HoraDeMudar hora, DateOnly hoje) => hora is { De: { } de, Ate: { } ate }
        ? Preencher(Textos.Faixa, ("de", Datas.PorExtenso(de, hoje)), ("ate", Datas.PorExtenso(ate, hoje)))
        : "";

    /// <summary>
    /// O que o produtor contou na pergunta "Quando você tirou o gado?": erros por posição (0, 1, 2). Data futura,
    /// antes das fotos do satélite ou repetida não entram.
    /// </summary>
    public static Dictionary<int, string> ValidarSaidas(IReadOnlyList<SaidaInformada?> respostas, DateOnly hoje)
    {
        var erros = new Dictionary<int, string>();
        var vistas = new HashSet<SaidaInformada>();
        for (var i = 0; i < respostas.Count; i++)
        {
            if (respostas[i] is not { } r) continue;
            if (r.Dia > hoje)
                erros[i] = "Essa data ainda não chegou. Escolha uma data que já passou.";
            else if (r.Mes < InicioDasFotos)
                erros[i] = "As fotos do satélite começam em 2018. Escolha uma vez de 2018 para cá.";
            else if (!vistas.Add(r))
                erros[i] = "Essa vez já foi contada acima.";
        }
        return erros;
    }

    /// <summary>A foto boa da saída: exata, a mais recente até 10 dias antes; aproximada, a mais perto do dia, até 7 dias de cada lado.</summary>
    private static LeituraPonto? FotoDaSaida(List<LeituraPonto> validas, SaidaDoPasto saida) => saida.Aproximada
        ? validas.Where(l => Math.Abs(l.Data.DayNumber - saida.Data.DayNumber) <= JanelaAproximadaDias)
            .OrderBy(l => Math.Abs(l.Data.DayNumber - saida.Data.DayNumber)).FirstOrDefault()
        : validas.Where(l => l.Data <= saida.Data && saida.Data.DayNumber - l.Data.DayNumber <= JanelaExataDias)
            .OrderByDescending(l => l.Data).FirstOrDefault();

    /// <summary>
    /// A comida (0 a 1) de cada foto contra o histórico do pasto: média do verde e do capim seco em pé, cada um entre
    /// o percentil 5 e o 95 de todas as fotos. Nula quando o pasto quase não varia (não dá para comparar).
    /// </summary>
    public static Func<LeituraPonto, double>? Escala(IReadOnlyList<LeituraPonto> validas)
    {
        var (v5, v95) = (Percentil(validas.Select(l => l.Ndvi), 0.05), Percentil(validas.Select(l => l.Ndvi), 0.95));
        var (t5, t95) = (Percentil(validas.Select(l => l.Ndti), 0.05), Percentil(validas.Select(l => l.Ndti), 0.95));
        if (v95 - v5 < 0.02 || t95 - t5 < 0.01) return null;
        return l => (Math.Clamp((l.Ndvi - v5) / (v95 - v5), 0, 1) + Math.Clamp((l.Ndti - t5) / (t95 - t5), 0, 1)) / 2;
    }

    /// <summary>
    /// Quanto o gado come a mais, em média, nos próximos <paramref name="dias"/>, ganhando peso no ritmo das últimas
    /// pesagens: 1 + (ganho total por dia × dias ÷ 2) ÷ peso total. 1 sem ganho conhecido.
    /// </summary>
    public static double FatorDoGanho(IReadOnlyList<LoteNoPasto> lotes, double dias)
    {
        var comPeso = lotes.Where(l => l.PesoKg is > 0).ToList();
        var peso = comPeso.Sum(l => l.Quantidade * (double)l.PesoKg!.Value);
        var ganho = comPeso.Where(l => l.GanhoKgDia is > 0).Sum(l => l.Quantidade * (double)l.GanhoKgDia!.Value);
        return peso <= 0 || ganho <= 0 ? 1 : 1 + ganho * Math.Max(0, dias) / 2 / peso;
    }

    /// <summary>A reta das fotos (mínimos quadrados): a inclinação por dia e o valor dela na última foto.</summary>
    private static (double Inclinacao, double NoFim) Reta(List<PontoDeComida> pontos)
    {
        var x0 = pontos[0].Data.DayNumber;
        var xs = pontos.Select(p => (double)(p.Data.DayNumber - x0)).ToList();
        var ys = pontos.Select(p => p.Comida).ToList();
        var (mx, my) = (xs.Average(), ys.Average());
        var sxx = xs.Sum(x => (x - mx) * (x - mx));
        var inclinacao = sxx == 0 ? 0 : xs.Zip(ys).Sum(p => (p.First - mx) * (p.Second - my)) / sxx;
        return (inclinacao, my + inclinacao * (xs[^1] - mx));
    }

    private static double Percentil(IEnumerable<double> valores, double p)
    {
        var lista = valores.OrderBy(v => v).ToList();
        var pos = p * (lista.Count - 1);
        var (baixo, alto) = ((int)Math.Floor(pos), (int)Math.Ceiling(pos));
        return lista[baixo] + (lista[alto] - lista[baixo]) * (pos - baixo);
    }
}
