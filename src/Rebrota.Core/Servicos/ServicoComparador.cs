using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// O lote que se compara: as cabeças, o peso de hoje (com o ganho desde a pesagem), o ganho no pasto medido nas pesagens
/// (nulo: o parâmetro <c>gmd_pasto_seca</c>), quanto custa por dia o que ele come no pasto e o que acaba primeiro onde ele
/// está (o pasto, a comida guardada, a água), com a data.
/// </summary>
/// <param name="Acaba">O que acaba primeiro no pasto ("o pasto onde ele está", "a comida guardada"...) e quando; nulo: nada no horizonte.</param>
public sealed record LoteParaComparar(string Nome, int Cabecas, decimal PesoKg, decimal? GanhoPastoKg, decimal ComidaReaisDia,
    (string OQue, DateOnly Quando)? Acaba = null);

/// <summary>Vender hoje: quanto vale cada cabeça (já sem funrural e comissão) e de onde veio o preço.</summary>
/// <param name="PelaCotacaoDoMagro">Pela cotação do boi magro; falso: pela arroba do boi gordo no rendimento de entrada.</param>
public sealed record OpcaoVender(decimal ValorCabeca, decimal ValorLote, bool PelaCotacaoDoMagro, decimal PrecoUsado);

/// <summary>
/// Segurar no pasto até a mesma data do confinamento: o peso no fim, quanto o lote vale então, a comida e os juros do
/// período, e o <see cref="Resultado"/> comparado a vender hoje (positivo: deixa mais dinheiro).
/// </summary>
public sealed record OpcaoSegurar(int Dias, DateOnly Ate, decimal GanhoKgDia, bool GanhoMedido, decimal PesoFinalKg, decimal ValorLote, decimal Comida,
    decimal Juros, decimal Resultado, (string OQue, DateOnly Quando)? AcabaAntes);

/// <summary>Confinar com o plano a partir de hoje: a projeção (a reposição é o que o lote vale hoje) e o resultado comparado a vender hoje.</summary>
/// <param name="Projecao">Nula quando o lote já passou do peso de saída do plano (ou sem plano).</param>
/// <param name="SemPlano">Sem engorda planejada: não há como fazer a conta do curral (a tela convida a planejar).</param>
public sealed record OpcaoConfinar(ProjecaoCiclo? Projecao, decimal? Resultado, bool SemPlano = false)
{
    public bool JaNoPeso => Projecao is null && !SemPlano;
}

public enum OpcaoComparada { Vender, Segurar, Confinar }

/// <summary>As frases do produtor por caminho (um cartão cada) e a conclusão (a relação de troca e o que deixa mais dinheiro).</summary>
public sealed record FrasesComparacao(string Vender, IReadOnlyList<string> Segurar, IReadOnlyList<string> Confinar, IReadOnlyList<string> Conclusao);

/// <summary>A comparação dos três caminhos, com a melhor pela conta e o que uma arroba paga de comida no curral.</summary>
public sealed record Comparacao(OpcaoVender Vender, OpcaoSegurar Segurar, OpcaoConfinar Confinar, OpcaoComparada Melhor, decimal? DiasQueUmaArrobaPaga);

