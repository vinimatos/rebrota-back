using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>A resposta principal do ajuste de lotação: a frase e o selo (nulos sem conta).</summary>
public sealed record RespostaLotacao(string Frase, Selo? Selo, string? SeloTexto);

/// <summary>
/// As frases da tela "Quanto gado a comida aguenta", a partir da conta (<see cref="ServicoAjusteLotacao"/>). Sem sigla e sem
/// número técnico: a comida é "pesada seca (sem a água)", a faixa vem por extenso.
/// </summary>
public sealed class ServicoTelaLotacao(Frases frases)
{
    private FrasesLotacao T => frases.Lotacao;

    /// <summary>
    /// A resposta principal: até a data-alvo, quantos animais a comida aguenta. Com <paramref name="dizerQuem"/> (o cartão do
    /// Início, ao lado do total do rebanho), quando lotes ficam de fora da conta (sem peso ou no curral), a frase diz quem
    /// entra e o total do rebanho; a conta não muda.
    /// </summary>
    public RespostaLotacao Resposta(AjusteDeLotacao a, bool dizerQuem = false)
    {
        if (a.Problemas.Contains(ProblemaDoAjuste.SemAnimais)) return new(T.AvisoSemAnimais, null, null);
        if (a.Problemas.Contains(ProblemaDoAjuste.DataNoPassado)) return new(T.AvisoDataPassada, null, null);
        if (a.Alvo is not { } alvo || a.Fracao is not { } fracao || a.AnimaisQueAguenta is not { } animais)
            return new(a.DemandaKgDia > 0 && a.CapimUtilKg + a.ReservasKgSeco <= 0 ? T.AvisoSemComida : T.SemAlvo, null, null);
        var data = Dominio.Datas.PorExtenso(alvo, a.Hoje);
        var cabecas = Numeros.Inteiro(a.Cabecas);
        var quem = dizerQuem ? Quem(a) : "";
        if (fracao.De >= 1) return new(Preencher(T.Chega, ("data", data), ("cabecas", cabecas), ("quem", quem)), Selo.Bom, T.ChegaSelo);
        var (de, ate) = (Numeros.Inteiro((int)animais.De), Numeros.Inteiro((int)animais.Ate));
        return fracao.Ate >= 1
            ? new(Preencher(T.NoLimite, ("data", data), ("de", de), ("ate", ate), ("cabecas", cabecas), ("quem", quem)), Selo.Atencao, T.NoLimiteSelo)
            : new(Preencher(T.NaoChega, ("data", data), ("de", de), ("ate", ate), ("cabecas", cabecas), ("quem", quem)), Selo.Critico, T.NaoChegaSelo);
    }

    /// <summary>" que estão no pasto e têm peso (de 86 no rebanho)" quando algum lote fica de fora; vazio quando entram todos.</summary>
    private string Quem(AjusteDeLotacao a)
    {
        var total = a.Cabecas + a.LotesSemPeso.Sum(l => l.Cabecas) + a.LotesNoCurral.Sum(l => l.Cabecas);
        return total > a.Cabecas ? Preencher(T.QuemNaConta, ("total", Numeros.Inteiro(total))) : "";
    }

    /// <summary>Quanta comida falta (nulo quando chega pela ponta de baixo da faixa).</summary>
    public string? Falta(AjusteDeLotacao a) => a.FaltaKgSeco is { Ate: > 0 } f && !a.Chega
        ? f.De > 0 ? Preencher(T.Falta, ("de", Numeros.Kg(f.De)), ("ate", Numeros.Kg(f.Ate))) : Preencher(T.FaltaAte, ("ate", Numeros.Kg(f.Ate)))
        : null;

    /// <summary>"Sem a comida guardada, daria para…" (só quando há reservas e a conta com o capim existe).</summary>
    public string? SoPasto(AjusteDeLotacao a) =>
        a.Reservas.Count > 0 && a.FracaoSoPasto is { } f && a.AnimaisQueAguenta is not null
            ? Preencher(T.SoPastoDaria, ("de", Numeros.Inteiro((int)Math.Min(a.Cabecas, Math.Floor(a.Cabecas * f.De)))),
                ("ate", Numeros.Inteiro((int)Math.Min(a.Cabecas, Math.Floor(a.Cabecas * f.Ate)))))
            : null;

