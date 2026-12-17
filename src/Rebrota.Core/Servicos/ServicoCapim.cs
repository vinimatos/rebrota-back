using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// A medida do capim do pasto e o corte de 1 m², sem banco e sem tela. A medida usa a escala única (<see cref="AlturaCapim"/>,
/// com a cobertura e o estado) e também vira a medida da lotação (<see cref="ServicoCapimPelaAltura"/>); com os cortes,
/// serve para calibrar mais tarde quantos dias o pasto aguenta. Medir quando o lote entra e a cada 15 dias.
/// </summary>
public sealed class ServicoCapim(Frases frases)
{
    public const int IntervaloDias = 15;
    public const decimal PesoMaximoKg = 20m;
    public const int TamanhoMaximoObservacao = 300;

    private FrasesCapim Textos => frases.Capim;

    /// <summary>
    /// Está na hora de medir? Sim quando há lote no pasto e não houve medida desde que ele entrou, ou quando a
    /// última tem <see cref="IntervaloDias"/> dias ou mais. Sem lote, só lembra a última medida (se houver).
    /// </summary>
    /// <param name="entradaDoLote">Quando o lote mais antigo do pasto entrou (nulo: pasto sem gado).</param>
    public LembreteCapim? Lembrete(IReadOnlyList<MedidaCapim> medidas, DateOnly? entradaDoLote, DateOnly hoje)
    {
        var ultima = medidas.OrderByDescending(m => m.Data).ThenByDescending(m => m.Id).FirstOrDefault();
        if (entradaDoLote is { } entrada)
        {
            if (ultima is null || ultima.Data < entrada)
                return new(true, Preencher(Textos.LoteEntrou, ("data", Datas.PorExtenso(entrada, hoje))));
            if (hoje.DayNumber - ultima.Data.DayNumber >= IntervaloDias)
                return new(true, Preencher(Textos.MedirDeNovo, ("data", Datas.PorExtenso(ultima.Data, hoje)), ("dias", IntervaloDias)));
        }
        if (ultima is null) return null;
        var proxima = ultima.Data.AddDays(IntervaloDias);
        return new(false, entradaDoLote is null
            ? Preencher(Textos.Ultima, ("altura", Textos.Altura(ultima.Altura).ToLowerInvariant()), ("data", Datas.PorExtenso(ultima.Data, hoje)))
            : Preencher(Textos.UltimaComProxima, ("altura", Textos.Altura(ultima.Altura).ToLowerInvariant()), ("data", Datas.PorExtenso(ultima.Data, hoje)),
                ("proxima", Datas.PorExtenso(proxima, hoje))));
    }

    /// <summary>Cortes mais velhos que isso não dizem como o pasto está hoje.</summary>
    public const int DiasDoCorteRecente = 30;
    /// <summary>A altura e o corte valem como par quando foram feitos com até esses dias de diferença.</summary>
    public const int DiasDoPar = 3;
    /// <summary>Cortes por altura antes de mostrar a média daquela altura (menos que isso é acaso).</summary>
    public const int MinimoPorAltura = 3;

    /// <summary>O capim verde dos cortes dos últimos <see cref="DiasDoCorteRecente"/> dias; nulo sem corte recente.</summary>
    public static CapimMedido? Medido(IReadOnlyList<CorteCapim> cortes, DateOnly hoje)
    {
        var recentes = cortes.Where(c => c.Data <= hoje && hoje.DayNumber - c.Data.DayNumber <= DiasDoCorteRecente).ToList();
        if (recentes.Count == 0) return null;
        return new(recentes.Count, Math.Round(recentes.Average(c => c.PesoKg), 3), recentes.Min(c => c.PesoKg), recentes.Max(c => c.PesoKg),
            recentes.Min(c => c.Data), recentes.Max(c => c.Data));
    }

