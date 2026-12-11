using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// O ganho de verdade de uma engorda em andamento, pelas pesagens do lote depois da entrada (documento: "Pesagens
/// intermediárias a cada 28 a 30 dias para ajustar a data de saída").
/// </summary>
/// <param name="Pesagem">A última pesagem depois da entrada (nula: ainda não pesaram).</param>
/// <param name="PesoKg">O peso dessa pesagem com o desconto de quem não pesou em jejum.</param>
/// <param name="Dias">Dias da entrada até essa pesagem.</param>
/// <param name="GmdReal">O ganho por dia da entrada até a pesagem (nulo: sem pesagem ou cedo demais para medir).</param>
/// <param name="GmdPlanejado">O ganho por dia que o plano previa até o mesmo dia.</param>
/// <param name="Abaixo">O ganho ficou abaixo da parte do planejado que vira alerta (<c>gmd_alerta_pct</c>).</param>
/// <param name="ProximaPesagem">Quando pesar de novo (<c>pesagem_intervalo_dias</c> depois da última, ou da entrada).</param>
/// <param name="MedirAPartir">Primeiro dia em que uma pesagem mede o ganho (<c>gmd_intervalo_minimo_dias</c> depois da entrada).</param>
/// <param name="Ajustado">O ciclo refeito com o ganho medido, para a projeção (nulo: nada a refazer ou sem ganho).</param>
/// <param name="Pronto">Já chegou ao peso de saída.</param>
public sealed record GanhoDoCiclo(
    Pesagem? Pesagem,
    decimal? PesoKg,
    int Dias,
    decimal? GmdReal,
    decimal? GmdPlanejado,
    bool Abaixo,
    DateOnly ProximaPesagem,
    DateOnly MedirAPartir,
    DadosCiclo? Ajustado,
    bool Pronto)
{
    /// <summary>Pesou, mas ainda é cedo para medir o ganho.</summary>
    public bool Cedo => Pesagem is not null && GmdReal is null;
    /// <summary>Mediu e o lote não ganhou peso (ou perdeu).</summary>
    public bool SemGanho => GmdReal is <= 0;
    public bool HoraDePesar(DateOnly hoje) => hoje >= ProximaPesagem;

    /// <summary>
    /// O peso de cada animal num dia depois da pesagem: o pesado mais o ganho medido (ou, cedo demais, o planejado) por
    /// dia. Nulo antes da pesagem ou sem ela (vale a curva do plano).
    /// </summary>
    public decimal? PesoEm(DateOnly dia, decimal gmdPlano) => Pesagem is { } p && dia >= p.Data
        ? p.PesoMedioKg + Math.Max(GmdReal ?? gmdPlano, 0m) * (dia.DayNumber - p.Data.DayNumber) : null;
}

/// <summary>
/// A engorda ganhando menos que o plano, no que isso custa: pelo peso de saída, os dias a mais no curral e as diárias
/// deles; pela data de saída, os quilos a menos no lote nesse dia e o que deixam de valer na venda.
/// </summary>
/// <param name="DiasAMais">Dias a mais até o peso de saída (zero: a saída é por data).</param>
/// <param name="Custo">As diárias dos dias a mais, do lote todo (nulo: sem o custo da diária).</param>
/// <param name="KgAMenos">Quilos a menos no lote todo no dia da saída (zero: a saída é pelo peso).</param>
/// <param name="ValorAMenos">O que esses quilos valem a menos na venda, pela arroba de hoje (nulo: sem preço).</param>
public sealed record AtrasoDaEngorda(decimal GmdReal, decimal GmdPlano, int Cabecas, DateOnly Saida, int DiasAMais, decimal? Custo, decimal KgAMenos,
    decimal? ValorAMenos)
{
    public int Diarias => DiasAMais * Cabecas;
}

