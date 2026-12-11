using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>De onde veio um valor da conta: digitado no ciclo, da cotação ou da conta da dieta.</summary>
public enum OrigemValor { Informado, Cotacao, Dieta }

/// <summary>Uma fase na conta da comida: os dias que ela dura no ciclo, o peso médio do animal nela e o custo por cabeça por dia.</summary>
public sealed record FaseNaConta(FaseDieta Fase, int DiaInicio, int Dias, decimal PesoMedioKg, ConferenciaDieta Dieta)
{
    public int DiaFim => DiaInicio + Dias - 1;
    public decimal? CustoCabeca => Dieta.CustoCabecaDia * Dias;
}

/// <summary>Um cenário de preço: a arroba, a receita, o custo e o resultado por cabeça e no lote.</summary>
public sealed record CenarioPreco(string Nome, decimal PrecoArroba, decimal ReceitaCabeca, decimal ResultadoCabeca, decimal ResultadoLote);

/// <summary>
/// A projeção de um ciclo: quando sai, com que peso, as arrobas, os custos por cabeça (nulos quando falta preço) e os
/// três cenários de preço. <see cref="Avisos"/>: o que o técnico deve conferir (área técnica).
/// </summary>
public sealed record ProjecaoCiclo(
    int Dias,
    int DiasAdaptacao,
    DateOnly DataSaida,
    decimal PesoEntradaKg,
    decimal PesoFinalKg,
    decimal ArrobasEntrada,
    decimal ArrobasFinais,
    decimal? Reposicao,
    OrigemValor? OrigemReposicao,
    decimal? Diaria,
    OrigemValor? OrigemDiaria,
    decimal? AlimentacaoCabeca,
    IReadOnlyList<FaseNaConta> Fases,
    decimal Sanidade,
    decimal Frete,
    decimal? Juros,
    decimal? CustoCabeca,
    PrecoDeReferencia? Arroba,
    PrecoDeReferencia? BoiMagro,
    decimal FatorVenda,
    IReadOnlyList<CenarioPreco> Cenarios,
    IReadOnlyList<string> Avisos)
{
    public decimal GanhoKg => PesoFinalKg - PesoEntradaKg;
    public decimal ArrobasProduzidas => ArrobasFinais - ArrobasEntrada;
    public decimal? Diarias => Diaria * Dias;
    /// <summary>O custo de cada arroba produzida: tudo menos a reposição, dividido pelas arrobas que o animal ganhou.</summary>
    public decimal? CustoArrobaProduzida => CustoCabeca is { } custo && Reposicao is { } reposicao && ArrobasProduzidas > 0
        ? (custo - reposicao) / ArrobasProduzidas : null;
    /// <summary>O preço da arroba em que o resultado fica no zero (com os descontos da venda e a mortalidade).</summary>
    public decimal? PrecoEquilibrio => CustoCabeca is { } custo && ArrobasFinais * FatorVenda > 0 ? custo / (ArrobasFinais * FatorVenda) : null;
    /// <summary>Quantas arrobas de gado gordo pagam a reposição de uma cabeça.</summary>
    public decimal? RelacaoTroca => Reposicao is { } reposicao && Arroba is { } arroba && arroba.Preco > 0 ? reposicao / arroba.Preco : null;
    /// <summary>O cenário do preço de hoje (nulo: falta o preço da arroba ou o custo).</summary>
    public CenarioPreco? Hoje => Cenarios.Count == 3 ? Cenarios[1] : null;
}

/// <summary>
/// A projeção do ciclo, sem banco (documento: "Projeção de saída e margem"). O ganho planejado é a média do ciclo
/// inteiro: na adaptação o animal ganha <c>fator_gmd_adaptacao</c> vezes esse ganho e depois o que falta para a média
/// fechar. Arroba = 15 kg de carcaça (peso vivo × rendimento de carcaça). A reposição é a digitada ou a da cotação do boi
/// magro; a diária é a digitada ou a comida das fases (cada fase no peso médio dela) dividida pela parte da diária que é
/// comida. Juros sobre a reposição e metade das diárias (o dinheiro da comida entra aos poucos). A receita desconta
/// funrural, comissão e mortalidade.
/// </summary>
public static class ServicoProjecao
{
    public const decimal KgPorArroba = 15m;
    public const int DiasMaximo = 730;

