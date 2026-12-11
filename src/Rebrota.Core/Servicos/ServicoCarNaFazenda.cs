using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Um assunto do relatório na fazenda: o título, o que se viu em uma frase, o nível (o selo tem texto) e os detalhes.</summary>
public sealed record ItemCarNaFazenda(string Titulo, string Texto, NivelSumario Nivel, IReadOnlyList<string> Detalhes, string? Nota = null);

/// <summary>O relatório do CAR como o produtor vê na fazenda: sem siglas, área em tarefas e datas por extenso.</summary>
public sealed record RelatorioCarNaFazenda(
    string Codigo,
    string? Municipio,
    string Situacao,
    string Tamanho,
    string DadosDe,
    IReadOnlyList<ItemCarNaFazenda> Itens,
    string? Faltou,
    IReadOnlyList<string> OQueFazer,
    IReadOnlyList<string> Fontes);

/// <summary>O cartão da Visão geral quando o relatório aceito mostra o que trava o crédito rural.</summary>
public sealed record AlertaCarNaFazenda(string Titulo, string Texto);

/// <summary>
/// O relatório da consulta por CAR em linguagem de campo, para a fazenda que aceitou (fase 2). Função pura: recebe o
/// relatório montado (<see cref="ServicoConsultaCar.Montar"/>) e "hoje"; os textos vêm de <c>carNaFazenda</c> no arquivo
/// de frases. As fontes citadas são as mesmas do relatório do profissional (a licença do INPE exige a citação).
/// </summary>
public sealed class ServicoCarNaFazenda(Frases frases)
{
    private readonly FrasesCarNaFazenda _t = frases.CarNaFazenda;
    private readonly FrasesConsultaCar _p = frases.ConsultaCar;

    public FrasesCarNaFazenda Textos => _t;

