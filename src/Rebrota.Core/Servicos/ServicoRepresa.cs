using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Água das represas, sem banco e sem tela. O satélite mede o tamanho do espelho d'água; a profundidade vem
/// do produtor (ou da faixa típica dos açudes do sertão, enquanto ele não informa). Com o formato típico da
/// bacia (volume = K × profundidade^α), o tamanho do espelho vira volume; a cada dia sem chuva a represa
/// perde a lâmina da evaporação e da infiltração (sobre o espelho daquele dia) mais o que o gado bebe, até
/// ficar rasa demais para o gado. O resultado é uma data com faixa (mais cedo, mais tarde), nunca certeza.
/// </summary>
public sealed class ServicoRepresa(Frases frases, ConfiguracaoRepresa configuracao, ConfiguracaoGado gado)
{
    /// <summary>Foto mais velha que isso não diz como a represa está hoje.</summary>
    public const int DiasDeFotoRecente = 45;
    /// <summary>Fotos boas necessárias para saber o tamanho dela cheia.</summary>
    public const int MinimoDeFotos = 5;
    /// <summary>Menos que um pixel (10 × 10 m) de água: seca para o satélite.</summary>
    public const double AreaMinimaM2 = 100;
    /// <summary>Represa com menos que isso cheia (20 pixels) varia muito de uma foto para outra.</summary>
    public const double RepresaPequenaM2 = 2000;
    /// <summary>A conta para em dois anos: mais que isso é "mais de um ano".</summary>
    public const int DiasMaximos = 730;
    /// <summary>Faltando menos que isso (na data mais cedo), "água acabando"; menos que <see cref="DiasAtencao"/>, "fique de olho".</summary>
    public const int DiasAcabando = 60;
    public const int DiasAtencao = 150;
    /// <summary>O peso projetado pelo ganho para de crescer depois disso (o ganho de hoje não vale para sempre).</summary>
    public const int DiasMaximosDeGanho = 180;

    private FrasesRepresa Textos => frases.Represas;

    /// <param name="mostrarGado">Falso para quem não vê os dados do gado (administrador comum): a conta usa o gado, a frase não cita.</param>
    /// <param name="chegam">Lotes que passam a beber aqui quando a fonte principal deles acaba (esta represa é a reserva).</param>
    /// <param name="produtor">
    /// Represa que o satélite não vê (cadastrada pelo produtor ou coberta de plantas): a água de hoje vem do nível que ele
    /// informou, e não da foto. Nula: a conta é só pela foto.
    /// </param>
    public SituacaoRepresa Avaliar(Guid areaId, string nome, double? profundidadeM, IReadOnlyList<LeituraAgua> leituras,
        IReadOnlyList<LoteBebendo> lotes, DateOnly hoje, bool mostrarGado = true, IReadOnlyList<LoteChegando>? chegam = null,
        InformacaoDoProdutor? produtor = null)
    {
        chegam ??= [];
        // Uma por dia: a de mais área limpa
        var validas = leituras.Where(l => l.PctLimpa >= ResultadoDoScript.MinimoAreaLimpa && l.Data <= hoje)
            .GroupBy(l => l.Data).Select(g => g.MaxBy(l => l.PctLimpa)!).OrderBy(l => l.Data).ToList();
        if (produtor is { Informada: true } or { Coberta: true })
            return PeloNivelInformado(areaId, nome, profundidadeM, validas, lotes, hoje, mostrarGado, chegam, produtor);

        var animais = lotes.Sum(l => l.Quantidade);
        var pedir = profundidadeM is null;
        SituacaoRepresa Sem(string frase, DateOnly? data = null, IReadOnlyList<EspelhoDoMes>? espelho = null) =>
            new(areaId, nome, NivelAgua.SemDados, frase, [], null, data, profundidadeM, pedir, animais, espelho ?? [], Produtor: produtor);

        if (validas.Count < MinimoDeFotos) return Sem(Textos.PoucasFotos);
        var cheia = Percentil(validas.Select(l => l.AreaM2).ToList(), 0.95);
        if (cheia < AreaMinimaM2) return Sem(Textos.NuncaViuAgua);
        var espelho = EspelhoPorMes(validas, cheia, hoje);

        var recentes = validas.Where(l => hoje.DayNumber - l.Data.DayNumber <= DiasDeFotoRecente).OrderByDescending(l => l.Data).Take(3).ToList();
        if (recentes.Count == 0)
            return Sem(Preencher(Textos.SemFotoRecente, ("data", Datas.PorExtenso(validas[^1].Data, hoje))), validas[^1].Data, espelho);
        var dataFoto = recentes[0].Data;
        // Mediana das últimas fotos: numa represa pequena, uma foto sozinha erra por alguns pixels
        var agora = Math.Min(Mediana(recentes.Select(l => l.AreaM2).ToList()), cheia);
        var quando = Datas.PorExtenso(dataFoto, hoje);
        var fonte = Preencher(Textos.Fonte, ("min", Numero(configuracao.PerdaMinimaMmDia)), ("max", Numero(configuracao.PerdaMaximaMmDia)),
            ("litros", Numero(configuracao.LitrosPorUaDia)));

        if (agora < AreaMinimaM2)
        {
            // A imagem não mostrar água não prova que secou (água rasa, coberta de plantas, pequena demais)
            List<string> seca = [Textos.SecaIncerteza];
            if (mostrarGado && animais > 0)
                seca.Add(Preencher(Textos.SecaComGado, ("n", animais), ("lotes", string.Join(", ", lotes.Select(l => l.Nome)))));
            return new(areaId, nome, NivelAgua.Seca, Preencher(Textos.Seca, ("data", quando)), seca, fonte, dataFoto, profundidadeM, pedir,
                animais, espelho);
        }

        List<string> primeiras = [Preencher(Textos.Espelho, ("data", quando), ("pct", Math.Round(100 * agora / cheia / 5) * 5))];
        return Prever(areaId, nome, profundidadeM, cheia, agora, dataFoto, primeiras, lotes, hoje, mostrarGado, chegam, espelho, fonte,
            pequena: cheia < RepresaPequenaM2, produtor: null);
    }