    /// <summary>
    /// Cada altura com pelo menos <see cref="MinimoPorAltura"/> cortes feitos junto de uma medida dela (até
    /// <see cref="DiasDoPar"/> dias de diferença; vale a medida mais perto do dia do corte): a média de capim verde.
    /// É o começo da calibração altura → capim deste pasto.
    /// </summary>
    public static IReadOnlyList<CapimPorAltura> PorAltura(IReadOnlyList<MedidaCapim> medidas, IReadOnlyList<CorteCapim> cortes) =>
        [.. cortes.Select(c => (Corte: c, Medida: medidas.Where(m => Math.Abs(m.Data.DayNumber - c.Data.DayNumber) <= DiasDoPar)
                .OrderBy(m => Math.Abs(m.Data.DayNumber - c.Data.DayNumber)).ThenByDescending(m => m.Id).FirstOrDefault()))
            .Where(x => x.Medida is not null)
            .GroupBy(x => x.Medida!.Altura)
            .Where(g => g.Count() >= MinimoPorAltura)
            .OrderBy(g => g.Key)
            .Select(g => new CapimPorAltura(g.Key, g.Count(), Math.Round(g.Average(x => x.Corte.PesoKg), 2)))];

    /// <summary>As frases do capim medido: por tarefa e por hectare, e a de cada altura calibrada.</summary>
    public IReadOnlyList<string> Frases(CapimMedido? medido, IReadOnlyList<CapimPorAltura> porAltura, DateOnly hoje)
    {
        var lista = new List<string>();
        if (medido is { } m)
        {
            string Toneladas(decimal kgM2, decimal m2) => Numeros.UmaCasa(Math.Round(kgM2 * m2 / 1000m, 1));
            lista.Add(Preencher(m.Cortes == 1 ? Textos.MedidoUm : Textos.Medido,
                ("data", Datas.PorExtenso(m.Ate, hoje)), ("desde", Datas.PorExtenso(m.Desde, hoje)), ("cortes", m.Cortes),
                ("tarefa", Toneladas(m.MediaKgM2, Tarefas.MetrosQuadrados)), ("hectare", Toneladas(m.MediaKgM2, 10_000m)),
                ("de", Toneladas(m.MenorKgM2, Tarefas.MetrosQuadrados)), ("ate", Toneladas(m.MaiorKgM2, Tarefas.MetrosQuadrados))));
            lista.Add(Textos.NaoEhDias);
        }
        if (porAltura.Count > 0)
            lista.Add(Preencher(Textos.PorAltura, ("lista", string.Join("; ", porAltura.Select(a =>
                Preencher(Textos.PorAlturaItem, ("altura", Textos.Altura(a.Altura).ToLowerInvariant()), ("kg", Numeros.UmaCasa(a.MediaKgM2)), ("cortes", a.Cortes)))))));
        return lista;
    }

    // Capim seco a partir do corte ----------------------------------------------------------------------------------

    /// <summary>A amostra mais pesada que se aceita, em gramas (o mesmo limite do corte: 20 kg).</summary>
    public const decimal AmostraMaximaG = PesoMaximoKg * 1000m;

    /// <summary>
    /// Quilos de capim seco por hectare de um corte de 1 m² (gramas por metro quadrado × 10 = quilos por hectare):
    /// a) com o metro quadrado seco: peso seco × 10; b) com a amostra: peso verde do m² × (amostra seca ÷ amostra verde) × 10.
    /// Sem o peso seco, nulo: não se converte (nenhum fator inventado).
    /// </summary>
    /// <param name="pesoVerdeKg">O peso verde do metro quadrado, em kg (como o corte é gravado).</param>
    public static decimal? KgSecoPorHectare(decimal pesoVerdeKg, decimal? secoM2G, decimal? amostraVerdeG, decimal? amostraSecaG)
    {
        if (secoM2G is { } seco && seco > 0) return seco * 10m;
        if (amostraVerdeG is { } verde && verde > 0 && amostraSecaG is { } seca && seca > 0 && pesoVerdeKg > 0)
            return pesoVerdeKg * 1000m * (seca / verde) * 10m;
        return null;
    }