/// <summary>
/// O comparador "vender × segurar no pasto × confinar", sem banco (documento: "Comparador … integra com dias de pasto
/// restantes e preço regional da arroba"; "Relação de troca"). Tudo no preço de hoje, das cotações:
/// <list type="bullet">
/// <item>Vender hoje: o valor do gado magro no peso de hoje (cotação do boi magro; sem ela, a arroba do boi gordo no
/// rendimento de entrada), menos funrural e comissão. É a base: os outros dois dizem quanto deixam a mais ou a menos.</item>
/// <item>Segurar no pasto até a data em que o confinamento terminaria: o ganho no pasto (o medido nas pesagens ou
/// <c>gmd_pasto_seca</c>), vendido do mesmo jeito no fim; menos a comida que ele come no pasto e os juros do dinheiro que
/// fica parado no gado. Avisa quando o pasto, a comida guardada ou a água acabam antes.</item>
/// <item>Confinar com o plano a partir de hoje, o lote no peso de hoje e a reposição igual ao que ele vale hoje: o
/// resultado do cenário do preço de hoje já é o que deixa a mais ou a menos que vender (diárias, sanidade, frete, juros
/// e mortalidade dentro).</item>
/// </list>
/// Não manda vender nem confinar: diz o que deixa mais dinheiro pela conta e o risco de cada caminho.
/// </summary>
public static class ServicoComparador
{
    /// <summary>O valor de uma cabeça vendida como gado magro, antes dos descontos (nulo: sem preço).</summary>
    public static decimal? ValorDoMagro(decimal pesoKg, PrecoDeReferencia? magro, PrecoDeReferencia? arroba, ParametrosConfinamento p) =>
        magro is { } m ? ServicoProjecao.ReposicaoDaCotacao(m.Cotacao, pesoKg, p)
        : arroba is { } a ? a.Preco * pesoKg * p.RcEntradaPct / 100m / ServicoProjecao.KgPorArroba
        : null;

    /// <param name="plano">A engorda planejada (dieta, ganho e saída); o lote toma o lugar das cabeças e do peso dela.</param>
    /// <returns>Nula sem preço nenhum (nem boi magro nem arroba).</returns>
    public static Comparacao? Comparar(DadosCiclo plano, IReadOnlyList<FasePlanejada> fases, ParametrosConfinamento p, PrecoDeReferencia? arroba,
        PrecoDeReferencia? magro, LoteParaComparar lote, DateOnly hoje)
    {
        var descontos = 1m - (p.FunruralPct + p.ComissaoPct) / 100m;
        if (ValorDoMagro(lote.PesoKg, magro, arroba, p) is not { } bruto) return null;
        var cabeca = Math.Round(bruto * descontos, 2, MidpointRounding.AwayFromZero);
        var vender = new OpcaoVender(cabeca, cabeca * lote.Cabecas, magro is not null, (magro ?? arroba)!.Preco);

        // Confinar a partir de hoje: pela data, a mesma duração do plano; pelo peso, até o peso de saída
        var jaNoPeso = plano.PesoAlvoKg is { } alvo && lote.PesoKg >= alvo;
        var duracao = plano.DataSaida is { } saida ? Math.Max(1, saida.DayNumber - plano.DataEntrada.DayNumber) : 0;
        var ciclo = plano with
        {
            Cabecas = lote.Cabecas, PesoEntradaKg = lote.PesoKg, DataEntrada = hoje, ReposicaoReais = cabeca,
            DataSaida = plano.DataSaida is null ? null : hoje.AddDays(duracao),
        };
        var projecao = jaNoPeso ? null : ServicoProjecao.Projetar(ciclo, fases, p, arroba, magro);
        var confinar = new OpcaoConfinar(projecao, projecao?.Hoje?.ResultadoLote);

        // Segurar até a mesma data (pelo peso já alcançado: a duração do plano)
        var dias = projecao?.Dias ?? Math.Max(1, duracao > 0 ? duracao
            : (int)Math.Ceiling(((plano.PesoAlvoKg ?? plano.PesoEntradaKg) - plano.PesoEntradaKg) / Math.Max(plano.GmdKg, 0.1m)));
        var segurar = Segurar(p, arroba, magro, lote, hoje, dias, vender, bruto);

        // A melhor pela conta; no empate, vender (sem risco de esperar)
        var melhor = OpcaoComparada.Vender;
        var maior = 0m;
        if (segurar.Resultado > maior) (melhor, maior) = (OpcaoComparada.Segurar, segurar.Resultado);
        if (confinar.Resultado is { } r && r > maior) melhor = OpcaoComparada.Confinar;

        // Relação de troca: quantos dias de comida de um boi no curral uma arroba paga
        decimal? troca = projecao is { AlimentacaoCabeca: > 0 } && arroba is not null
            ? Math.Round(arroba.Preco / (projecao.AlimentacaoCabeca!.Value / projecao.Dias), 0, MidpointRounding.AwayFromZero) : null;
        return new(vender, segurar, confinar, melhor, troca);
    }