    public static ProjecaoCiclo Projetar(DadosCiclo ciclo, IReadOnlyList<FasePlanejada> fases, ParametrosConfinamento p,
        PrecoDeReferencia? arroba, PrecoDeReferencia? boiMagro)
    {
        var avisos = new List<string>();
        var gmd = ciclo.GmdKg;
        var pi = ciclo.PesoEntradaKg;
        var (dias, adaptacao, Peso) = Curva(ciclo, fases, p);
        var pf = pi + gmd * dias;

        // A comida: cada fase no peso do meio dela; a dieta final até a saída
        var pc = ciclo.ConsumoPctPv is { } consumo ? p.Com(("cms_pct_pv", consumo)) : p;
        var naConta = new List<FaseNaConta>();
        var dia = 0;
        foreach (var fase in fases)
        {
            if (dia >= dias) break;
            var duracao = Math.Min(fase.Dias ?? dias - dia, dias - dia);
            if (duracao <= 0) continue;
            var peso = Math.Round(Peso(dia + duracao / 2m), 1, MidpointRounding.AwayFromZero);
            // As faixas da terminação valem só para a dieta final do gado preso; nas outras fases, só a segurança
            var modo = ciclo.Modalidade.Preso() && fase.Fase == FaseDieta.Terminacao ? ModoConferencia.Completa : ModoConferencia.Seguranca;
            naConta.Add(new(fase.Fase, dia + 1, duracao, peso, ServicoDieta.Conferir(fase.Itens, peso, ciclo.Cabecas, pc, modo)));
            dia += duracao;
        }
        decimal? alimentacao = naConta.Count > 0 && dia == dias && naConta.All(f => f.CustoCabeca is not null)
            ? naConta.Sum(f => f.CustoCabeca!.Value) : null;

        decimal? reposicao = null;
        OrigemValor? origemReposicao = null;
        if (ciclo.ReposicaoReais is { } informada) (reposicao, origemReposicao) = (informada, OrigemValor.Informado);
        else if (boiMagro is not null && ReposicaoDaCotacao(boiMagro.Cotacao, pi, p) is { } daCotacao) (reposicao, origemReposicao) = (daCotacao, OrigemValor.Cotacao);

        decimal? diaria = null;
        OrigemValor? origemDiaria = null;
        if (ciclo.DiariaReais is { } diariaInformada) (diaria, origemDiaria) = (diariaInformada, OrigemValor.Informado);
        else if (alimentacao is { } comida && p.ParcelaAlimentacaoPct > 0)
            (diaria, origemDiaria) = (comida / dias / (p.ParcelaAlimentacaoPct / 100m), OrigemValor.Dieta);

        var meses = dias / 30m;
        decimal? juros = reposicao is { } r && diaria is { } d ? p.JurosMesPct / 100m * meses * (r + d * dias / 2m) : null;
        decimal? custo = reposicao is { } r2 && diaria is { } d2 ? r2 + d2 * dias + p.SanidadeReaisCabeca + p.FreteReaisCabeca + juros!.Value : null;

        var arrobasEntrada = pi * p.RcEntradaPct / 100m / KgPorArroba;
        var arrobasFinais = pf * p.RcSaidaPct / 100m / KgPorArroba;
        var fatorVenda = (1m - (p.FunruralPct + p.ComissaoPct) / 100m) * (1m - p.MortalidadePct / 100m);

        var cenarios = new List<CenarioPreco>();
        if (arroba is not null && custo is { } custoCabeca)
        {
            var variacao = p.CenarioPrecoPct / 100m;
            foreach (var (nome, fator) in new[] { ("Preço caindo", 1m - variacao), ("Preço de hoje", 1m), ("Preço subindo", 1m + variacao) })
            {
                var preco = arroba.Preco * fator;
                var receita = arrobasFinais * preco * fatorVenda;
                cenarios.Add(new(nome, preco, receita, receita - custoCabeca, (receita - custoCabeca) * ciclo.Cabecas));
            }
        }

        // O que o técnico confere
        var gmdMax = ciclo.Modalidade switch
        {
            ModalidadeCiclo.Terminacao => p.GmdMaxTerminacao,
            ModalidadeCiclo.Seca => p.GmdMaxSeca,
            ModalidadeCiclo.Semiconfinamento => p.GmdMaxSemiconfinamento,
            _ => p.GmdMaxManutencao,
        };
        if (gmd > gmdMax)
            avisos.Add($"Ganho planejado de {Kg(gmd)}/dia acima do esperado para {ciclo.Modalidade.Nome().ToLowerInvariant()} " +
                $"({Kg(gmdMax)}/dia): a saída e a margem ficam otimistas.");
        if (ciclo.Modalidade.Preso())
        {
            var (minimo, maximo, sexo) = ciclo.CategoriaVenda == CategoriaCotacao.BoiGordo
                ? (p.PesoAbateMachoMin, p.PesoAbateMachoMax, "do macho") : (p.PesoAbateFemeaMin, p.PesoAbateFemeaMax, "da fêmea");
            if (pf < minimo || pf > maximo)
                avisos.Add($"Peso de saída de {Kg(pf)} fora do peso de abate {sexo} de estrutura média ({Kg(minimo)} a {Kg(maximo)}).");
        }
        if (ciclo.PesoAlvoKg is null && ciclo.DataSaida!.Value.DayNumber - ciclo.DataEntrada.DayNumber > DiasMaximo)
            avisos.Add($"A conta vai até {DiasMaximo} dias.");
        if (adaptacao >= dias && fases.Count > 1)
            avisos.Add("O ciclo acaba antes de o gado chegar à dieta final.");
        if (arroba is null)
            avisos.Add($"Sem cotação de {ciclo.CategoriaVenda.Nome().ToLowerInvariant()} por arroba{(ciclo.Praca is null ? "" : $" em {ciclo.Praca}")}: sem receita nem margem.");
        else if (arroba.Velha)
            avisos.Add($"A cotação da arroba é de {arroba.DiasAtras} dias atrás ({arroba.Cotacao.Praca}): confira o preço de hoje.");
        if (reposicao is null)
            avisos.Add("Sem o valor da reposição e sem cotação do boi magro: sem custo total nem margem.");
        else if (origemReposicao == OrigemValor.Cotacao && boiMagro!.Velha)
            avisos.Add($"A cotação do boi magro é de {boiMagro.DiasAtras} dias atrás: confira o preço de hoje.");
        if (diaria is null)
            avisos.Add(naConta.Count == 0
                ? "Sem dieta e sem diária: sem custo da comida nem margem."
                : "Falta o preço de algum alimento da dieta (ou a diária): sem custo da comida nem margem.");

        return new ProjecaoCiclo(dias, adaptacao, ciclo.DataEntrada.AddDays(dias), pi, pf, arrobasEntrada, arrobasFinais, reposicao, origemReposicao,
            diaria, origemDiaria, alimentacao, naConta, p.SanidadeReaisCabeca, p.FreteReaisCabeca, juros, custo, arroba, boiMagro, fatorVenda,
            cenarios, avisos);
    }