    public static decimal? KgSecoPorHectare(CorteCapim corte) => KgSecoPorHectare(corte.PesoKg, corte.SecoM2G, corte.AmostraVerdeG, corte.AmostraSecaG);

    /// <summary>Quilos por hectare em quilos por tarefa (a tarefa tem <see cref="Tarefas.MetrosQuadrados"/> m²), com uma casa.</summary>
    public static decimal KgPorTarefa(decimal kgPorHectare) => Math.Round(kgPorHectare * Tarefas.MetrosQuadrados / 10_000m, 1);

    /// <summary>
    /// O capim seco pelos cortes de um dia: o dia escolhido ou, sem ele, o mais recente (até <see cref="DiasDoCorteRecente"/>
    /// dias) que tem corte com peso seco. Mais de um corte no mesmo dia: a média, com quantos entraram. Nulo sem corte com
    /// peso seco.
    /// </summary>
    public static CapimSecoDoCorte? SecoDoCorte(IReadOnlyList<CorteCapim> cortes, DateOnly hoje, DateOnly? dia = null)
    {
        var data = dia ?? cortes.Where(c => c.Data <= hoje && hoje.DayNumber - c.Data.DayNumber <= DiasDoCorteRecente && KgSecoPorHectare(c) is not null)
            .Select(c => (DateOnly?)c.Data).Max();
        if (data is not { } d) return null;
        var doDia = cortes.Where(c => c.Data == d).ToList();
        var convertidos = doDia.Select(KgSecoPorHectare).OfType<decimal>().ToList();
        if (convertidos.Count == 0) return null;
        var media = convertidos.Average();
        return new(d, convertidos.Count, Math.Round(media, 0), KgPorTarefa(media), doDia.Count - convertidos.Count);
    }

    /// <summary>
    /// O bloco do capim seco pelo corte, ao lado da medida que a conta usa hoje. O resultado só vira a medida do pasto
    /// quando a pessoa confirma; não dá para usar quando ele já é a medida, ou quando a medida em uso é mais nova.
    /// </summary>
    public QuadroCapimSeco Quadro(CapimSecoDoCorte seco, MedidaEmUso? emUso, DateOnly hoje)
    {
        var linhas = new List<string>
        {
            Preencher(Textos.SecoResultado, ("data", Datas.PorExtenso(seco.Data, hoje)), ("tarefa", Numeros.Kg(seco.KgPorTarefa)),
                ("hectare", Numeros.Kg(seco.KgPorHectare))),
            seco.Cortes == 1 ? Textos.SecoUm : Preencher(Textos.SecoMedia, ("cortes", seco.Cortes)),
        };
        if (seco.SemPesoSeco > 0)
            linhas.Add(seco.SemPesoSeco == 1 ? Textos.SecoForaUm : Preencher(Textos.SecoFora, ("n", seco.SemPesoSeco)));
        linhas.Add(emUso is { } m ? FraseEmUso(m, hoje) : Textos.SecoSemMedida);

        if (emUso is { } atual && atual.DoCorte && atual.Data == seco.Data && atual.KgPorTarefa == seco.KgPorTarefa)
            return new(seco, linhas, false, Textos.SecoJaEmUso);
        if (emUso is { } nova && nova.Data > seco.Data)
            return new(seco, linhas, false, Textos.SecoMaisNova);
        return new(seco, linhas, true, null);
    }

    /// <summary>A medida que a conta usa hoje, com a origem: informada à mão ou do corte.</summary>
    public string FraseEmUso(MedidaEmUso m, DateOnly hoje) => m.DoCorte
        ? Preencher(Textos.SecoEmUsoCorte, ("kg", Numeros.Kg(m.KgPorTarefa)), ("data", Datas.PorExtenso(m.Data, hoje)))
        : Preencher(Textos.SecoEmUsoMao, ("kg", Numeros.Kg(m.KgPorTarefa)), ("data", Datas.PorExtenso(m.Data, hoje)));