    public RelatorioCarNaFazenda Montar(RelatorioCar r, DateOnly hoje)
    {
        var c = r.Consulta;
        var dia = HorarioOficial.Dia(c.ConsultadoEm);
        var itens = new List<ItemCarNaFazenda>();
        var faltou = new List<string>();

        // Mata tirada: depois do marco primeiro, que é o que pesa no crédito. Com os avisos de mata tirada (alertas do
        // MapBiomas), o depois do marco junta as duas fontes; "nenhum trecho" só com as duas respondendo
        var alertasOk = c.SituacaoAlertas == SituacaoFonte.Ok;
        if (c.SituacaoProdes == SituacaoFonte.Ok || alertasOk || r.AlertasDepois > 0)
        {
            var nada = c.SituacaoProdes == SituacaoFonte.Ok && (c.SituacaoAlertas is null || alertasOk);
            if (r.TrechosDepoisDoMarco > 0)
                itens.Add(new(_t.MataDepoisTitulo, Frases.Preencher(_t.MataDepois, ("trechos", Trechos(r.TrechosDepoisDoMarco)), ("area", Area(r.AreaDepoisDoMarcoHa))),
                    NivelSumario.Alerta, [.. PorAno(r.PorAno.Where(a => a.DepoisDoMarco)), .. AvisosPorAno(r.Alertas.Where(ServicoConsultaCar.DepoisDoMarco))],
                    _t.MataNota));
            else if (nada)
                itens.Add(new(_t.MataDepoisTitulo, _t.MataDepoisNada, NivelSumario.Ok, []));
        }
        if (c.SituacaoAlertas is not (null or SituacaoFonte.Ok)) faltou.Add(_t.FaltouAvisosMata);
        if (c.SituacaoProdes == SituacaoFonte.Ok)
        {
            itens.Add(r.PoligonosAntes == 0
                ? new(_t.MataAntesTitulo, _t.MataAntesNada, NivelSumario.Ok, [])
                : new(_t.MataAntesTitulo, Frases.Preencher(_t.MataAntes, ("trechos", Trechos(r.PoligonosAntes)), ("area", Area(r.AreaAntesHa))),
                    NivelSumario.Atencao, PorAno(r.PorAno.Where(a => !a.DepoisDoMarco)), _t.MataNota));
        }
        else faltou.Add(_t.FaltouMata);

        if (c.SituacaoEmbargos is not null || r.Embargos.Count > 0)
        {
            if (r.Embargos.Count > 0)
                itens.Add(new(_t.EmbargoTitulo,
                    Frases.Preencher(_t.Embargo, ("embargos", Contar(r.Embargos.Count, _t.UmEmbargo, _t.Embargos)), ("area", Area(r.Embargos.Sum(e => e.AreaDentroHa)))),
                    NivelSumario.Alerta,
                    // Com um embargo só, a área já está no texto: o detalhe diz a data
                    [.. r.Embargos.Select(e => Frases.Preencher(r.Embargos.Count == 1 ? _t.EmbargoItemUnico : _t.EmbargoItem,
                        ("quando", e.DataEvento is { } d ? Frases.Preencher(_t.Em, ("data", Datas.PorExtenso(d, hoje))) : _t.SemData),
                        ("area", Area(e.AreaDentroHa))) + (e.LocalAproximado ? " " + _t.LocalAproximado : ""))]));
            else if (c.SituacaoEmbargos == SituacaoFonte.Ok)
                itens.Add(new(_t.EmbargoTitulo, _t.EmbargoNada, NivelSumario.Ok, []));
            if (c.SituacaoEmbargos is not (null or SituacaoFonte.Ok)) faltou.Add(_t.FaltouEmbargo);
        }

        if (c.SituacaoAutos is not null || r.Autos.Count > 0)
        {
            if (r.Autos.Count > 0 || c.SituacaoAutos == SituacaoFonte.Ok)
                itens.Add(Pontos(_t.MultaTitulo, _t.MultaNada, r.Autos, _t.UmaMulta, _t.Multas, NivelSumario.Alerta, NivelSumario.Atencao,
                    [.. r.Autos.Select(a => Frases.Preencher(_t.PontoItem,
                        ("quando", a.Data is { } d ? Datas.PorExtenso(d, hoje) : _t.SemData), ("onde", Onde(a))))], null));
            if (c.SituacaoAutos is not (null or SituacaoFonte.Ok)) faltou.Add(_t.FaltouMultas);
        }

        if (c.SituacaoQueimadas is not null || r.Focos.Count > 0)
        {
            var titulo = Frases.Preencher(_t.FogoTitulo, ("ano", c.QueimadasDesde ?? ServicoConsultaCar.Marco.Year));
            if (r.Focos.Count > 0 || c.SituacaoQueimadas == SituacaoFonte.Ok)
                // Fogo só por perto também pede atenção do produtor (o selo não pode dizer "nada encontrado")
                itens.Add(Pontos(titulo, _t.FogoNada, r.Focos, _t.UmFoco, _t.Focos, NivelSumario.Atencao, NivelSumario.Atencao,
                    [.. r.FocosPorAno.Where(a => a.NoImovel + a.AoRedor > 0).Select(a => Frases.Preencher(_t.FogoAno,
                        ("ano", a.Ano), ("quantos", Lista(DentroEPerto(a.NoImovel, a.AoRedor, _t.UmFoco, _t.Focos)))))],
                    r.Focos.Count > 0 ? _t.FogoNota : null));
            if (c.SituacaoQueimadas is not (null or SituacaoFonte.Ok)) faltou.Add(_t.FaltouFogo);
        }

        var protegidas = r.Unidades.Concat(r.TerrasIndigenas).ToList();
        if (protegidas.Count > 0)
            itens.Add(new(_t.ProtegidaTitulo,
                Frases.Preencher(_t.Protegida, ("nomes", string.Join(", ", protegidas.Select(p => p.Nome ?? "—"))), ("area", Area(protegidas.Sum(p => p.AreaDentroHa)))),
                r.TerrasIndigenas.Count > 0 ? NivelSumario.Alerta : NivelSumario.Atencao, []));
        else if (c.SituacaoAreasProtegidas == SituacaoFonte.Ok)
            itens.Add(new(_t.ProtegidaTitulo, _t.ProtegidaNada, NivelSumario.Ok, []));
        if (c.SituacaoAreasProtegidas != SituacaoFonte.Ok) faltou.Add(_t.FaltouProtegidas);

        var antiga = c.SituacaoEmbargos is null && c.SituacaoAutos is null && c.SituacaoQueimadas is null;
        var textoFaltou = faltou.Count == 0 ? null : Frases.Preencher(_t.Faltou, ("lista", Lista(faltou)));
        if (antiga) textoFaltou = textoFaltou is null ? _t.FaltouAntiga : $"{textoFaltou} {_t.FaltouAntiga}";

        var fazer = new List<string>();
        if (c.StatusImovel is "CA" or "SU")
            fazer.Add(Frases.Preencher(_t.FazerCarParado, ("situacao", Status(c.StatusImovel).ToLowerInvariant())));
        if (r.TrechosDepoisDoMarco > 0) fazer.Add(_t.FazerMataDepois);
        if (r.Embargos.Count > 0) fazer.Add(_t.FazerEmbargo);
        if (r.Autos.Count > 0) fazer.Add(_t.FazerMulta);
        fazer.Add(_t.FazerConferirCar);
        fazer.Add(Frases.Preencher(_t.FazerNaoECertidao, ("data", Datas.PorExtenso(dia, hoje))));

        var situacao = Status(c.StatusImovel);
        if (!string.IsNullOrWhiteSpace(c.Condicao)) situacao = $"{situacao} · {c.Condicao}";
        return new(c.Codigo, c.Municipio, situacao, Tarefas.Formatar(Math.Round(r.Tarefas, 0, MidpointRounding.AwayFromZero)),
            Datas.PorExtenso(dia, hoje), itens, textoFaltou, fazer, Fontes(c));
    }