    /// <summary>
    /// O peso planejado de cada animal no dia <paramref name="dia"/> do ciclo (0 = dia da entrada), na mesma curva da
    /// projeção; depois da saída, o peso de saída.
    /// </summary>
    public static decimal PesoNoDia(DadosCiclo ciclo, IReadOnlyList<FasePlanejada> fases, ParametrosConfinamento p, int dia)
    {
        var (dias, _, peso) = Curva(ciclo, fases, p);
        return peso(Math.Clamp(dia, 0, dias));
    }

    /// <summary>
    /// Os dias do ciclo (pelo peso-alvo ou pela data de saída, até <see cref="DiasMaximo"/>), os dias de adaptação e o
    /// peso no dia t (0 = entrada): na adaptação o ganho é <c>fator_gmd_adaptacao</c> vezes o planejado; depois, o que
    /// falta para a média do ciclo fechar no planejado.
    /// </summary>
    private static (int Dias, int Adaptacao, Func<decimal, decimal> Peso) Curva(DadosCiclo ciclo, IReadOnlyList<FasePlanejada> fases,
        ParametrosConfinamento p)
    {
        var gmd = ciclo.GmdKg;
        var pi = ciclo.PesoEntradaKg;
        var dias = ciclo.PesoAlvoKg is { } alvo
            ? (int)Math.Ceiling((alvo - pi) / gmd)
            : ciclo.DataSaida!.Value.DayNumber - ciclo.DataEntrada.DayNumber;
        dias = Math.Clamp(dias, 1, DiasMaximo);
        var adaptacao = Math.Min(fases.Sum(f => f.Dias ?? 0), dias);
        var gmdAdaptacao = adaptacao < dias ? gmd * p.FatorGmdAdaptacao : gmd;
        var gmdDepois = adaptacao < dias ? (gmd * dias - gmdAdaptacao * adaptacao) / (dias - adaptacao) : gmd;
        return (dias, adaptacao, t => pi + gmdAdaptacao * Math.Min(t, adaptacao) + gmdDepois * Math.Max(0, t - adaptacao));
    }