    /// <summary>
    /// Segurar no pasto por <paramref name="dias"/>: o ganho no pasto (o medido ou <c>gmd_pasto_seca</c>), vendido do
    /// mesmo jeito no fim, menos a comida no pasto e os juros do dinheiro parado no gado, comparado a vender hoje.
    /// </summary>
    private static OpcaoSegurar Segurar(ParametrosConfinamento p, PrecoDeReferencia? arroba, PrecoDeReferencia? magro, LoteParaComparar lote,
        DateOnly hoje, int dias, OpcaoVender vender, decimal bruto)
    {
        var descontos = 1m - (p.FunruralPct + p.ComissaoPct) / 100m;
        var ate = hoje.AddDays(dias);
        var gmd = lote.GanhoPastoKg ?? p.GmdPastoSeca;
        var pesoFinal = Math.Max(lote.PesoKg / 2m, lote.PesoKg + gmd * dias);
        var valorFinal = Math.Round((ValorDoMagro(pesoFinal, magro, arroba, p) ?? bruto) * descontos, 2, MidpointRounding.AwayFromZero) * lote.Cabecas;
        var comida = Math.Round(lote.ComidaReaisDia * dias, 2, MidpointRounding.AwayFromZero);
        var juros = Math.Round(p.JurosMesPct / 100m * dias / 30m * vender.ValorLote, 2, MidpointRounding.AwayFromZero);
        return new OpcaoSegurar(dias, ate, gmd, lote.GanhoPastoKg is not null, Math.Round(pesoFinal, 1, MidpointRounding.AwayFromZero), valorFinal,
            comida, juros, valorFinal - vender.ValorLote - comida - juros,
            lote.Acaba is { } acaba && acaba.Quando < ate ? (acaba.OQue, acaba.Quando < hoje ? hoje : acaba.Quando) : null);
    }

    /// <summary>
    /// Sem engorda planejada: só vender hoje e segurar no pasto por <paramref name="dias"/> (a tela usa até a chuva
    /// costumar pegar). O confinamento fica sem conta (<see cref="OpcaoConfinar.SemPlano"/>). Nula sem preço nenhum.
    /// </summary>
    public static Comparacao? CompararSemPlano(ParametrosConfinamento p, PrecoDeReferencia? arroba, PrecoDeReferencia? magro,
        LoteParaComparar lote, DateOnly hoje, int dias)
    {
        if (ValorDoMagro(lote.PesoKg, magro, arroba, p) is not { } bruto) return null;
        var descontos = 1m - (p.FunruralPct + p.ComissaoPct) / 100m;
        var cabeca = Math.Round(bruto * descontos, 2, MidpointRounding.AwayFromZero);
        var vender = new OpcaoVender(cabeca, cabeca * lote.Cabecas, magro is not null, (magro ?? arroba)!.Preco);
        var segurar = Segurar(p, arroba, magro, lote, hoje, Math.Max(1, dias), vender, bruto);
        return new(vender, segurar, new OpcaoConfinar(null, null, SemPlano: true),
            segurar.Resultado > 0 ? OpcaoComparada.Segurar : OpcaoComparada.Vender, null);
    }

