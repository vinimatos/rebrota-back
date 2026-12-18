using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Coração do sistema: transforma as leituras do satélite e a faixa normal de uma área nas frases que
/// o produtor lê. Função pura (sem banco, sem tela, sem relógio): "hoje" chega como parâmetro.
///
/// Regras (especificação do MVP, "Linguagem para o produtor"):
/// <list type="bullet">
/// <item>Situação: a leitura válida mais recente (até 30 dias) contra a faixa normal do verde no mesmo mês.</item>
/// <item>Pelo menos 4 anos com dado no mês para comparar (abaixo disso, sem selo e sem régua).</item>
/// <item>Desde quando: meses seguidos abaixo do p25 (mês sem foto boa não quebra a sequência).</item>
/// <item>Ano passado: o verde de agora contra a mediana do mesmo mês do ano passado (até 10% é "parecido";
/// acima de 30%, "bem").</item>
/// <item>Ritmo: variação dos últimos 45 dias contra a variação normal; só vira frase quando seca mais rápido
/// ou começa a verdejar.</item>
/// <item>Capim seco em pé (significado): só para pasto e piquete, cruzando o verde com o capim seco (NDTI).</item>
/// <item>Ação: pela situação e pelo capim seco; a frase de "uma foto boa só" quando o mês tem uma foto boa só.</item>
/// </list>
/// A data da foto não entra no cartão: vai para o topo do painel (<see cref="Resumir"/>).
/// </summary>
public sealed class LeituraDoPastoService(Frases frases)
{
    public const int MinimoAnos = 4;
    public const int DiasFotoRecente = 10;
    public const int DiasFotoValida = 30;
    public const int DiasRitmo = 45;

    // Limiares do ritmo em unidades de verde (NDVI) em 45 dias. Ainda sem calibração de campo.
    internal const double ToleranciaRitmo = 0.02;
    internal const double MinimoVerdejar = 0.03;
    // Folga para achar a foto de "45 dias atrás"
    internal const int FolgaRitmoDias = 10;

    // Comparação com o ano passado: diferença relativa do verde
    internal const double AnoPassadoParecido = 0.10;
    internal const double AnoPassadoBem = 0.30;

    public LeituraDoPastoService() : this(Frases.Padrao) { }

    public SituacaoArea Avaliar(AreaParaLeitura area, IEnumerable<LeituraPonto> leituras, IEnumerable<FaixaMes> faixas, DateOnly hoje)
    {
        var validas = Validas(leituras, hoje);
        var faixasLista = faixas.ToList();
        var verde = PorMes(faixasLista, Indice.Ndvi);
        var capim = PorMes(faixasLista, Indice.Ndti);

        SituacaoArea SemDados(string principal, DateOnly? data) =>
            new(area.Id, area.Nome, area.Tipo, area.Tarefas, Selo.SemDados, null, principal,
                null, null, null, null, null, null, data, 0, 0, null);

        if (area.Tipo == TipoArea.Represa)
            return SemDados(frases.Represa, null);
        if (validas.Count == 0)
            return SemDados(frases.Confianca.SemFoto, null);

        var ultima = validas[^1];
        if (hoje.DayNumber - ultima.Data.DayNumber > DiasFotoValida)
            return SemDados(frases.Confianca.SemFotoRecente, ultima.Data);
        if (!verde.TryGetValue(ultima.Data.Month, out var faixa))
            return SemDados(frases.Confianca.PoucosAnos, ultima.Data);

        var situacao = Classificar(ultima.Ndvi, faixa);
        var textos = frases.DoTipo(area.Tipo);
        var mes = Datas.NomeDoMes(ultima.Data.Month);
        var principal = Preencher(textos.Situacao.De(situacao), ("mes", mes), ("ano", faixa.PrimeiroAno ?? ultima.Data.Year));
        if (FrasePosicao(textos.Posicao, situacao, faixa, ultima.Ndvi) is { } posicao)
            principal += " " + posicao;

        var temReserva = TemReserva(area.Tipo, capim, ultima);
        var (acao, acaoResumo) = FrasesAcao(area, situacao, temReserva);
        var fotosNoMes = validas.Count(l => l.Data.Year == ultima.Data.Year && l.Data.Month == ultima.Data.Month);
        if (fotosNoMes == 1)
            acao = acao is null ? frases.Acao.ConfiraNoCampo : $"{acao} {frases.Acao.ConfiraNoCampo}";

        return new SituacaoArea(area.Id, area.Nome, area.Tipo, area.Tarefas, SeloDe(situacao), situacao, principal,
            DesdeQuando: FraseDesdeQuando(textos, situacao, validas, verde, ultima),
            AnoPassado: FraseAnoPassado(textos.AnoPassado, faixa, ultima),
            Ritmo: FraseRitmo(validas, verde, ultima),
            Significado: FraseCapimSeco(situacao, temReserva),
            Acao: acao,
            AcaoNoResumo: acaoResumo is null ? null : Preencher(acaoResumo, ("area", area.Nome)),
            DataUltimaFoto: ultima.Data,
            PosicaoEntreAnos: faixa.ValoresAnuais.Count(v => v.Value < ultima.Ndvi),
            AnosComparados: faixa.AnosUsados,
            Regua: Regua(faixa, ultima, mes));
    }

