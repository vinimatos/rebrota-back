using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>A leitura do cocho em grupos: limpo (sobe a comida), na meta (fica), sobrou (desce) e sobra alta (desce mais).</summary>
public enum LeituraCocho { Limpo, NaMeta, Sobrou, SobraAlta }

/// <summary>Por que a dieta não mudou no dia em que podia mudar: sobra no cocho ou fezes moles.</summary>
public enum MotivoEspera { Cocho, Fezes }

/// <summary>
/// O trato sugerido para um dia: o dia da engorda (1 = entrada), a fase da dieta, a fase que pode começar hoje (antes
/// da leitura), se mudou ou por que esperou, o peso planejado, o fator (a comida do dia sobre a do plano), a leitura em
/// grupo e a dieta conferida para o lote nesse dia (quanto vai de cada alimento).
/// </summary>
public sealed record SugestaoTrato(int Dia, FaseDieta Fase, FaseDieta? PodeMudarPara, bool Mudou, MotivoEspera? Espera, decimal PesoKg,
    decimal Fator, LeituraCocho? Leitura, bool Primeiro, ConferenciaDieta Dieta);

/// <summary>
/// O trato do dia, sem banco (documento: "Leitura de cocho" e "Adaptação à dieta"). A fase é a do último trato; quando
/// ela cumpre os dias do plano, a próxima só começa se o cocho mostrar pouca sobra (nota 0 ou 1) e as fezes não
/// estiverem moles (<c>fezes_nota_mole</c>). A quantidade é a da dieta da fase no peso planejado do dia, vezes o fator: o
/// do último trato, ajustado pela leitura do cocho (<c>ajuste_cocho_pct</c>: limpo sobe, sobra desce, sobra alta
/// (<c>cocho_nota_sobra_alta</c>) desce o dobro). No dia em que a dieta muda a comida não sobe. O primeiro trato é o do
/// plano.
/// </summary>
public static class ServicoTrato
{
    public const decimal FatorMinimo = 0.5m;
    public const decimal FatorMaximo = 1.5m;

    public static LeituraCocho Ler(int cochoNota, ParametrosConfinamento p) => cochoNota switch
    {
        <= 0 => LeituraCocho.Limpo,
        _ when cochoNota >= p.CochoNotaSobraAlta => LeituraCocho.SobraAlta,
        1 => LeituraCocho.NaMeta,
        _ => LeituraCocho.Sobrou,
    };

    public static bool FezesMoles(int fezesNota, ParametrosConfinamento p) => fezesNota <= p.FezesNotaMole;

    /// <summary>
    /// O trato sugerido para <paramref name="data"/>. <paramref name="historico"/>: os tratos da engorda (só contam os
    /// de antes do dia). Sem leitura (nulas), a sugestão é a da fase de agora sem ajuste, e <see cref="SugestaoTrato.PodeMudarPara"/>
    /// diz se a dieta pode mudar hoje. Com o <paramref name="ganho"/> medido nas pesagens, a comida segue o peso pesado.
    /// </summary>
    public static SugestaoTrato Sugerir(DadosCiclo ciclo, int cabecas, IReadOnlyList<FasePlanejada> fases, IReadOnlyList<Trato> historico,
        DateOnly data, int? cochoNota, int? fezesNota, ParametrosConfinamento p, GanhoDoCiclo? ganho = null)
    {
        var anteriores = historico.Where(t => t.Data < data).OrderBy(t => t.Data).ToList();
        var indice = 0;
        var diasCumpridos = 0;
        if (anteriores.Count > 0)
        {
            var ultima = anteriores[^1];
            indice = Math.Max(0, fases.ToList().FindIndex(f => f.Fase == ultima.Fase));
            // A fase começou no primeiro trato da sequência final com ela
            var inicio = ultima.Data;
            for (var i = anteriores.Count - 1; i >= 0 && anteriores[i].Fase == ultima.Fase; i--) inicio = anteriores[i].Data;
            diasCumpridos = data.DayNumber - inicio.DayNumber;
        }
        var atual = fases[indice];
        var proxima = atual.Dias is { } dias && diasCumpridos >= dias && indice + 1 < fases.Count ? fases[indice + 1] : null;

        LeituraCocho? leitura = cochoNota is { } nota ? Ler(nota, p) : null;
        var mudou = false;
        MotivoEspera? espera = null;
        if (proxima is not null && leitura is not null && fezesNota is { } fezes)
        {
            if (leitura is LeituraCocho.Sobrou or LeituraCocho.SobraAlta) espera = MotivoEspera.Cocho;
            else if (FezesMoles(fezes, p)) espera = MotivoEspera.Fezes;
            else mudou = true;
        }
        var fase = mudou ? proxima! : atual;

        var primeiro = anteriores.Count == 0;
        var anterior = primeiro ? 1m : anteriores[^1].Fator;
        var ajuste = p.AjusteCochoPct / 100m;
        var fator = primeiro ? 1m : anterior * leitura switch
        {
            LeituraCocho.Limpo => 1m + ajuste,
            LeituraCocho.Sobrou => 1m - ajuste,
            LeituraCocho.SobraAlta => 1m - 2m * ajuste,
            _ => 1m,
        };
        if (mudou) fator = Math.Min(fator, anterior);
        fator = Math.Round(Math.Clamp(fator, FatorMinimo, FatorMaximo), 3, MidpointRounding.AwayFromZero);

        var dia = data.DayNumber - ciclo.DataEntrada.DayNumber;
        // Depois de pesar, o peso medido (mais o ganho medido); antes, a curva do plano
        var peso = Math.Round(ganho?.PesoEm(data, ciclo.GmdKg) ?? ServicoProjecao.PesoNoDia(ciclo, fases, p, dia), 1, MidpointRounding.AwayFromZero);
        var dieta = ServicoDieta.Conferir(fase.Itens, peso, cabecas, p.Com(("cms_pct_pv", Consumo(ciclo, p) * fator)), ModoConferencia.Seguranca);
        return new(dia + 1, fase.Fase, leitura is null ? proxima?.Fase : null, mudou, espera, peso, fator, leitura, primeiro, dieta);
    }