    /// <summary>Nível informado mais velho que isso não diz como a represa está hoje (o mesmo prazo da foto).</summary>
    public const int DiasDeNivelRecente = DiasDeFotoRecente;

    /// <summary>
    /// A represa que o satélite não vê: a água de hoje é o nível que o produtor informou, virado em tamanho do espelho pelo
    /// mesmo formato da bacia (volume = K·h^α, então o espelho é o de cheia × fração^((α−1)/α)). O tamanho de cheia vem das
    /// fotos de antes das plantas ou do que o produtor informou; sem ele, só o nível, sem previsão.
    /// </summary>
    private SituacaoRepresa PeloNivelInformado(Guid areaId, string nome, double? profundidadeM, List<LeituraAgua> validas,
        IReadOnlyList<LoteBebendo> lotes, DateOnly hoje, bool mostrarGado, IReadOnlyList<LoteChegando> chegam, InformacaoDoProdutor produtor)
    {
        var animais = lotes.Sum(l => l.Quantidade);
        var pedir = profundidadeM is null;
        double? cheiaFoto = null;
        IReadOnlyList<EspelhoDoMes> espelho = [];
        if (!produtor.Informada && validas.Count >= MinimoDeFotos && Percentil(validas.Select(l => l.AreaM2).ToList(), 0.95) is var c && c >= AreaMinimaM2)
        {
            cheiaFoto = c;
            espelho = EspelhoPorMes(validas, c, hoje);
        }
        var cheia = cheiaFoto ?? produtor.CheiaM2;
        List<string> coberta = produtor.Coberta && !produtor.Informada ? [Textos.Coberta] : [];
        var fonte = Preencher(cheiaFoto is null ? Textos.FonteInformada : Textos.FonteCoberta,
            ("min", Numero(configuracao.PerdaMinimaMmDia)), ("max", Numero(configuracao.PerdaMaximaMmDia)), ("litros", Numero(configuracao.LitrosPorUaDia)));
        SituacaoRepresa Sem(string frase, IReadOnlyList<string> linhas, DateOnly? data = null) =>
            new(areaId, nome, NivelAgua.SemDados, frase, linhas, fonte, data, profundidadeM, pedir, animais, espelho, Produtor: produtor);

        if (produtor.Nivel is not { } nivel)
            return Sem(produtor.Informada ? Textos.InformeNivel : Textos.CobertaSemNivel, []);
        var quando = Datas.PorExtenso(nivel.Data, hoje);
        if (hoje.DayNumber - nivel.Data.DayNumber > DiasDeNivelRecente)
            return Sem(Preencher(Textos.NivelAntigo, ("data", quando)), coberta, nivel.Data);

        var linhaNivel = Preencher(Textos.NivelInformado, ("data", quando), ("nivel", ServicoManutencao.NomeDoNivel(nivel.Pct).ToLowerInvariant()));
        if (nivel.Pct == 0)
        {
            List<string> vazia = [.. coberta];
            if (mostrarGado && animais > 0)
                vazia.Add(Preencher(Textos.SecaComGado, ("n", animais), ("lotes", string.Join(", ", lotes.Select(l => l.Nome)))));
            return new(areaId, nome, NivelAgua.Seca, Preencher(Textos.VaziaInformada, ("data", quando)), vazia, fonte, nivel.Data,
                profundidadeM, pedir, animais, espelho, Produtor: produtor);
        }
        if (cheia is not { } tamanho)
            return Sem(linhaNivel, [.. coberta, Textos.InformeTamanho], nivel.Data);

        var agora = tamanho * Math.Pow(nivel.Pct / 100.0, (configuracao.AlfaDaBacia - 1) / configuracao.AlfaDaBacia);
        return Prever(areaId, nome, profundidadeM, tamanho, agora, nivel.Data, [linhaNivel, .. coberta], lotes, hoje, mostrarGado, chegam,
            espelho, fonte, pequena: false, produtor);
    }