    /// <summary>
    /// O peso seco do corte, opcional, em gramas ("160" ou "160,5"). Uma de duas formas: o metro quadrado seco, ou a
    /// amostra verde e seca. Todo peso maior que zero, o seco nunca maior que o verde, e a amostra com os dois pesos.
    /// Devolve os valores lidos (uma casa) e o erro por campo ("SecoM2", "AmostraVerde", "AmostraSeca").
    /// </summary>
    /// <param name="pesoVerdeKg">O peso verde do metro quadrado (kg), já validado; nulo quando está com erro.</param>
    public (PesoSecoDoCorte Peso, Dictionary<string, string> Erros) LerPesoSeco(decimal? pesoVerdeKg, string? secoM2, string? amostraVerde, string? amostraSeca)
    {
        var erros = new Dictionary<string, string>();
        decimal? Ler(string campo, string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            if (Numeros.Ler(texto) is { } valor && valor > 0) return Math.Round(valor, 1);
            erros[campo] = Textos.ErroGramas;
            return null;
        }
        var seco = Ler("SecoM2", secoM2);
        var verde = Ler("AmostraVerde", amostraVerde);
        var seca = Ler("AmostraSeca", amostraSeca);

        var temAmostra = !string.IsNullOrWhiteSpace(amostraVerde) || !string.IsNullOrWhiteSpace(amostraSeca);
        if (!string.IsNullOrWhiteSpace(secoM2) && temAmostra)
            erros.TryAdd("SecoM2", Textos.ErroDuasFormas);
        if (seco is { } s && pesoVerdeKg is { } verdeKg && s > verdeKg * 1000m)
            erros["SecoM2"] = Preencher(Textos.ErroSecoMaiorQueVerde, ("gramas", Numeros.UmaCasa(verdeKg * 1000m)));
        if (!string.IsNullOrWhiteSpace(amostraSeca) && string.IsNullOrWhiteSpace(amostraVerde))
            erros["AmostraVerde"] = Textos.ErroFaltaAmostraVerde;
        if (!string.IsNullOrWhiteSpace(amostraVerde) && string.IsNullOrWhiteSpace(amostraSeca))
            erros["AmostraSeca"] = Textos.ErroFaltaAmostraSeca;
        if (verde is > AmostraMaximaG)
            erros["AmostraVerde"] = Preencher(Textos.ErroAmostraGrande, ("gramas", Numeros.UmaCasa(AmostraMaximaG)));
        if (verde is { } v && seca is { } sa && sa > v)
            erros["AmostraSeca"] = Textos.ErroAmostraSecaMaior;
        return (new(seco, verde, seca), erros);
    }

    /// <summary>O corte de 1 m²: dia, peso em kg ("1,2" ou "0,850") e observação. Devolve o erro por campo ("Data", "Peso", "Observacao").</summary>
    public static Dictionary<string, string> ValidarCorte(decimal? pesoKg, DateOnly? data, string? observacao, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (data is null) erros["Data"] = "Informe o dia do corte.";
        else if (data > hoje) erros["Data"] = "O corte não pode ser depois de hoje.";
        if (pesoKg is null or <= 0) erros["Peso"] = "Informe o peso do capim cortado, em kg, ex.: 1,2.";
        else if (pesoKg > PesoMaximoKg) erros["Peso"] = $"Confira o peso: num quadrado de 1 metro por 1 metro, até {PesoMaximoKg:0} kg.";
        if (observacao is { Length: > TamanhoMaximoObservacao }) erros["Observacao"] = $"A observação pode ter até {TamanhoMaximoObservacao} letras.";
        return erros;
    }
}