/// <summary>
/// O ganho de verdade e a saída refeita, sem banco. A pesagem que vale é a última depois da entrada (a média do lote);
/// o ganho é da entrada até ela, e só se mede depois de <c>gmd_intervalo_minimo_dias</c> (antes disso a balança erra
/// mais que o ganho). O desconto de jejum (<c>desconto_jejum_pct</c>) vale para a pesagem no curral, que não é feita
/// em jejum; o peso de entrada e o de saída são os do plano. Com o ganho medido, a engorda é refeita (<see
/// cref="GanhoDoCiclo.Ajustado"/>): pelo peso de saída, o dia em que chega lá nesse ritmo; pela data, o peso com que
/// sai nesse dia. A projeção (custos, margem e cenários) é refeita em cima disso.
/// </summary>
public static class ServicoGanhoDoCiclo
{
    public static GanhoDoCiclo Medir(DadosCiclo ciclo, IReadOnlyList<FasePlanejada> fases, ParametrosConfinamento p, IEnumerable<Pesagem> pesagens,
        DateOnly hoje)
    {
        var entrada = ciclo.DataEntrada;
        var ultima = pesagens.Where(x => x.Data > entrada && x.Data <= hoje).OrderBy(x => x.Data).ThenBy(x => x.Id).LastOrDefault();
        var proxima = (ultima?.Data ?? entrada).AddDays((int)p.PesagemIntervaloDias);
        var medirAPartir = entrada.AddDays((int)p.GmdIntervaloMinimoDias);
        if (ultima is null) return new(null, null, 0, null, null, false, proxima, medirAPartir, null, false);

        var dias = ultima.Data.DayNumber - entrada.DayNumber;
        var peso = Math.Round(ultima.PesoMedioKg * (1m - p.DescontoJejumPct / 100m), 1, MidpointRounding.AwayFromZero);
        if (dias < p.GmdIntervaloMinimoDias) return new(ultima, peso, dias, null, null, false, proxima, medirAPartir, null, false);

        var pi = ciclo.PesoEntradaKg;
        var gmd = Math.Round((peso - pi) / dias, 3, MidpointRounding.AwayFromZero);
        var planejado = Math.Round((ServicoProjecao.PesoNoDia(ciclo, fases, p, dias) - pi) / dias, 3, MidpointRounding.AwayFromZero);
        var abaixo = planejado > 0 && gmd < planejado * p.GmdAlertaPct / 100m;

        DadosCiclo? ajustado = null;
        var pronto = false;
        if (ciclo.PesoAlvoKg is { } alvo)
        {
            // Pelo peso: o dia em que chega ao peso de saída no ritmo medido (já chegou: o dia da pesagem)
            int? total = peso >= alvo ? dias
                : gmd > 0 ? dias + (int)Math.Ceiling((alvo - peso) / gmd) : null;
            pronto = peso >= alvo;
            if (total is { } t)
            {
                t = Math.Clamp(t, 1, ServicoProjecao.DiasMaximo);
                var pesoFinal = Math.Max(alvo, peso);
                ajustado = ciclo with { PesoAlvoKg = null, DataSaida = entrada.AddDays(t), GmdKg = (pesoFinal - pi) / t };
            }
        }
        else if (ciclo.DataSaida is { } saida)
        {
            // Pela data: o peso com que sai nesse dia no ritmo medido
            var total = saida.DayNumber - entrada.DayNumber;
            var pesoFinal = peso + Math.Max(gmd, 0m) * Math.Max(0, saida.DayNumber - ultima.Data.DayNumber);
            ajustado = ciclo with { GmdKg = Math.Max(0m, (pesoFinal - pi) / total) };
        }
        return new(ultima, peso, dias, gmd, planejado, abaixo, proxima, medirAPartir, ajustado, pronto);
    }

    /// <summary>
    /// O que custa o ganho abaixo do plano (<see cref="GanhoDoCiclo.Abaixo"/>), comparando a conta do plano com a refeita
    /// no ganho medido. Nulo: o ganho não está abaixo, o lote não ganha peso (outro aviso) ou já está pronto.
    /// </summary>
    public static AtrasoDaEngorda? Atraso(GanhoDoCiclo ganho, DadosCiclo ciclo, ProjecaoCiclo planejada, ProjecaoCiclo refeita)
    {
        if (!ganho.Abaixo || ganho.Pronto || ganho.GmdReal is not { } gmd || gmd <= 0 || ganho.GmdPlanejado is not { } plano) return null;
        var cabecas = ciclo.Cabecas;
        if (ciclo.PesoAlvoKg is not null)
        {
            var dias = Math.Max(0, refeita.Dias - planejada.Dias);
            decimal? custo = planejada.Diaria is { } diaria ? Math.Round(diaria * dias * cabecas, 2, MidpointRounding.AwayFromZero) : null;
            return new(gmd, plano, cabecas, refeita.DataSaida, dias, custo, 0, null);
        }
        var kg = Math.Max(0m, Math.Round((planejada.PesoFinalKg - refeita.PesoFinalKg) * cabecas, 0, MidpointRounding.AwayFromZero));
        decimal? valor = planejada.Hoje is { } antes && refeita.Hoje is { } depois
            ? Math.Max(0m, Math.Round((antes.ReceitaCabeca - depois.ReceitaCabeca) * cabecas, 2, MidpointRounding.AwayFromZero)) : null;
        return new(gmd, plano, cabecas, refeita.DataSaida, 0, null, kg, valor);
    }