    /// <summary>O consumo de matéria seca do ciclo (% do peso vivo): o do ciclo ou o parâmetro.</summary>
    public static decimal Consumo(DadosCiclo ciclo, ParametrosConfinamento p) => ciclo.ConsumoPctPv ?? p.CmsPctPv;

    /// <summary>
    /// O fator de um trato digitado: a matéria seca que foi para o lote sobre a do plano no dia (fator 1). Nulo: o plano
    /// não tem comida (sem conta).
    /// </summary>
    public static decimal? FatorDigitado(IReadOnlyList<ItemDoTrato> itens, IReadOnlyDictionary<long, AlimentoNaDieta> alimentos, decimal cmsKgCabecaPlano,
        int cabecas)
    {
        var planoLote = cmsKgCabecaPlano * cabecas;
        if (planoLote <= 0) return null;
        var ms = itens.Sum(i => alimentos.TryGetValue(i.IngredienteId, out var a) ? i.KgMnLote * a.Composicao.MsPct / 100m : 0m);
        return Math.Round(ms / planoLote, 3, MidpointRounding.AwayFromZero);
    }

    /// <summary>Os itens sugeridos para gravar: o que vai para o lote no dia, em kg com uma casa.</summary>
    public static IReadOnlyList<ItemDoTrato> Itens(SugestaoTrato sugestao) =>
        [.. sugestao.Dieta.Itens.Select(i => new ItemDoTrato(i.Item.Alimento.Id, Math.Round(i.KgMnLote, 1, MidpointRounding.AwayFromZero)))];

    /// <summary>
    /// O trato em palavras do produtor: "Hoje coloque … por cabeça.", o lote no dia, cada trato, e por que a comida subiu,
    /// desceu, mudou ou esperou.
    /// </summary>
    public static IReadOnlyList<string> NoCocho(SugestaoTrato s, ParametrosConfinamento p, FrasesConfinamento t)
    {
        var linhas = new List<string>
        {
            Frases.Preencher(t.TratoHoje, ("lista", ServicoDieta.Lista(s.Dieta.Itens.Select(i => (i.Item.Alimento.Nome, i.KgMn)), t))),
        };
        if (s.Dieta.Cabecas > 1)
            linhas.Add(Frases.Preencher(t.TratoLote, ("cabecas", ServicoCurral.Cabecas(s.Dieta.Cabecas, t)),
                ("lista", ServicoDieta.Lista(s.Dieta.Itens.Select(i => (i.Item.Alimento.Nome, i.KgMnLote)), t))));
        var tratos = (int)Math.Round(p.TratosPorDia, MidpointRounding.AwayFromZero);
        if (tratos > 1)
            linhas.Add(Frases.Preencher(t.TratoPorTrato, ("n", tratos),
                ("lista", ServicoDieta.Lista(s.Dieta.Itens.Select(i => (i.Item.Alimento.Nome, i.KgMnLote / tratos)), t))));
        if (s.Mudou) linhas.Add(Frases.Preencher(t.TratoMudou, ("etapa", s.Fase.Nome())));
        if (s.Primeiro) linhas.Add(t.TratoPrimeiro);
        else if (s.Leitura is { } leitura)
            linhas.Add(leitura switch
            {
                LeituraCocho.Limpo => t.TratoLimpo,
                LeituraCocho.NaMeta => t.TratoMeta,
                LeituraCocho.Sobrou => t.TratoSobrou,
                _ => t.TratoSobraAlta,
            });
        if (s.Espera is { } espera) linhas.Add(espera == MotivoEspera.Cocho ? t.TratoEsperaCocho : t.TratoEsperaFezes);
        if (s.PodeMudarPara is { } proxima) linhas.Add(Frases.Preencher(t.TratoPodeMudar, ("etapa", proxima.Nome())));
        return linhas;
    }