    /// <summary>
    /// Resumo da fazenda pela pior situação entre as áreas com selo: qualquer uma mais seca que o normal
    /// deixa a fazenda "mais seca"; a maioria mais verde, "mais verde"; senão, "dentro do normal". A ação
    /// vem da área mais crítica que tem ação. A foto do topo é a mais recente entre as áreas; o cartão de
    /// uma área com outra foto (ou com foto de mais de 10 dias) ganha o aviso do tempo nublado.
    /// <paramref name="passagens"/>: os dias em que o satélite passou sobre a fazenda (o job grava, com nuvem ou sem).
    /// As que vieram depois da foto do topo não deram foto boa em área nenhuma: a nuvem cobriu a fazenda
    /// (<see cref="Nuvens"/>).
    /// Quando há áreas mais secas que nos outros anos: <see cref="ResumoFazenda.Contagem"/>, a mesma frase do número do
    /// Início ("3 de 6 pastos mais secos..."), e <see cref="ResumoFazenda.MaisSecas"/>, quais são.
    /// </summary>
    /// <param name="passagensSentinel2">As passagens do Sentinel-2 dos últimos dias (para a próxima passagem); nulo: sem previsão.</param>
    public ResumoFazenda Resumir(IReadOnlyList<SituacaoArea> areas, DateOnly hoje, IEnumerable<DateOnly>? passagens = null,
        IEnumerable<DateOnly>? passagensSentinel2 = null)
    {
        var ultimaFoto = areas.Max(a => a.DataUltimaFoto);
        var nuvens = ultimaFoto is { } topo ? Nuvens(topo, passagens ?? [], hoje) : null;
        var proxima = ultimaFoto is null ? null : ProximaPassagem(passagensSentinel2 ?? [], hoje, ultimaFoto);
        if (nuvens is not null && proxima is { } dia)
            nuvens = nuvens with { Frase = $"{nuvens.Frase} {Preencher(frases.Foto.Volta, ("quando", Quando(dia, hoje, curta: false)))}" };
        var curtaDaProxima = proxima is { } d ? Preencher(frases.Foto.Proxima, ("quando", Quando(d, hoje, curta: true))) : null;
        var avisos = new Dictionary<Guid, string>();
        foreach (var area in areas)
        {
            if (area.DataUltimaFoto is not { } data) continue;
            if (data != ultimaFoto || hoje.DayNumber - data.DayNumber > DiasFotoRecente)
                avisos[area.AreaId] = Preencher(frases.Foto.OutraFoto, ("data", Datas.PorExtenso(data, hoje)));
        }

        var comSelo = areas.Where(a => a.Situacao is not null)
            .OrderByDescending(a => a.Gravidade).ThenByDescending(a => a.Tarefas).ToList();
        if (comSelo.Count == 0)
            return new ResumoFazenda(null, null, Selo.SemDados, ultimaFoto, ultimaFoto is { } u ? FraseFoto(u, hoje) : null, avisos,
                FraseNuvens: nuvens?.Frase, NuvensCurta: nuvens?.Curta, ProximaPassagem: proxima, ProximaPassagemCurta: curtaDaProxima);

        var mes = Datas.NomeDoMes(comSelo.Max(a => a.DataUltimaFoto)!.Value.Month);
        var maisVerdes = comSelo.Count(a => a.Situacao is Situacao.Acima or Situacao.MuitoAcima);
        var modelo = comSelo.Any(a => Seco(a.Situacao!.Value)) ? frases.Resumo.MaisSeca
            : maisVerdes * 2 > comSelo.Count ? frases.Resumo.MaisVerde
            : frases.Resumo.Normal;
        var areaDaAcao = comSelo.FirstOrDefault(a => a.AcaoNoResumo is not null);
        var acao = areaDaAcao?.AcaoNoResumo;
        // As mais secas que nos outros anos (Atenção e Crítico), da pior para a melhor: as mesmas que o Início conta
        List<Guid> maisSecas = [.. comSelo.Where(a => a.Selo is Selo.Atencao or Selo.Critico).Select(a => a.AreaId)];

        return new ResumoFazenda(
            Preencher(modelo, ("mes", mes)),
            acao is null ? null : Preencher(frases.Resumo.Acao, ("acao", acao)),
            comSelo[0].Selo,
            ultimaFoto,
            FraseFoto(ultimaFoto!.Value, hoje),
            avisos,
            areaDaAcao?.AreaId,
            nuvens?.Frase,
            nuvens?.Curta,
            maisSecas.Count == 0 ? null : frases.Painel.CondicaoDosPastos(maisSecas.Count, areas.Count),
            maisSecas,
            proxima,
            curtaDaProxima);
    }