    /// <summary>
    /// As fases gravadas do ciclo com os alimentos da fazenda (composição e preço em uso). O alimento que não está na
    /// lista (excluído depois que o ciclo encerrou) entra sem preço, pelo <paramref name="faltando"/>. Na ordem do cocho:
    /// palma, volumoso, concentrado, ureia e mineral.
    /// </summary>
    public static IReadOnlyList<FasePlanejada> Fases(IReadOnlyList<FaseDoCiclo> fases, IReadOnlyDictionary<long, AlimentoNaDieta> alimentos,
        Func<long, AlimentoNaDieta>? faltando = null) =>
        [.. fases.Select(f => new FasePlanejada(f.Fase, f.Dias, [.. f.Itens
            .Select(i => alimentos.TryGetValue(i.IngredienteId, out var a) ? new ItemDieta(a, i.PctMs)
                : faltando is not null ? new ItemDieta(faltando(i.IngredienteId), i.PctMs) : null)
            .OfType<ItemDieta>()
            .OrderBy(i => i.Alimento.Classe).ThenBy(i => i.Alimento.Nome, StringComparer.CurrentCultureIgnoreCase)]))];

    /// <summary>
    /// A reposição pela cotação do boi magro: por cabeça, na proporção do peso de referência (sem ele, o preço como está);
    /// por arroba, nas arrobas de entrada.
    /// </summary>
    public static decimal? ReposicaoDaCotacao(Cotacao cotacao, decimal pesoEntradaKg, ParametrosConfinamento p) => cotacao.Unidade switch
    {
        UnidadeCotacao.Cabeca => cotacao.PesoReferenciaKg is { } referencia && referencia > 0 ? cotacao.Preco * pesoEntradaKg / referencia : cotacao.Preco,
        _ => cotacao.Preco * pesoEntradaKg * p.RcEntradaPct / 100m / KgPorArroba,
    };