    /// <summary>
    /// Até quando a água dura a partir do espelho de <paramref name="dataBase"/> (a foto ou o dia do nível informado), com o
    /// gado que bebe aqui, o que chega da reserva e o ganho de peso. As <paramref name="primeiras"/> linhas dizem de onde
    /// veio a água de hoje.
    /// </summary>
    private SituacaoRepresa Prever(Guid areaId, string nome, double? profundidadeM, double cheia, double agora, DateOnly dataBase,
        IReadOnlyList<string> primeiras, IReadOnlyList<LoteBebendo> lotes, DateOnly hoje, bool mostrarGado, IReadOnlyList<LoteChegando> chegam,
        IReadOnlyList<EspelhoDoMes> espelho, string fonte, bool pequena, InformacaoDoProdutor? produtor)
    {
        var animais = lotes.Sum(l => l.Quantidade);
        var pedir = profundidadeM is null;
        var linhas = new List<string>(primeiras);
        var consumo = ConsumoM3Dia(lotes);
        // Os lotes que chegam bebem aqui a partir do dia em que a fonte deles acaba
        double Chegando(DateOnly dia, bool comGanho) =>
            ConsumoM3Dia([.. chegam.Where(c => dia >= c.Desde).Select(c => c.Lote)], comGanho ? dia : null);
        var (cedo, meio, tarde) = chegam.Count == 0
            ? Previsao(cheia, agora, profundidadeM, consumo)
            : Previsao(cheia, agora, profundidadeM, dia => consumo + Chegando(dataBase.AddDays(dia), false));
        var (_, metade, _) = Previsao(cheia, agora, profundidadeM, consumo / 2);
        DateOnly? Fim(int? dias) => dias is { } d ? dataBase.AddDays(d) : null;
        var (fimCedo, fimMeio, fimTarde, fimMetade) = (Fim(cedo), Fim(meio), Fim(tarde), Fim(metade));
        // Com o gado ganhando peso no ritmo das últimas pesagens, ele bebe mais a cada dia: a data mais cedo pode
        // vir antes. A faixa vai dessa data (ganho de agora) até a mais tarde (sem ganho), porque na seca o ganho cai.
        var comGanho = lotes.Any(Ganhando) || chegam.Any(c => Ganhando(c.Lote))
            ? Fim(Previsao(cheia, agora, profundidadeM, dia => ConsumoM3Dia(lotes, dataBase.AddDays(dia)) + Chegando(dataBase.AddDays(dia), true)).Cedo)
            : null;
        var adiantou = comGanho is { } g && fimCedo is { } c0 && g < c0 ? c0.DayNumber - g.DayNumber : 0;
        if (comGanho is { } g2 && (fimCedo is null || g2 < fimCedo)) fimCedo = g2;

        string principal;
        if (fimMeio is not { } fim)
            principal = Textos.MaisDeUmAno;
        else if (fim <= hoje)
            principal = Textos.JaNoFim;
        else
            principal = Preencher(Textos.Duracao, ("quando", Datas.Periodo(fim, hoje)));

        if (fimMeio is not null && fimCedo is { } de && Datas.Periodo(de, hoje) != Datas.Periodo(fimTarde ?? de, hoje))
            linhas.Add(Preencher(pedir ? Textos.FaixaSemProfundidade : Textos.FaixaComProfundidade,
                ("de", Datas.Periodo(de, hoje)), ("ate", fimTarde is { } t ? Datas.Periodo(t, hoje) : Textos.MaisDeUmAnoCurto)));
        if (mostrarGado && animais > 0)
        {
            linhas.Add(Preencher(Textos.Gado, ("n", animais), ("lotes", string.Join(", ", lotes.Select(l => l.Nome)))));
            if (adiantou > 0)
                linhas.Add(Preencher(adiantou == 1 ? Textos.ComGanhoUmDia : Textos.ComGanho, ("dias", adiantou)));
            if (fimMeio is { } f && f > hoje && fimMetade != fimMeio)
                linhas.Add(fimMetade is { } m ? Preencher(Textos.MetadeDoGado, ("quando", Datas.Periodo(m, hoje))) : Textos.MetadeDoGadoMaisDeUmAno);
        }
        else if (mostrarGado && chegam.Count == 0)
            linhas.Add(Textos.SemGado);
        if (mostrarGado && chegam.Count > 0)
            linhas.Add(Preencher(Textos.Recebe, ("lotes", string.Join(", ", chegam.Select(c => c.Lote.Nome))),
                ("data", Datas.PorExtenso(chegam.Min(c => c.Desde), hoje))));
        if (pequena) linhas.Add(Textos.Pequena);

        var diasCedo = fimCedo is { } c ? c.DayNumber - hoje.DayNumber : int.MaxValue;
        var nivel = diasCedo < DiasAcabando ? NivelAgua.Acabando : diasCedo < DiasAtencao ? NivelAgua.Atencao : NivelAgua.Boa;
        return new(areaId, nome, nivel, principal, linhas, fonte, dataBase, profundidadeM, pedir, animais, espelho,
            fimMeio is null ? null : fimCedo, fimMeio is null ? null : fimTarde, chegam.Sum(c => c.Lote.Quantidade), produtor);
    }

