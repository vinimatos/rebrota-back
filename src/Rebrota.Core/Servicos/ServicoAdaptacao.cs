using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Uma fase do plano de alimentação: os dias (nulo na dieta final, que vai até a saída), os alimentos com a parte de cada
/// um (% da matéria seca), o concentrado (tudo o que não é palma nem volumoso com fibra) e a ureia.
/// </summary>
public sealed record FasePlanejada(FaseDieta Fase, int? Dias, IReadOnlyList<ItemDieta> Itens)
{
    public decimal ConcentradoPct => Itens.Where(i => !i.Alimento.Classe.Volumoso()).Sum(i => i.PctMs);
    public decimal UreiaPct => Itens.Where(i => i.Alimento.Classe == ClasseIngrediente.Ureia).Sum(i => i.PctMs);
}

/// <summary>O plano de adaptação: as fases na ordem (a última é a dieta final) e os avisos de subida brusca de concentrado.</summary>
public sealed record PlanoDeAdaptacao(IReadOnlyList<FasePlanejada> Fases, IReadOnlyList<string> Avisos)
{
    /// <summary>Os dias até a dieta final (recepção e adaptação).</summary>
    public int DiasDeAdaptacao => Fases.Sum(f => f.Dias ?? 0);
}

/// <summary>
/// O plano de adaptação gerado da dieta final, sem banco (documento: "Adaptação à dieta"). Gado preso (terminação e
/// seca): recepção (<c>dias_recepcao</c>, só o volumoso da dieta, sem concentrado nem ureia), depois três fases de
/// <c>dias_por_fase_adaptacao</c> dias com o concentrado de cada fase (<c>concentrado_faseN_pct</c>, nunca acima do da
/// dieta final) e a ureia em <c>ureia_faseN_pct</c> da dose final. O volumoso, o concentrado sem ureia e a ureia
/// mantêm entre si a proporção da dieta final. Pasto e cocho (semiconfinamento e manutenção): só a ureia sobe em fases;
/// sem ureia, vai direto à dieta final.
/// </summary>
public static class ServicoAdaptacao
{
    public static PlanoDeAdaptacao Gerar(IReadOnlyList<ItemDieta> final, ModalidadeCiclo modalidade, ParametrosConfinamento p)
    {
        var final_ = new FasePlanejada(FaseDieta.Terminacao, null, final);
        if (final.Count == 0) return new([final_], []);

        decimal Soma(Func<ItemDieta, bool> filtro) => final.Where(filtro).Sum(i => i.PctMs);
        var volumoso = Soma(i => i.Alimento.Classe.Volumoso());
        var ureia = Soma(i => i.Alimento.Classe == ClasseIngrediente.Ureia);
        var outros = Soma(i => !i.Alimento.Classe.Volumoso() && i.Alimento.Classe != ClasseIngrediente.Ureia);
        var concentrado = outros + ureia;
        var diasFase = Math.Max(1, (int)Math.Round(p.DiasPorFaseAdaptacao, MidpointRounding.AwayFromZero));
        var diasRecepcao = (int)Math.Round(p.DiasRecepcao, MidpointRounding.AwayFromZero);
        decimal[] concentradoFase = [p.ConcentradoFase1Pct, p.ConcentradoFase2Pct, p.ConcentradoFase3Pct];
        decimal[] ureiaFase = [p.UreiaFase1Pct, p.UreiaFase2Pct, p.UreiaFase3Pct];
        FaseDieta[] nomes = [FaseDieta.Adaptacao1, FaseDieta.Adaptacao2, FaseDieta.Adaptacao3];

        var fases = new List<FasePlanejada>();
        var preso = modalidade.Preso();
        if (!preso && ureia == 0) return new([final_], []);

        if (preso && diasRecepcao > 0 && volumoso > 0)
            fases.Add(new(FaseDieta.Recepcao, diasRecepcao, Escalar(final, volumoso: 100m / volumoso, outros: 0, ureia: 0)));

        for (var k = 0; k < 3; k++)
        {
            var ureiaK = ureia * ureiaFase[k] / 100m;
            decimal outrosK, volumosoK;
            if (preso && volumoso > 0)
            {
                var concentradoK = Math.Min(concentradoFase[k], concentrado);
                ureiaK = Math.Min(ureiaK, concentradoK);
                outrosK = outros > 0 ? concentradoK - ureiaK : 0;
                volumosoK = 100m - outrosK - ureiaK;
            }
            else
            {
                // Sem volumoso para segurar (ou pasto e cocho): o resto da mistura completa o que a ureia deixou
                var resto = volumoso + outros;
                volumosoK = resto > 0 ? (100m - ureiaK) * volumoso / resto : 0;
                outrosK = resto > 0 ? (100m - ureiaK) * outros / resto : 0;
            }
            fases.Add(new(nomes[k], diasFase, Escalar(final,
                volumoso: volumoso > 0 ? volumosoK / volumoso : 0,
                outros: outros > 0 ? outrosK / outros : 0,
                ureia: ureia > 0 ? ureiaK / ureia : 0)));
        }
        fases.Add(final_);

        return new(fases, Saltos(fases, modalidade, p));
    }