    /// <summary>Os dias: só o capim, e com a comida guardada (ou só a comida guardada, sem capim medido).</summary>
    public IReadOnlyList<string> Dias(AjusteDeLotacao a)
    {
        var linhas = new List<string>();
        if (a.DiasDePasto is { } p && a.AcabaOPasto is { } dp) linhas.Add(Preencher(T.DiasPasto, ("faixa", Faixa(p)), ("datas", Periodo(dp, a.Hoje))));
        if (a.Reservas.Count > 0 && a.DiasComReservas is { } r && a.AcabaComReservas is { } dr)
            linhas.Add(Preencher(a.PastosMedidos.Count > 0 ? T.DiasComReservas : T.DiasSoReservas, ("faixa", Faixa(r)), ("datas", Periodo(dr, a.Hoje))));
        return linhas;
    }

    /// <summary>A introdução de "Quem sair primeiro" (nulo quando nada sobra).</summary>
    public string? SobraIntro(AjusteDeLotacao a) => a.Sobras.Count > 0 && a.Alvo is { } alvo
        ? Preencher(T.SobraIntro, ("data", Dominio.Datas.PorExtenso(alvo, a.Hoje)), ("n", Numeros.Inteiro(a.Sobras.Sum(s => s.Sobram))))
        : null;

    public string Sobra(SobraDoLote s)
    {
        var marcados = new List<string>();
        if (s.Lote.Improdutivos > 0) marcados.Add(Preencher(T.MarcadosImprodutivos, ("n", Numeros.Inteiro(s.Lote.Improdutivos))));
        if (s.Lote.NoPesoDeAbate > 0) marcados.Add(Preencher(T.MarcadosAbate, ("n", Numeros.Inteiro(s.Lote.NoPesoDeAbate))));
        var valores = new (string, object)[] { ("lote", s.Lote.Nome), ("sobram", Numeros.Inteiro(s.Sobram)), ("cabecas", Numeros.Inteiro(s.Lote.Cabecas)),
            ("marcados", string.Join(" e ", marcados)) };
        return Preencher(marcados.Count > 0 ? T.SobraMarcados : T.SobraLote, valores);
    }

    /// <summary>O que ficou de fora da conta (sem a data no passado e sem "nenhum animal", que viram a resposta principal).</summary>
    public IReadOnlyList<string> Avisos(AjusteDeLotacao a)
    {
        var avisos = new List<string>();
        if (a.LotesSemPeso.Count > 0) avisos.Add(Preencher(T.AvisoSemPeso, ("nomes", Nomes(a.LotesSemPeso.Select(l => l.Nome)))));
        if (a.LotesNoCurral.Count > 0) avisos.Add(Preencher(T.AvisoNoCurral, ("nomes", Nomes(a.LotesNoCurral.Select(l => l.Nome)))));
        if (a.PastosMedidos.Count == 0) avisos.Add(T.AvisoNenhumaMedida);
        else if (a.PastosSemMedida.Count > 0) avisos.Add(Preencher(T.AvisoSemMedida, ("nomes", Nomes(a.PastosSemMedida.Select(p => p.Nome)))));
        return avisos;
    }

    /// <param name="comGado">Falso quando a conta não tem o que o gado come por dia (lotes sem peso): a linha fica sem os dias, em vez
    /// de "menos de um dia a mais".</param>
    public string Reserva(ReservaNaConta r, bool comGado = true)
    {
        var kg = Numeros.Kg(Math.Round(r.Reserva.KgNatural, 0));
        var linha = !comGado ? Preencher(T.ReservaSemDias, ("nome", r.Reserva.Nome), ("kg", kg))
            : r.DiasAMais > 0 ? Preencher(T.Reserva, ("nome", r.Reserva.Nome), ("kg", kg), ("dias", Numeros.Inteiro(r.DiasAMais)))
            : Preencher(T.ReservaMenosDeUmDia, ("nome", r.Reserva.Nome), ("kg", kg));
        if (r.Reserva.NoCampoKg > 0)
            linha = Preencher(T.ReservaNoCampo, ("linha", linha), ("kg", Numeros.Kg(Math.Round(r.Reserva.NoCampoKg, 0))));
        return CalculadoComo(r.Reserva.Tipo) is { } alimento ? Preencher(T.ReservaCalculadaComo, ("linha", linha), ("alimento", alimento)) : linha;
    }