    /// <summary>
    /// O mês mais recente com imagem boa comparado com o mesmo mês do ano anterior ("Em outubro de 2025, a água
    /// ocupava cerca de 80%...; em outubro de 2026, cerca de 45%."). Nula quando falta um dos dois meses.
    /// </summary>
    public string? CompararComAnoPassado(IReadOnlyList<EspelhoDoMes> espelho)
    {
        if (espelho.Count == 0) return null;
        var agora = espelho[^1];
        if (espelho.FirstOrDefault(e => e.Ano == agora.Ano - 1 && e.Mes == agora.Mes) is not { } antes) return null;
        return Preencher(Textos.ComparacaoAnoPassado, ("mes", Datas.NomeDoMes(agora.Mes)), ("ano", agora.Ano), ("anoAntes", antes.Ano),
            ("antes", Math.Round(antes.Pct / 5) * 5), ("agora", Math.Round(agora.Pct / 5) * 5));
    }

    /// <summary>
    /// Água que os lotes bebem por dia, em m³: pela UA quando o lote tem peso, por cabeça quando não; o lote de leite bebe
    /// a mais pelo leite que dá (<see cref="ConfiguracaoRepresa.LitrosPorLitroDeLeite"/> por litro). O lote no curral bebe os
    /// litros por cabeça do confinamento (<see cref="LoteBebendo.LitrosCabecaDia"/>). O lote que bebe em mais de uma água
    /// entra só com a parte dele que sai desta (<see cref="LoteBebendo.Parte"/>).
    /// </summary>
    /// <param name="dia">Com a data, o lote que está ganhando peso entra com o peso projetado até ela (no máximo
    /// <see cref="DiasMaximosDeGanho"/> dias depois da pesagem); sem a data, com o peso da pesagem.</param>
    public double ConsumoM3Dia(IEnumerable<LoteBebendo> lotes, DateOnly? dia = null) =>
        lotes.Sum(l => ((l.LitrosCabecaDia is { } noCurral ? l.Quantidade * (double)noCurral
            : l.PesoKg is { } peso
            ? l.Quantidade * (double)(PesoNoDia(l, peso, dia) / gado.KgPorUa) * configuracao.LitrosPorUaDia
            : l.Quantidade * configuracao.LitrosPorCabecaDia)
            + (double)l.LeiteLitrosDia * configuracao.LitrosPorLitroDeLeite) * (double)l.Parte) / 1000.0;

    private static bool Ganhando(LoteBebendo l) => l is { GanhoKgDia: > 0, PesoKg: not null, DataPeso: not null };