    /// <summary>
    /// O cartão da Visão geral: mata tirada depois do marco dentro do CAR (o que trava o crédito rural). O embargo fica
    /// no relatório e no item "Recibo do CAR", sem cartão. Nulo quando o relatório não mostra mata tirada depois do marco.
    /// </summary>
    public AlertaCarNaFazenda? Alerta(RelatorioCar r) =>
        r.TrechosDepoisDoMarco > 0
            ? new(_t.AlertaMataTitulo, Frases.Preencher(_t.AlertaMata, ("trechos", Trechos(r.TrechosDepoisDoMarco)), ("area", Area(r.AreaDepoisDoMarcoHa))))
            : null;

    /// <summary>As fontes citadas, como no relatório do profissional.</summary>
    public IReadOnlyList<string> Fontes(ConsultaCar c)
    {
        var fontes = new List<string> { _p.FonteSicar, _p.FonteProdes, _p.FonteAreasProtegidas };
        if (c.SituacaoEmbargos is not null || c.SituacaoAutos is not null) fontes.AddRange([_p.FonteIbama, _p.FonteIcmbio]);
        if (c.SituacaoQueimadas is not null) fontes.Add(_p.FonteQueimadas);
        if (c.SituacaoAlertas is not null) fontes.Add(_p.FonteAlerta);
        return fontes;
    }

    /// <summary>Situação do CAR em palavras ("Ativo"), sem a sigla.</summary>
    public string Status(string? status) => status is not null && _p.Status.TryGetValue(status, out var nome) ? nome : _t.SituacaoDesconhecida;

    /// <summary>"dentro da área do CAR", "na divisa" ou "a 430 metros".</summary>
    public string Onde(PontoCar ponto) =>
        ponto.Dentro ? _t.Dentro
        : ponto.DistanciaM < 1 ? _t.NaDivisa
        : Frases.Preencher(_t.AMetros, ("metros", ponto.DistanciaM.ToString("#,##0", Numeros.PtBr)));

    /// <summary>Área em tarefas, arredondada como o produtor fala (meia tarefa abaixo de 10).</summary>
    public static string Area(decimal hectares)
    {
        var tarefas = ServicoConsultaCar.EmTarefas(hectares);
        return Tarefas.Formatar(tarefas >= 10 ? Math.Round(tarefas, 0, MidpointRounding.AwayFromZero) : Math.Max(0.1m, tarefas));
    }

    private ItemCarNaFazenda Pontos(string titulo, string nada, IReadOnlyList<PontoCar> pontos, string um, string varios,
        NivelSumario noImovel, NivelSumario perto, IReadOnlyList<string> detalhes, string? nota)
    {
        var dentro = pontos.Count(p => p.Dentro);
        var fora = pontos.Count - dentro;
        if (pontos.Count == 0) return new(titulo, nada, NivelSumario.Ok, []);
        return new(titulo, Datas.Maiuscula(Lista(DentroEPerto(dentro, fora, um, varios))) + ".", dentro > 0 ? noImovel : perto, detalhes, nota);
    }

    /// <summary>"1 multa dentro do CAR", "2 vezes a até 1 km": só as partes que têm (nada de "0 vezes").</summary>
    private List<string> DentroEPerto(int dentro, int fora, string um, string varios)
    {
        var partes = new List<string>();
        if (dentro > 0) partes.Add(Frases.Preencher(_t.DentroQuantos, ("quantos", Contar(dentro, um, varios))));
        if (fora > 0) partes.Add(Frases.Preencher(_t.PertoQuantos, ("quantos", Contar(fora, um, varios))));
        return partes;
    }

    private IReadOnlyList<string> PorAno(IEnumerable<AnoDesmatamento> anos) =>
        [.. anos.GroupBy(a => a.Ano).Select(g => Frases.Preencher(_t.MataAno,
            ("ano", g.Key), ("trechos", Trechos(g.Sum(a => a.Poligonos))), ("area", Area(g.Sum(a => a.AreaHa)))))];

    /// <summary>Alertas do MapBiomas por ano da detecção: "2021: 1 trecho nos avisos de mata tirada, 5 tarefas".</summary>
    private IReadOnlyList<string> AvisosPorAno(IEnumerable<OcorrenciaCar> alertas) =>
        [.. alertas.GroupBy(a => a.DataEvento?.Year ?? 0).OrderBy(g => g.Key).Select(g => Frases.Preencher(_t.MataAvisoAno,
            ("ano", g.Key), ("trechos", Trechos(g.Count())), ("area", Area(g.Sum(a => a.AreaDentroHa)))))];

    private string Trechos(int n) => Contar(n, _t.UmTrecho, _t.Trechos);

    private static string Contar(int n, string um, string varios) => n == 1 ? um : Frases.Preencher(varios, ("n", n));

    /// <summary>"a, b e c".</summary>
    private static string Lista(List<string> partes) =>
        partes.Count <= 1 ? string.Concat(partes) : $"{string.Join(", ", partes.Take(partes.Count - 1))} e {partes[^1]}";
}