    /// <summary>
    /// Os erros do formulário do ciclo (campo → mensagem). Semiconfinamento e manutenção precisam do consumo no cocho ou da
    /// diária: o consumo do parâmetro é o do gado preso, que come tudo no cocho.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Validar(string? nome, ModalidadeCiclo? modalidade, CategoriaCotacao? categoria,
        int? cabecas, decimal? pesoEntrada, DateOnly? dataEntrada, decimal? gmd, bool? porPeso, decimal? pesoAlvo, DateOnly? dataSaida,
        decimal? consumo, decimal? reposicao, decimal? diaria, string? praca)
    {
        var erros = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(nome)) erros["Nome"] = "Dê um nome para a engorda, como \"Garrotes da seca\".";
        else if (nome.Trim().Length > 60) erros["Nome"] = "Use até 60 letras.";
        if (modalidade is null) erros["Modalidade"] = "Escolha o tipo de engorda.";
        if (categoria is null or CategoriaCotacao.BoiMagro) erros["Categoria"] = "Escolha como o gado vai ser vendido.";
        if (cabecas is null or < 1 or > ServicoDieta.CabecasMaximo) erros["Cabecas"] = "Informe quantas cabeças (de 1 a 100.000).";
        if (pesoEntrada is null || pesoEntrada < ServicoDieta.PesoMinimo || pesoEntrada > ServicoDieta.PesoMaximo)
            erros["PesoEntrada"] = "Informe o peso médio de entrada, de 100 a 1.000 kg.";
        if (dataEntrada is null) erros["DataEntrada"] = "Informe o dia da entrada.";
        if (gmd is null || gmd < 0 || gmd > 3) erros["Gmd"] = "Informe o ganho por dia, de 0 a 3 kg.";
        if (porPeso is null) erros["Objetivo"] = "Escolha se a saída é por peso ou por data.";
        else if (porPeso == true)
        {
            if (pesoAlvo is null || pesoAlvo < ServicoDieta.PesoMinimo || pesoAlvo > ServicoDieta.PesoMaximo)
                erros["PesoAlvo"] = "Informe o peso de saída, de 100 a 1.000 kg.";
            else if (pesoEntrada is { } pe && pesoAlvo <= pe) erros["PesoAlvo"] = "O peso de saída precisa ser maior que o de entrada.";
            else if (gmd is 0) erros["Gmd"] = "Sem ganho de peso o gado não chega ao peso de saída: informe o ganho ou escolha a data.";
            else if (pesoEntrada is { } e && gmd is { } g && g > 0 && Math.Ceiling((pesoAlvo.Value - e) / g) > DiasMaximo)
                erros["PesoAlvo"] = "Com esse ganho, o gado leva mais de dois anos para chegar a esse peso.";
        }
        else
        {
            if (dataSaida is null) erros["DataSaida"] = "Informe o dia da saída.";
            else if (dataEntrada is { } de && dataSaida <= de) erros["DataSaida"] = "A saída precisa ser depois da entrada.";
            else if (dataEntrada is { } de2 && dataSaida.Value.DayNumber - de2.DayNumber > DiasMaximo) erros["DataSaida"] = "Use até dois anos depois da entrada.";
        }
        if (consumo is not null && (consumo < 0.1m || consumo > 5m)) erros["Consumo"] = "Use de 0,1 a 5 (% do peso vivo).";
        else if (consumo is null && diaria is null && modalidade is ModalidadeCiclo.Semiconfinamento or ModalidadeCiclo.Manutencao)
            erros["Consumo"] = "No pasto com cocho, informe quanto o gado come no cocho (ou a diária).";
        if (reposicao is not null && (reposicao < 0 || reposicao > 100_000m)) erros["Reposicao"] = "Use de 0 a 100.000 reais por cabeça.";
        if (diaria is not null && (diaria < 0 || diaria > 1000m)) erros["Diaria"] = "Use de 0 a 1.000 reais por cabeça por dia.";
        if (!string.IsNullOrWhiteSpace(praca) && praca.Trim().Length is < 2 or > 80) erros["Praca"] = "Use de 2 a 80 letras.";
        return erros;
    }

    /// <summary>
    /// O resumo do produtor, sem sigla: quando fica pronto e com quanto, quanto sobra (ou falta) no preço de hoje, o preço
    /// que empata e os cenários; ou o que falta para a conta.
    /// </summary>
    public static IReadOnlyList<string> Resumo(ProjecaoCiclo projecao, int cabecas, FrasesConfinamento t, DateOnly hoje)
    {
        var frases = new List<string>
        {
            Frases.Preencher(t.CicloPronto, ("cabecas", ServicoCurral.Cabecas(cabecas, t)), ("data", Datas.PorExtenso(projecao.DataSaida, hoje)),
                ("peso", Numeros.Inteiro((int)Math.Round(projecao.PesoFinalKg / 5m, MidpointRounding.AwayFromZero) * 5))),
        };
        if (projecao.Arroba is null) frases.Add(t.CicloSemArroba);
        else if (projecao.Reposicao is null) frases.Add(t.CicloSemReposicao);
        else if (projecao.Diaria is null) frases.Add(t.CicloSemDiaria);
        if (projecao.Hoje is { } hojeCenario)
        {
            frases.Add(Resultado(hojeCenario, cabecas, t));
            if (projecao.PrecoEquilibrio is { } equilibrio)
                frases.Add(Frases.Preencher(t.CicloEquilibrio, ("preco", Redondo(equilibrio, 1))));
            var (cai, sobe) = (projecao.Cenarios[0], projecao.Cenarios[2]);
            frases.Add(Frases.Preencher(t.CicloCenarios, ("caindo", Redondo(cai.PrecoArroba, 1)), ("resultadoCaindo", Valor(cai.ResultadoCabeca, t)),
                ("subindo", Redondo(sobe.PrecoArroba, 1)), ("resultadoSubindo", Valor(sobe.ResultadoCabeca, t))));
        }
        if (projecao.Arroba is { Velha: true } velha)
            frases.Add(Frases.Preencher(t.CicloArrobaVelha, ("data", Datas.PorExtenso(velha.Cotacao.Data, hoje))));
        return frases;
    }

    /// <summary>
    /// O cocho de cada fase em palavras do produtor ("Do dia 2 ao dia 6: 20 kg de palma forrageira, … por cabeça por
    /// dia."), no peso médio da fase.
    /// </summary>
    public static IReadOnlyList<string> NoCocho(ProjecaoCiclo projecao, FrasesConfinamento t) =>
        [.. projecao.Fases.Select(f =>
        {
            var quando = f.Fase == FaseDieta.Terminacao && f.DiaFim == projecao.Dias ? Frases.Preencher(t.FaseFinal, ("de", f.DiaInicio))
                : f.Dias == 1 ? Frases.Preencher(t.FaseDia, ("de", f.DiaInicio))
                : Frases.Preencher(t.FaseDias, ("de", f.DiaInicio), ("ate", f.DiaFim));
            return Frases.Preencher(t.FaseCocho, ("quando", quando),
                ("lista", ServicoDieta.Lista(f.Dieta.Itens.Select(i => (i.Item.Alimento.Nome, i.KgMn)), t)));
        })];

    private static string Resultado(CenarioPreco cenario, int cabecas, FrasesConfinamento t)
    {
        var preco = Redondo(cenario.PrecoArroba, 1);
        var porCabeca = Math.Round(cenario.ResultadoCabeca / 10m, MidpointRounding.AwayFromZero) * 10m;
        if (porCabeca == 0) return Frases.Preencher(t.CicloEmpata, ("preco", preco));
        var modelo = porCabeca > 0 ? (cabecas > 1 ? t.CicloSobraLote : t.CicloSobra) : (cabecas > 1 ? t.CicloFaltaLote : t.CicloFalta);
        // O lote é o valor por cabeça já arredondado vezes as cabeças: as duas contas batem para quem lê
        return Frases.Preencher(modelo, ("preco", preco), ("valor", Redondo(Math.Abs(porCabeca), 1)),
            ("lote", Redondo(Math.Abs(porCabeca) * cabecas, 1)));
    }

    private static string Valor(decimal resultado, FrasesConfinamento t)
    {
        var redondo = Math.Round(resultado / 10m, MidpointRounding.AwayFromZero) * 10m;
        return redondo == 0 ? t.ValorZero
            : Frases.Preencher(redondo > 0 ? t.ValorSobra : t.ValorFalta, ("valor", Redondo(Math.Abs(resultado), 10)));
    }

    /// <summary>"R$ 660": o valor em reais inteiros, arredondado para o múltiplo de <paramref name="passo"/>.</summary>
    public static string Redondo(decimal valor, int passo) =>
        "R$ " + Numeros.Inteiro((int)(Math.Round(valor / passo, MidpointRounding.AwayFromZero) * passo));

    private static string Kg(decimal valor) => Numeros.Kg(Math.Round(valor, 2, MidpointRounding.AwayFromZero));
}