    private static decimal PesoNoDia(LoteBebendo l, decimal peso, DateOnly? dia) =>
        dia is { } d && Ganhando(l) ? peso + l.GanhoKgDia!.Value * Math.Clamp(d.DayNumber - l.DataPeso!.Value.DayNumber, 0, DiasMaximosDeGanho) : peso;

    /// <summary>Dias até a água acabar: (mais cedo, do meio, mais tarde); nulo = mais de <see cref="DiasMaximos"/> dias.</summary>
    public (int? Cedo, int? Meio, int? Tarde) Previsao(double cheiaM2, double agoraM2, double? profundidadeM, double consumoM3Dia) =>
        Previsao(cheiaM2, agoraM2, profundidadeM, _ => consumoM3Dia);

    /// <summary>A mesma previsão com o consumo mudando a cada dia (dia 0 = data da foto).</summary>
    public (int? Cedo, int? Meio, int? Tarde) Previsao(double cheiaM2, double agoraM2, double? profundidadeM, Func<int, double> consumoM3Dia)
    {
        var (pmin, pmax) = (configuracao.PerdaMinimaMmDia, configuracao.PerdaMaximaMmDia);
        var (hmin, hmax) = profundidadeM is { } h ? (h, h) : (configuracao.ProfundidadeTipicaMinimaM, configuracao.ProfundidadeTipicaMaximaM);
        return (Dias(cheiaM2, agoraM2, hmin, pmax, consumoM3Dia),
                Dias(cheiaM2, agoraM2, (hmin + hmax) / 2, (pmin + pmax) / 2, consumoM3Dia),
                Dias(cheiaM2, agoraM2, hmax, pmin, consumoM3Dia));
    }

    /// <summary>
    /// Dias sem chuva até a profundidade no meio ficar abaixo da mínima útil. A bacia: V = K·h^α e o espelho
    /// A = α·K·h^(α−1); K sai do tamanho de cheia e da profundidade de cheia.
    /// </summary>
    public int? Dias(double cheiaM2, double agoraM2, double profundidadeCheiaM, double perdaMmDia, double consumoM3Dia) =>
        Dias(cheiaM2, agoraM2, profundidadeCheiaM, perdaMmDia, _ => consumoM3Dia);

    public int? Dias(double cheiaM2, double agoraM2, double profundidadeCheiaM, double perdaMmDia, Func<int, double> consumoM3Dia)
    {
        var alfa = configuracao.AlfaDaBacia;
        var k = cheiaM2 / (alfa * Math.Pow(profundidadeCheiaM, alfa - 1));
        var h = Math.Pow(agoraM2 / (alfa * k), 1 / (alfa - 1));
        var volume = k * Math.Pow(h, alfa);
        for (var dia = 0; dia <= DiasMaximos; dia++)
        {
            h = Math.Pow(volume / k, 1 / alfa);
            if (h <= configuracao.ProfundidadeMinimaUtilM) return dia;
            var espelho = alfa * k * Math.Pow(h, alfa - 1);
            volume -= perdaMmDia / 1000 * espelho + consumoM3Dia(dia);
            if (volume <= 0) return dia + 1;
        }
        return null;
    }

    /// <summary>Os últimos 24 meses: a maior medição de cada mês, em % de cheia (mês sem foto boa fica de fora).</summary>
    private static List<EspelhoDoMes> EspelhoPorMes(List<LeituraAgua> validas, double cheia, DateOnly hoje)
    {
        var inicio = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-23);
        return [.. validas.Where(l => l.Data >= inicio).GroupBy(l => (l.Data.Year, l.Data.Month)).OrderBy(g => g.Key)
            .Select(g => new EspelhoDoMes(g.Key.Year, g.Key.Month, Math.Min(100, Math.Round(100 * g.Max(l => l.AreaM2) / cheia))))];
    }

    private static double Mediana(List<double> valores)
    {
        valores.Sort();
        var meio = valores.Count / 2;
        return valores.Count % 2 == 1 ? valores[meio] : (valores[meio - 1] + valores[meio]) / 2;
    }

    /// <summary>Percentil com interpolação linear (como o pandas).</summary>
    private static double Percentil(List<double> valores, double p)
    {
        valores.Sort();
        var posicao = (valores.Count - 1) * p;
        var baixo = (int)Math.Floor(posicao);
        var alto = (int)Math.Ceiling(posicao);
        return valores[baixo] + (valores[alto] - valores[baixo]) * (posicao - baixo);
    }

    private static string Numero(double valor) => Numeros.UmaCasa((decimal)valor);
}