    /// <summary>Cada Sentinel-2 (2A, 2B, 2C) passa sobre o mesmo lugar a cada 10 dias, sempre na mesma hora.</summary>
    public const int CicloDoSentinel2 = 10;

    /// <summary>Só as passagens destes últimos dias preveem a próxima: um satélite que parou some da conta sozinho.</summary>
    public const int DiasParaPrever = 30;

    /// <summary>
    /// O próximo dia em que o Sentinel-2 passa sobre a fazenda, a partir de hoje: cada passagem recente (de qualquer
    /// um dos satélites, em qualquer órbita) volta 10 dias depois; vale a mais próxima. Nulo sem passagem nos últimos
    /// <see cref="DiasParaPrever"/> dias. A de hoje conta como "hoje" enquanto não chega: quando a passagem de hoje está no
    /// banco, ou a foto mais recente (<paramref name="ultimaFoto"/>, de qualquer satélite) já é de hoje, vale a seguinte.
    /// Com a foto de hoje na tela, "Próxima passagem: hoje" diria que ela ainda vai chegar.
    /// </summary>
    public static DateOnly? ProximaPassagem(IEnumerable<DateOnly> passagensSentinel2, DateOnly hoje, DateOnly? ultimaFoto = null)
    {
        var recentes = passagensSentinel2.Where(d => d <= hoje && hoje.DayNumber - d.DayNumber < DiasParaPrever).Distinct().ToList();
        var jaPassouHoje = recentes.Contains(hoje) || ultimaFoto >= hoje;
        var aPartirDe = jaPassouHoje ? hoje.AddDays(1) : hoje;
        DateOnly? proxima = null;
        foreach (var dia in recentes)
        {
            var ciclos = Math.Max(1, (aPartirDe.DayNumber - dia.DayNumber + CicloDoSentinel2 - 1) / CicloDoSentinel2);
            var volta = dia.AddDays(ciclos * CicloDoSentinel2);
            if (proxima is null || volta < proxima) proxima = volta;
        }
        return proxima;
    }

    /// <summary>"hoje", "amanhã" ou o dia ("18 dez" no chip, "em 18 de dezembro" na frase).</summary>
    private string Quando(DateOnly dia, DateOnly hoje, bool curta) => (dia.DayNumber - hoje.DayNumber) switch
    {
        <= 0 => frases.Foto.Hoje,
        1 => frases.Foto.Amanha,
        _ => curta ? Datas.Curta(dia, hoje) : Preencher(frases.Foto.EmDia, ("data", Datas.PorExtenso(dia, hoje))),
    };

    /// <summary>Até este número de passagens com nuvem, a frase diz os dias; acima, quantas foram e a última.</summary>
    public const int PassagensListadas = 3;