    /// <summary>
    /// Os alertas da rotina, do trato mais novo para trás: sobra alta ou fezes moles por <c>sinal_dias_seguidos</c>
    /// tratos seguidos, o bebedouro sujo e os doentes do último trato.
    /// </summary>
    public static IReadOnlyList<string> Alertas(IReadOnlyList<LeituraDoTrato> leiturasEmOrdem, ParametrosConfinamento p, FrasesConfinamento t)
    {
        var alertas = new List<string>();
        if (leiturasEmOrdem.Count == 0) return alertas;
        int Seguidos(Func<LeituraDoTrato, bool> sinal)
        {
            var n = 0;
            for (var i = leiturasEmOrdem.Count - 1; i >= 0 && sinal(leiturasEmOrdem[i]); i--) n++;
            return n;
        }
        var minimo = Math.Max(1, (int)Math.Round(p.SinalDiasSeguidos, MidpointRounding.AwayFromZero));
        var sobra = Seguidos(l => Ler(l.CochoNota, p) == LeituraCocho.SobraAlta);
        if (sobra >= minimo) alertas.Add(Frases.Preencher(t.TratoAlertaSobra, ("n", sobra)));
        var fezes = Seguidos(l => FezesMoles(l.FezesNota, p));
        if (fezes >= minimo) alertas.Add(Frases.Preencher(t.TratoAlertaFezes, ("n", fezes)));
        var ultima = leiturasEmOrdem[^1];
        if (!ultima.BebedouroLimpo) alertas.Add(t.TratoBebedouro);
        if (ultima.Doentes > 0) alertas.Add(t.TratoDoentes);
        return alertas;
    }

    /// <summary>
    /// Os erros do formulário do trato (campo → mensagem). <paramref name="kg"/>: as quantidades digitadas (vazia: deu o
    /// que o app falou).
    /// </summary>
    public static IReadOnlyDictionary<string, string> Validar(DateOnly? data, DateOnly entrada, DateOnly hoje, int? cochoNota, int? fezesNota,
        int? doentes, int cabecas, bool? bebedouroLimpo, decimal? sobraKg, IReadOnlyDictionary<long, decimal?> kg)
    {
        var erros = new Dictionary<string, string>();
        if (data is null) erros["Data"] = "Informe o dia do trato.";
        else if (data > hoje) erros["Data"] = "O dia do trato não pode ser depois de hoje.";
        else if (data < entrada) erros["Data"] = "O dia do trato não pode ser antes da entrada do gado.";
        if (cochoNota is null or < 0 or > 4) erros["Cocho"] = "Marque como estava o cocho.";
        if (fezesNota is null or < 1 or > 5) erros["Fezes"] = "Marque como estão as fezes.";
        if (doentes is < 0 || doentes > cabecas) erros["Doentes"] = $"Use de 0 a {Numeros.Inteiro(cabecas)}.";
        if (bebedouroLimpo is null) erros["Bebedouro"] = "Marque se o bebedouro estava limpo.";
        if (sobraKg is < 0 or > 1_000_000m) erros["Sobra"] = "Use de 0 a 1.000.000 kg.";
        foreach (var (id, valor) in kg)
            if (valor is < 0 or > 10_000_000m) erros[$"Kg[{id}]"] = "Use de 0 a 10.000.000 kg.";
        if (kg.Count > 0 && kg.Values.All(v => v is null or 0)) erros["Kg"] = "Preencha quanto foi de pelo menos um alimento.";
        return erros;
    }
}
