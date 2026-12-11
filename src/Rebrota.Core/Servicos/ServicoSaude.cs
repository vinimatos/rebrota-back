using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Saúde do rebanho, sem banco e sem tela: confere o que foi digitado, monta o calendário sanitário (as próximas
/// doses), a validade dos remédios guardados, o lote perdendo peso e os pontos de "O que merece sua atenção?".
/// Registra e lembra; não diagnostica nem indica remédio.
/// </summary>
public sealed class ServicoSaude(Frases frases)
{
    public ServicoSaude() : this(Frases.Padrao) { }

    /// <summary>Dose marcada para daqui a tantos dias (ou menos) já aparece como "nesta semana".</summary>
    public const int DiasDaSemana = 7;
    /// <summary>Remédio que vence em tantos dias (ou menos): "vence em breve".</summary>
    public const int DiasVencendo = 30;
    public const int TamanhoProduto = 80;
    public const int TamanhoDose = 60;
    public const int TamanhoObservacao = 500;

    private FrasesSaude Textos => frases.Saude;

    /// <summary>O registro de saúde. Erros por campo ("Tipo", "Produto", "Dose", "Animais", "Custo", "Data", "ProximaDose", "Observacao").</summary>
    /// <param name="animaisNoLote">Quantos animais o lote tem hoje (a morte não pode passar disso).</param>
    public static Dictionary<string, string> Validar(TipoSaude? tipo, string? produto, string? dose, decimal? animais, decimal? custo,
        DateOnly? data, DateOnly? proximaDose, string? observacao, int animaisNoLote, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (tipo is null) erros["Tipo"] = "Escolha o que foi feito ou visto.";
        if (tipo is TipoSaude.Vacina or TipoSaude.Vermifugo or TipoSaude.Tratamento && string.IsNullOrWhiteSpace(produto))
            erros["Produto"] = tipo == TipoSaude.Vacina ? "Informe qual vacina." : tipo == TipoSaude.Vermifugo ? "Informe qual vermífugo." : "Informe qual remédio.";
        else if (tipo == TipoSaude.Doenca && string.IsNullOrWhiteSpace(produto))
            erros["Produto"] = "Conte o que foi visto, ex.: diarreia, manqueira, tosse.";
        else if (produto?.Trim().Length > TamanhoProduto)
            erros["Produto"] = $"Use até {TamanhoProduto} letras.";
        if (dose?.Trim().Length > TamanhoDose) erros["Dose"] = $"Use até {TamanhoDose} letras.";
        if (animais is not null && (animais != Math.Floor(animais.Value) || animais < 1))
            erros["Animais"] = "Informe quantos animais, só com números.";
        else if (tipo == TipoSaude.Morte && animais is null)
            erros["Animais"] = "Informe quantos animais morreram.";
        else if (animais > animaisNoLote)
            erros["Animais"] = $"O lote tem {Numeros.Inteiro(animaisNoLote)} animais: informe no máximo esse número.";
        if (custo is < 0 or > 100_000_000) erros["Custo"] = "Informe o valor em reais, ex.: 350.";
        if (data is null) erros["Data"] = "Informe o dia.";
        else if (data > hoje) erros["Data"] = "O dia não pode ser depois de hoje.";
        if (proximaDose is not null && tipo == TipoSaude.Morte) erros["ProximaDose"] = "Morte não tem próxima dose.";
        else if (proximaDose is not null && data is not null && proximaDose <= data)
            erros["ProximaDose"] = "A próxima dose tem de ser depois do dia desta.";
        if (observacao?.Length > TamanhoObservacao) erros["Observacao"] = $"Use até {TamanhoObservacao} letras.";
        return erros;
    }

    /// <summary>A carência da bula vai até um ano.</summary>
    public const int CarenciaMaxima = 365;

    /// <summary>Os dias de carência (opcional): inteiro de 1 a 365, só na vacina, no vermífugo e no remédio. Erro em "Carencia".</summary>
    public static Dictionary<string, string> ValidarCarencia(TipoSaude? tipo, decimal? dias)
    {
        var erros = new Dictionary<string, string>();
        if (dias is null) return erros;
        if (dias != Math.Floor(dias.Value) || dias < 1 || dias > CarenciaMaxima)
            erros["Carencia"] = $"Informe os dias da bula, de 1 a {CarenciaMaxima}.";
        else if (tipo is not (TipoSaude.Vacina or TipoSaude.Vermifugo or TipoSaude.Tratamento))
            erros["Carencia"] = "A carência vale para vacina, vermífugo ou remédio.";
        return erros;
    }

    /// <summary>
    /// A carência em aberto do lote no dia (documento: "bloquear ou alertar a venda de animal com carência em aberto"):
    /// o registro dado até esse dia que libera o abate mais tarde. Nulo: pode ir para o abate. Sem saber quais animais
    /// tomaram, vale para o lote todo.
    /// </summary>
    public static EventoSaude? CarenciaAberta(IEnumerable<EventoSaude> eventos, Guid loteId, DateOnly dia) =>
        eventos.Where(e => e.LoteId == loteId && e.Data <= dia && e.LiberaEm > dia).OrderByDescending(e => e.LiberaEm).ThenByDescending(e => e.Id)
            .FirstOrDefault();

    /// <summary>O remédio guardado. Erros por campo ("Nome", "Quantidade", "Validade").</summary>
    public static Dictionary<string, string> ValidarRemedio(string? nome, string? quantidade, DateOnly? validade, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(nome)) erros["Nome"] = "Informe o nome do remédio ou da vacina.";
        else if (nome.Trim().Length > TamanhoProduto) erros["Nome"] = $"Use até {TamanhoProduto} letras.";
        if (quantidade?.Trim().Length > TamanhoDose) erros["Quantidade"] = $"Use até {TamanhoDose} letras.";
        if (validade is { } v && v < hoje.AddYears(-5)) erros["Validade"] = "Confira a data de validade.";
        return erros;
    }

    /// <summary>
    /// O calendário sanitário: as doses marcadas que ainda não foram dadas, da mais atrasada para a mais distante. Uma
    /// dose conta como dada quando o mesmo lote recebe depois o mesmo tipo com o mesmo produto.
    /// </summary>
    public static IReadOnlyList<DoseMarcada> Doses(IReadOnlyList<EventoSaude> eventos, DateOnly hoje) =>
        [.. eventos.Where(e => e.ProximaDose is not null)
            .Where(e => !eventos.Any(d => d.LoteId == e.LoteId && d.Tipo == e.Tipo && d.Data > e.Data && d.Id != e.Id
                && string.Equals(d.Produto?.Trim(), e.Produto?.Trim(), StringComparison.OrdinalIgnoreCase)))
            .Select(e => new DoseMarcada(e, e.ProximaDose!.Value,
                e.ProximaDose < hoje ? SituacaoDose.Atrasada
                : e.ProximaDose!.Value.DayNumber - hoje.DayNumber <= DiasDaSemana ? SituacaoDose.EstaSemana
                : SituacaoDose.Agendada))
            .OrderBy(d => d.Quando)];

    public static SituacaoValidade Validade(Remedio r, DateOnly hoje) => r.Validade switch
    {
        null => SituacaoValidade.SemValidade,
        { } v when v < hoje => SituacaoValidade.Vencido,
        { } v when v.DayNumber - hoje.DayNumber <= DiasVencendo => SituacaoValidade.Vencendo,
        _ => SituacaoValidade.NoPrazo,
    };

    /// <summary>
    /// O lote perdeu peso nas duas últimas pesagens (a última menor que a anterior, e a anterior menor que a de antes).
    /// Devolve a data da última pesagem; nulo quando não perdeu ou tem menos de três pesagens.
    /// </summary>
    public static DateOnly? PerdendoPeso(IEnumerable<Pesagem> pesagens)
    {
        var ultimas = pesagens.OrderBy(p => p.Data).ThenBy(p => p.Id).TakeLast(3).ToList();
        return ultimas.Count == 3 && ultimas[2].PesoMedioKg < ultimas[1].PesoMedioKg && ultimas[1].PesoMedioKg < ultimas[0].PesoMedioKg
            ? ultimas[2].Data : null;
    }

    /// <summary>Os pontos de atenção da saúde: dose atrasada ou desta semana, remédio vencido ou vencendo, lote perdendo peso.</summary>
    /// <param name="perdendoPeso">Lotes que perderam peso nas duas últimas pesagens: id, nome e o dia da última.</param>
    public IReadOnlyList<PontoDeAtencao> Pontos(IReadOnlyList<EventoSaude> eventos, IReadOnlyList<Remedio> remedios,
        IReadOnlyList<(Guid LoteId, string Lote, DateOnly Data)> perdendoPeso, DateOnly hoje)
    {
        var pontos = new List<PontoDeAtencao>();
        foreach (var d in Doses(eventos, hoje).Where(d => d.Situacao != SituacaoDose.Agendada))
        {
            var atrasada = d.Situacao == SituacaoDose.Atrasada;
            pontos.Add(new(RecursoAtencao.Saude, atrasada ? 3 : 2, d.Evento.LoteId, d.Evento.LoteNome,
                atrasada ? Textos.DoseAtrasadaRotulo : Textos.DoseSemanaRotulo,
                Preencher(atrasada ? Textos.DoseAtrasada : Textos.DoseSemana, ("dose", d.Evento.NaTela()), ("data", Datas.PorExtenso(d.Quando, hoje))),
                Textos.PorQueDose, Textos.ConferirDose, d.Evento.Data, OrigemDado.Produtor));
        }
        foreach (var r in remedios)
        {
            var validade = Validade(r, hoje);
            if (validade is not (SituacaoValidade.Vencido or SituacaoValidade.Vencendo)) continue;
            var vencido = validade == SituacaoValidade.Vencido;
            pontos.Add(new(RecursoAtencao.Saude, vencido ? 2 : 1, Guid.Empty, r.Nome,
                vencido ? Textos.RemedioVencidoRotulo : Textos.RemedioVencendoRotulo,
                Preencher(vencido ? Textos.RemedioVencido : Textos.RemedioVencendo, ("remedio", r.Nome), ("data", Datas.PorExtenso(r.Validade!.Value, hoje))),
                Textos.PorQueRemedio, Textos.ConferirRemedio, null, OrigemDado.Produtor));
        }
        foreach (var (loteId, lote, data) in perdendoPeso)
            pontos.Add(new(RecursoAtencao.Rebanho, 3, loteId, lote, Textos.PesoRotulo,
                Preencher(Textos.Peso, ("data", Datas.PorExtenso(data, hoje))), Textos.PorQuePeso, Textos.ConferirPeso, data, OrigemDado.Produtor));
        return pontos;
    }

    /// <summary>
    /// O custo dos registros de saúde como despesas do relatório financeiro (lote, dia e valor). Não são gravados como
    /// despesa: o relatório soma os dois sem lançar duas vezes. O veterinário entra como mão de obra; o resto, remédios
    /// e vacinas. O número fica negativo para não se confundir com o de uma despesa lançada.
    /// </summary>
    public static IEnumerable<Despesa> ComoDespesas(IEnumerable<EventoSaude> eventos) =>
        eventos.Where(e => e.Custo is > 0).Select(e => new Despesa(-e.Id,
            e.Tipo == TipoSaude.Veterinario ? CategoriaDespesa.MaoDeObra : CategoriaDespesa.Medicamentos,
            e.NaTela(), e.Custo!.Value, e.Data, e.LoteId, e.LoteNome));
}