    /// <summary>As frases do produtor, sem sigla: os três caminhos, o risco de esperar, a relação de troca e o que deixa mais dinheiro.</summary>
    public static FrasesComparacao Frases(Comparacao c, LoteParaComparar lote, FrasesConfinamento t, DateOnly hoje)
    {
        var vender = Servicos.Frases.Preencher(t.CompararVender, ("cabecas", ServicoCurral.Cabecas(lote.Cabecas, t)),
            ("valor", ServicoProjecao.Redondo(c.Vender.ValorCabeca, 10)), ("total", ServicoProjecao.Redondo(c.Vender.ValorLote, 10)));

        var s = c.Segurar;
        var segurar = new List<string>
        {
            Servicos.Frases.Preencher(t.CompararSegurar, ("data", Datas.PorExtenso(s.Ate, hoje)),
                ("peso", Numeros.Inteiro((int)Math.Round(s.PesoFinalKg / 5m, MidpointRounding.AwayFromZero) * 5)), ("resultado", Diferenca(s.Resultado, t))),
        };
        if (s.Comida > 0) segurar.Add(Servicos.Frases.Preencher(t.CompararSegurarComida, ("valor", ServicoProjecao.Redondo(s.Comida, 10))));
        if (!s.GanhoMedido)
            segurar.Add(s.GanhoKgDia == 0 ? t.CompararGanhoZero
                : Servicos.Frases.Preencher(s.GanhoKgDia > 0 ? t.CompararGanhoSemPesagem : t.CompararPerdaSemPesagem,
                    ("gmd", Numeros.Kg(Math.Abs(Math.Round(s.GanhoKgDia, 1, MidpointRounding.AwayFromZero))))));
        if (s.AcabaAntes is { } acaba)
            segurar.Add(Servicos.Frases.Preencher(t.CompararSegurarAcaba, ("oque", acaba.OQue), ("data", Datas.PorExtenso(acaba.Quando, hoje))));

        var confinar = new List<string>();
        if (c.Confinar.SemPlano) confinar.Add(t.CompararSemPlano);
        else if (c.Confinar.Projecao is not { } pr) confinar.Add(t.CompararJaNoPeso);
        else if (c.Confinar.Resultado is not { } resultado) confinar.Add(pr.Arroba is null ? t.CicloSemArroba : t.CicloSemDiaria);
        else
        {
            confinar.Add(Servicos.Frases.Preencher(t.CompararConfinar, ("data", Datas.PorExtenso(pr.DataSaida, hoje)),
                ("peso", Numeros.Inteiro((int)Math.Round(pr.PesoFinalKg / 5m, MidpointRounding.AwayFromZero) * 5)), ("resultado", Diferenca(resultado, t))));
            var (cai, sobe) = (pr.Cenarios[0], pr.Cenarios[2]);
            confinar.Add(Servicos.Frases.Preencher(t.CompararCenarios, ("caindo", ServicoProjecao.Redondo(cai.PrecoArroba, 1)),
                ("resultadoCaindo", Diferenca(cai.ResultadoLote, t)), ("subindo", ServicoProjecao.Redondo(sobe.PrecoArroba, 1)),
                ("resultadoSubindo", Diferenca(sobe.ResultadoLote, t))));
        }

        var conclusao = new List<string>
        {
            Servicos.Frases.Preencher(t.CompararMelhor, ("opcao", c.Melhor switch
            {
                OpcaoComparada.Vender => t.CompararOpcaoVender,
                OpcaoComparada.Segurar => t.CompararOpcaoSegurar,
                _ => t.CompararOpcaoConfinar,
            })),
        };
        if (c.DiasQueUmaArrobaPaga is { } dias) conclusao.Add(Servicos.Frases.Preencher(t.CompararArrobaPaga, ("dias", Numeros.Inteiro((int)dias))));
        conclusao.Add(t.CompararDecisao);
        return new(vender, segurar, confinar, conclusao);
    }

    /// <summary>"cerca de R$ 3.000 a mais", "cerca de R$ 1.200 a menos" ou "o mesmo" (de 10 em 10 reais).</summary>
    public static string Diferenca(decimal valor, FrasesConfinamento t)
    {
        var redondo = Math.Round(valor / 10m, MidpointRounding.AwayFromZero) * 10m;
        return redondo == 0 ? t.CompararIgual
            : Servicos.Frases.Preencher(redondo > 0 ? t.CompararAMais : t.CompararAMenos, ("valor", ServicoProjecao.Redondo(Math.Abs(valor), 10)));
    }
}