    /// <summary>
    /// As passagens do satélite depois da foto do topo e até hoje, em que a nuvem cobriu a fazenda: o chip curto
    /// ("Nublado em 10 e 13 dez") e a frase que explica ao tocar nele ("O satélite passou em 10 e 13 de dezembro, mas as
    /// nuvens cobriram a fazenda. Vale a última foto boa."). Nulo sem nenhuma (a foto do topo é da última passagem, ou o
    /// satélite ainda não voltou).
    /// </summary>
    public AvisoDasNuvens? Nuvens(DateOnly fotoDoTopo, IEnumerable<DateOnly> passagens, DateOnly hoje)
    {
        var dias = passagens.Where(d => d > fotoDoTopo && d <= hoje).Distinct().Order().ToList();
        if (dias.Count == 0) return null;
        var t = frases.Foto;
        if (dias.Count > PassagensListadas)
            return new(Preencher(t.NuvemCurtaMuitas, ("n", dias.Count)),
                Preencher(t.NuvemMuitas, ("foto", Datas.PorExtenso(fotoDoTopo, hoje)), ("n", dias.Count), ("data", Datas.PorExtenso(dias[^1], hoje))));
        return new(Preencher(t.NuvemCurta, ("datas", Datas.ListaDeDias(dias, hoje, curta: true))),
            Preencher(dias.Count == 1 ? t.NuvemUma : t.NuvemVarias, ("datas", Datas.ListaDeDias(dias, hoje))));
    }

    /// <summary>"Foto do satélite: 8 nov · há 7 dias": curta, para caber numa linha do celular.</summary>
    public string FraseFoto(DateOnly data, DateOnly hoje)
    {
        var dias = hoje.DayNumber - data.DayNumber;
        var quando = dias switch
        {
            <= 0 => frases.Foto.Hoje,
            1 => frases.Foto.Ontem,
            _ => Preencher(frases.Foto.HaDias, ("dias", dias)),
        };
        return Preencher(frases.Foto.Topo, ("data", Datas.Curta(data, hoje)), ("quando", quando));
    }

    /// <summary>Só as válidas até hoje, uma por dia (o job já guarda a de mais área limpa), em ordem de data.</summary>
    internal static List<LeituraPonto> Validas(IEnumerable<LeituraPonto> leituras, DateOnly hoje) =>
        [.. leituras.Where(l => l.Valida && l.Data <= hoje).GroupBy(l => l.Data).Select(g => g.First()).OrderBy(l => l.Data)];

    /// <summary>Faixas com anos suficientes para comparar, por mês.</summary>
    internal static Dictionary<int, FaixaMes> PorMes(IEnumerable<FaixaMes> faixas, Indice indice) =>
        faixas.Where(f => f.Indice == indice && f.AnosUsados >= MinimoAnos).ToDictionary(f => f.Mes);

    public static Situacao Classificar(double valor, FaixaMes faixa) => valor switch
    {
        _ when valor > faixa.Maior => Situacao.MuitoAcima,
        _ when valor > faixa.P75 => Situacao.Acima,
        _ when valor < faixa.Menor => Situacao.MuitoAbaixo,
        _ when valor < faixa.P25 => Situacao.Abaixo,
        _ => Situacao.Normal,
    };

    public static Selo SeloDe(Situacao situacao) => situacao switch
    {
        Situacao.MuitoAcima or Situacao.Acima => Selo.Bom,
        Situacao.Normal => Selo.Normal,
        Situacao.Abaixo => Selo.Atencao,
        _ => Selo.Critico,
    };

    private static bool Seco(Situacao situacao) => situacao is Situacao.Abaixo or Situacao.MuitoAbaixo;

    // "Nesta época, só em 2023 ela estava mais seca." Só quando está fora do normal e ainda há ano para citar
    // (acima do maior ou abaixo do menor, a frase principal já diz "mais que em qualquer ano").
    private static string? FrasePosicao(FrasesPosicao textos, Situacao situacao, FaixaMes faixa, double valor)
    {
        var (anos, umAno, varios) = situacao switch
        {
            Situacao.Abaixo => (faixa.ValoresAnuais.Where(v => v.Value < valor).Select(v => v.Key).ToList(), textos.MaisSecoUmAno, textos.MaisSecoVariosAnos),
            Situacao.Acima => (faixa.ValoresAnuais.Where(v => v.Value > valor).Select(v => v.Key).ToList(), textos.MaisVerdeUmAno, textos.MaisVerdeVariosAnos),
            _ => ([], "", ""),
        };
        return anos.Count switch
        {
            0 => null,
            1 => Preencher(umAno, ("ano", anos[0])),
            _ => Preencher(varios, ("anos", anos.Count), ("total", faixa.AnosUsados)),
        };
    }