    /// <summary>
    /// O alimento do catálogo cujo peso seco a conta usa para a silagem e o feno do estoque (qualquer silagem conta como
    /// silagem de sorgo; qualquer feno, como feno de capim-buffel). A palma é a palma do catálogo: nada a avisar. Só aviso:
    /// a conta não muda (<see cref="ServicoAjusteLotacao.CodigoDaMateriaSeca"/>).
    /// </summary>
    public string? CalculadoComo(TipoSuplemento tipo) => ServicoAjusteLotacao.CodigoDaMateriaSeca(tipo) switch
    {
        CodigosIngrediente.SilagemSorgo => T.ComoSilagemSorgo,
        CodigosIngrediente.FenoBuffel => T.ComoFenoBuffel,
        _ => null,
    };

    /// <summary>"Como funciona", com os números em uso (parâmetros do pasto e matéria seca do catálogo dos alimentos).</summary>
    public IReadOnlyList<string> ComoFunciona(ParametrosPasto p, IReadOnlyDictionary<string, decimal> materiaSeca)
    {
        var consumos = CatalogoParametrosPasto.Categorias.Select(c => p.Consumo(c) * 100m).Distinct().Order().ToList();
        var usos = CatalogoParametrosPasto.TiposComCapim.Select(t => p.FatorUso(t) * 100m).Distinct().Order().ToList();
        var linhas = new List<string>
        {
            consumos.Count == 1
                ? Preencher(T.ComoDemanda, ("consumo", Pct(consumos[0])))
                : Preencher(T.ComoDemandaVaria, ("de", Pct(consumos[0])), ("ate", Pct(consumos[^1]))),
            Preencher(T.ComoUso, ("uso", usos.Count == 1 ? Pct(usos[0]) : $"{Pct(usos[0])} a {Pct(usos[^1])}")),
        };
        string Ms(string codigo) => materiaSeca.TryGetValue(codigo, out var v) ? Pct(v) : "—";
        linhas.Add(Preencher(T.ComoReservas, ("palma", Ms(CodigosIngrediente.Palma)), ("silagem", Ms(CodigosIngrediente.SilagemSorgo)),
            ("feno", Ms(CodigosIngrediente.FenoBuffel))));
        linhas.Add(Preencher(T.ComoFaixa, ("margem", Pct(p.Margem * 100m))));
        // De onde vêm o consumo e o aproveitamento do capim (Embrapa, ou a fonte que a área técnica gravou)
        var chaves = CatalogoParametrosPasto.Categorias.Select(CatalogoParametrosPasto.ChaveConsumo)
            .Concat(CatalogoParametrosPasto.TiposComCapim.Select(CatalogoParametrosPasto.ChaveUso)).ToList();
        var fontes = chaves.Select(p.Fonte).OfType<string>().Distinct().ToList();
        if (fontes.Count > 0) linhas.Add(Preencher(T.ComoFontes, ("fontes", string.Join(" ", fontes))));
        if (chaves.Any(p.Provisorio)) linhas.Add(T.ComoProvisorio);
        return linhas;
    }

    private string Faixa(Faixa f) => Preencher(T.Faixa, ("de", Numeros.Inteiro((int)f.De)), ("ate", Numeros.Inteiro((int)f.Ate)));

    private string Periodo(FaixaDeDatas d, DateOnly hoje) =>
        Preencher(T.Datas, ("de", Dominio.Datas.PorExtenso(d.De, hoje)), ("ate", Dominio.Datas.PorExtenso(d.Ate, hoje)));

    private static string Pct(decimal valor) => $"{Numeros.UmaCasa(valor)}%";

    private static string Nomes(IEnumerable<string> nomes)
    {
        var lista = nomes.ToList();
        return lista.Count <= 1 ? string.Join("", lista) : $"{string.Join(", ", lista[..^1])} e {lista[^1]}";
    }
}