    /// <summary>
    /// As frases do produtor sobre o peso, sem sigla: "O lote está ganhando 1,1 kg por dia. Faltam 38 dias para ficar
    /// pronto.", o ganho abaixo do plano, cedo demais para medir e a hora de pesar.
    /// </summary>
    /// <param name="saida">A projeção refeita (o dia e o peso de saída).</param>
    /// <param name="comAlerta">O ganho abaixo do plano já está nos alertas da engorda (com o que custa): a frase não se repete.</param>
    public static IReadOnlyList<string> Frases(GanhoDoCiclo ganho, DadosCiclo ciclo, ProjecaoCiclo saida, FrasesConfinamento t, DateOnly hoje,
        bool comAlerta = false)
    {
        var frases = new List<string>();
        if (ganho.Pesagem is not { } pesagem)
            frases.Add(Servicos.Frases.Preencher(t.GanhoSemPesagem, ("data", Datas.PorExtenso(ganho.MedirAPartir, hoje))));
        else if (ganho.GmdReal is not { } gmd)
            frases.Add(Servicos.Frases.Preencher(t.GanhoCedo, ("data", Datas.PorExtenso(pesagem.Data, hoje)), ("peso", Kg(ganho.PesoKg!.Value)),
                ("quando", Datas.PorExtenso(ganho.MedirAPartir, hoje))));
        else
        {
            frases.Add(gmd <= 0
                ? Servicos.Frases.Preencher(t.GanhoNenhum, ("data", Datas.PorExtenso(pesagem.Data, hoje)))
                : Servicos.Frases.Preencher(t.GanhoReal, ("gmd", Kg(gmd)), ("data", Datas.PorExtenso(pesagem.Data, hoje))));
            if (ganho.Pronto) frases.Add(t.GanhoPronto);
            else if (gmd > 0 && ciclo.PesoAlvoKg is not null)
            {
                var faltam = saida.DataSaida.DayNumber - hoje.DayNumber;
                frases.Add(faltam > 0 ? Servicos.Frases.Preencher(t.GanhoFaltam, ("dias", faltam), ("data", Datas.PorExtenso(saida.DataSaida, hoje)))
                    : t.GanhoPertoDoPeso);
            }
            else if (ciclo.DataSaida is not null)
                // Redondo de 5 em 5 kg, como no resumo do plano
                frases.Add(Servicos.Frases.Preencher(t.GanhoNaData, ("data", Datas.PorExtenso(saida.DataSaida, hoje)),
                    ("peso", Numeros.Kg((int)Math.Round(saida.PesoFinalKg / 5m, MidpointRounding.AwayFromZero) * 5))));
            if (ganho.Abaixo && gmd > 0 && !comAlerta)
                frases.Add(Servicos.Frases.Preencher(t.GanhoAbaixo, ("plano", Kg(ganho.GmdPlanejado!.Value))));
        }
        if (ganho.HoraDePesar(hoje))
            frases.Add(ganho.Pesagem is { } ultima
                ? Servicos.Frases.Preencher(t.HoraDePesar, ("data", Datas.PorExtenso(ultima.Data, hoje)))
                : Servicos.Frases.Preencher(t.HoraDePesarPrimeira, ("data", Datas.PorExtenso(ciclo.DataEntrada, hoje))));
        else
            frases.Add(Servicos.Frases.Preencher(t.ProximaPesagem, ("data", Datas.PorExtenso(ganho.ProximaPesagem, hoje))));
        return frases;
    }

    /// <summary>O que o técnico confere: o ganho medido contra o planejado e a saída refeita.</summary>
    public static IReadOnlyList<string> Avisos(GanhoDoCiclo ganho, ProjecaoCiclo planejada, ProjecaoCiclo refeita, ParametrosConfinamento p,
        DateOnly hoje)
    {
        if (ganho.GmdReal is not { } gmd) return [];
        var avisos = new List<string>
        {
            $"GMD real de {Kg(gmd, 2)}/dia em {ganho.Dias} dias (pesagem de {Kg(ganho.Pesagem!.PesoMedioKg)}" +
            (p.DescontoJejumPct > 0 ? $", {Kg(ganho.PesoKg!.Value)} com {CatalogoParametros.Formatar(p.DescontoJejumPct)}% de jejum" : "") +
            $"); o plano previa {Kg(ganho.GmdPlanejado!.Value, 2)}/dia até ali ({ServicoDieta.Pct(ganho.GmdPlanejado > 0 ? gmd / ganho.GmdPlanejado.Value * 100m : 0m)}).",
        };
        if (ganho.Abaixo)
            avisos.Add($"GMD real abaixo de {CatalogoParametros.Formatar(p.GmdAlertaPct)}% do planejado: confira dieta, saúde e calor; saída e margem foram refeitas.");
        if (refeita.DataSaida != planejada.DataSaida || Math.Abs(refeita.PesoFinalKg - planejada.PesoFinalKg) >= 1)
            avisos.Add($"Saída refeita com o ganho medido: {Datas.PorExtenso(refeita.DataSaida, hoje)} com {Kg(refeita.PesoFinalKg)} " +
                $"(o plano: {Datas.PorExtenso(planejada.DataSaida, hoje)} com {Kg(planejada.PesoFinalKg)}).");
        if (ganho.SemGanho)
            avisos.Add("Sem ganho de peso desde a entrada: com o objetivo pelo peso, não há data de saída; a conta segue o plano.");
        return avisos;
    }

    private static string Kg(decimal kg, int casas = 1) => Numeros.Kg(Math.Round(kg, casas, MidpointRounding.AwayFromZero));
}