    private static string? FraseDesdeQuando(FrasesTipo textos, Situacao situacao, List<LeituraPonto> validas,
        Dictionary<int, FaixaMes> verde, LeituraPonto ultima)
    {
        if (!Seco(situacao)) return null;

        var atual = new DateOnly(ultima.Data.Year, ultima.Data.Month, 1);
        var inicio = atual;
        for (var mes = atual.AddMonths(-1); mes > atual.AddMonths(-12); mes = mes.AddMonths(-1))
        {
            var doMes = validas.Where(l => l.Data.Year == mes.Year && l.Data.Month == mes.Month).Select(l => l.Ndvi).ToList();
            // Mês sem foto boa (nublado) não quebra a sequência
            if (doMes.Count == 0) continue;
            if (!verde.TryGetValue(mes.Month, out var faixa) || Mediana(doMes) >= faixa.P25) break;
            inicio = mes;
        }
        return inicio == atual
            ? null
            : Preencher(textos.DesdeQuando, ("mes", Datas.MesPorExtenso(inicio.Year, inicio.Month, ultima.Data.Year)));
    }

    /// <summary>Capim seco em pé no normal do mês? Nulo quando não se aplica (caatinga) ou não há faixa.</summary>
    private static bool? TemReserva(TipoArea tipo, Dictionary<int, FaixaMes> capim, LeituraPonto ultima) =>
        tipo is (TipoArea.Pasto or TipoArea.Piquete) && capim.TryGetValue(ultima.Data.Month, out var faixa)
            ? ultima.Ndti >= faixa.P25
            : null;

    private string? FraseCapimSeco(Situacao situacao, bool? temReserva) => (Seco(situacao), temReserva) switch
    {
        (_, null) => null,
        (false, true) => frases.CapimSeco.VerdeComReserva,
        (true, true) => frases.CapimSeco.SecoComReserva,
        (true, false) => frases.CapimSeco.Rapado,
        (false, false) => frases.CapimSeco.Rebrota,
    };

    /// <summary>
    /// Ação do cartão e do resumo. Só a área mais seca que o normal pede ação: pasto rapado, pasto com
    /// capim seco em pé, pasto sem o dado do capim seco, ou caatinga com menos folha.
    /// </summary>
    private (string? Cartao, string? Resumo) FrasesAcao(AreaParaLeitura area, Situacao situacao, bool? temReserva)
    {
        if (!Seco(situacao)) return (null, null);
        var acao = area.Tipo switch
        {
            TipoArea.Caatinga => frases.Acao.CaatingaSeca,
            TipoArea.Pasto or TipoArea.Piquete => temReserva switch
            {
                true => frases.Acao.SecoComReserva,
                false => frases.Acao.Rapado,
                null => frases.Acao.SecoSemCapim,
            },
            _ => null,
        };
        return (acao?.Cartao, acao?.Resumo);
    }

    /// <summary>
    /// O verde de agora contra a mediana do mesmo mês no ano passado. "Melhor" quer dizer que o ano passado
    /// estava mais verde que agora.
    /// </summary>
    private static string? FraseAnoPassado(FrasesAnoPassado textos, FaixaMes faixa, LeituraPonto ultima)
    {
        if (!faixa.ValoresAnuais.TryGetValue(ultima.Data.Year - 1, out var anoPassado) || Math.Abs(anoPassado) < 0.01) return null;

        var diferenca = (ultima.Ndvi - anoPassado) / Math.Abs(anoPassado);
        return diferenca switch
        {
            _ when Math.Abs(diferenca) <= AnoPassadoParecido => textos.Parecido,
            < 0 when -diferenca > AnoPassadoBem => textos.BemMelhor,
            < 0 => textos.UmPoucoMelhor,
            _ when diferenca > AnoPassadoBem => textos.BemPior,
            _ => textos.UmPoucoPior,
        };
    }

    /// <summary>
    /// Régua dos anos: escala do menor ao maior valor entre os anos anteriores e o atual; faixa do normal
    /// de p25 a p75.
    /// </summary>
    private ReguaDosAnos Regua(FaixaMes faixa, LeituraPonto ultima, string mes)
    {
        var anos = faixa.ValoresAnuais.Where(v => v.Key < ultima.Data.Year).OrderBy(v => v.Key).ToList();
        var valores = anos.Select(v => v.Value).Append(ultima.Ndvi).ToList();
        var (menor, maior) = (valores.Min(), valores.Max());
        double Posicao(double valor) => maior - menor < 1e-9 ? 0.5 : Math.Clamp((valor - menor) / (maior - menor), 0, 1);

        var ano = ultima.Data.Year;
        var semFoto = AnosSemFoto(faixa, ano);
        var maisSecos = anos.Count(v => v.Value < ultima.Ndvi);
        var modelo = anos.All(v => v.Value > ultima.Ndvi) ? frases.Regua.MaisSecoQueTodos
            : anos.All(v => v.Value < ultima.Ndvi) ? frases.Regua.MaisVerdeQueTodos
            : frases.Regua.Entre;

        return new ReguaDosAnos(
            ano,
            Posicao(ultima.Ndvi),
            Posicao(faixa.P25),
            Posicao(faixa.P75),
            [.. anos.Select(v => new AnoNaRegua(v.Key, Posicao(v.Value)))],
            Preencher(frases.Regua.Normal, ("mes", mes)),
            Preencher(modelo, ("ano", ano), ("anos", maisSecos), ("total", anos.Count), ("mes", mes)))
        {
            AnosSemFoto = semFoto,
            FraseSemFoto = semFoto.Count == 0 ? null
                : Preencher(semFoto.Count == 1 ? frases.Regua.SemFotoUmAno : frases.Regua.SemFotoAnos, ("anos", ListaDeAnos(semFoto)), ("mes", mes)),
        };
    }