    /// <summary>
    /// Os avisos de subida brusca de concentrado entre fases seguidas (fora a recepção, que não tem concentrado), acima de
    /// <c>acidose_salto_max_pp</c> pontos. Só no gado preso.
    /// </summary>
    public static IReadOnlyList<string> Saltos(IReadOnlyList<FasePlanejada> fases, ModalidadeCiclo modalidade, ParametrosConfinamento p)
    {
        var avisos = new List<string>();
        if (!modalidade.Preso()) return avisos;
        var semRecepcao = fases.Where(f => f.Fase != FaseDieta.Recepcao).ToList();
        for (var i = 1; i < semRecepcao.Count; i++)
        {
            var salto = semRecepcao[i].ConcentradoPct - semRecepcao[i - 1].ConcentradoPct;
            if (salto > p.AcidoseSaltoMaxPp)
                avisos.Add($"Da {semRecepcao[i - 1].Fase.Nome().ToLowerInvariant()} ({ServicoDieta.Pct(semRecepcao[i - 1].ConcentradoPct)} de concentrado) " +
                    $"para a {semRecepcao[i].Fase.Nome().ToLowerInvariant()} ({ServicoDieta.Pct(semRecepcao[i].ConcentradoPct)}) o concentrado sobe " +
                    $"{ServicoDieta.Pct(salto).TrimEnd('%')} pontos de uma vez: acima de {CatalogoParametros.Formatar(p.AcidoseSaltoMaxPp)} pontos há risco " +
                    "de acidose. Suba o concentrado das fases nos números do confinamento ou faça a mudança aos poucos.");
        }
        return avisos;
    }

    /// <summary>
    /// Multiplica cada grupo (volumoso, concentrado sem ureia, ureia) pelo seu fator, tira o que zerou e arredonda em duas
    /// casas, acertando a diferença no maior para a soma fechar 100.
    /// </summary>
    private static List<ItemDieta> Escalar(IReadOnlyList<ItemDieta> final, decimal volumoso, decimal outros, decimal ureia)
    {
        var itens = final.Select(i => i with
        {
            PctMs = Math.Round(i.PctMs * (i.Alimento.Classe.Volumoso() ? volumoso : i.Alimento.Classe == ClasseIngrediente.Ureia ? ureia : outros), 2,
                MidpointRounding.AwayFromZero),
        }).Where(i => i.PctMs > 0).ToList();
        var diferenca = 100m - itens.Sum(i => i.PctMs);
        if (diferenca != 0 && itens.Count > 0)
        {
            var maior = itens.IndexOf(itens.MaxBy(i => i.PctMs)!);
            itens[maior] = itens[maior] with { PctMs = itens[maior].PctMs + diferenca };
        }
        return itens;
    }
}