    /// <summary>"2024", "2022 e 2024", "2019, 2022 e 2024".</summary>
    public static string ListaDeAnos(IReadOnlyList<int> anos) =>
        anos.Count == 1 ? anos[0].ToString(System.Globalization.CultureInfo.InvariantCulture)
            : string.Join(", ", anos.Take(anos.Count - 1)) + " e " + anos[^1];

    /// <summary>Anos entre o primeiro do histórico e o anterior a <paramref name="ano"/> sem valor no mês (nenhuma foto boa).</summary>
    public static IReadOnlyList<int> AnosSemFoto(FaixaMes faixa, int ano) =>
        faixa.PrimeiroAno is { } primeiro
            ? [.. Enumerable.Range(primeiro, Math.Max(0, ano - primeiro)).Where(a => !faixa.ValoresAnuais.ContainsKey(a))]
            : [];

    private string? FraseRitmo(List<LeituraPonto> validas, Dictionary<int, FaixaMes> verde, LeituraPonto ultima)
    {
        var alvo = ultima.Data.AddDays(-DiasRitmo);
        var anterior = validas
            .Where(l => l.Data < ultima.Data && Math.Abs(l.Data.DayNumber - alvo.DayNumber) <= FolgaRitmoDias)
            .MinBy(l => Math.Abs(l.Data.DayNumber - alvo.DayNumber));
        if (anterior is null) return null;

        var normalHoje = MedianaNaData(verde, ultima.Data);
        var normalAntes = MedianaNaData(verde, anterior.Data);
        if (normalHoje is null || normalAntes is null) return null;

        // Normalizado para 45 dias, já que a foto de antes pode estar a 35 ou 55 dias
        var dias = (double)(ultima.Data.DayNumber - anterior.Data.DayNumber);
        var variacao = (ultima.Ndvi - anterior.Ndvi) * DiasRitmo / dias;
        var variacaoNormal = (normalHoje.Value - normalAntes.Value) * DiasRitmo / dias;
        var diferenca = variacao - variacaoNormal;

        // Ritmo de sempre (ou secando mais devagar) não vira frase: o cartão já diz se está abaixo do normal
        if (variacao >= MinimoVerdejar && diferenca >= ToleranciaRitmo) return frases.Ritmo.Verdejando;
        if (variacao < 0 && diferenca <= -ToleranciaRitmo) return frases.Ritmo.SecandoRapido;
        return null;
    }

    /// <summary>
    /// "Ano comum" numa data: medianas mensais da faixa normal no dia 15 de cada mês, ligadas em linha reta.
    /// </summary>
    internal static double? MedianaNaData(IReadOnlyDictionary<int, FaixaMes> faixas, DateOnly data)
    {
        var meio = new DateOnly(data.Year, data.Month, 15);
        var (antes, depois) = data.Day >= 15 ? (meio, meio.AddMonths(1)) : (meio.AddMonths(-1), meio);
        if (!faixas.TryGetValue(antes.Month, out var a) || !faixas.TryGetValue(depois.Month, out var b)) return null;
        var t = (double)(data.DayNumber - antes.DayNumber) / (depois.DayNumber - antes.DayNumber);
        return a.Mediana + (b.Mediana - a.Mediana) * t;
    }

    internal static double Mediana(IReadOnlyList<double> valores)
    {
        var ordenados = valores.Order().ToList();
        var meio = ordenados.Count / 2;
        return ordenados.Count % 2 == 1 ? ordenados[meio] : (ordenados[meio - 1] + ordenados[meio]) / 2;
    }
}
