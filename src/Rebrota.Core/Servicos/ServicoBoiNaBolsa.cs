using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Quanto a praça da região costuma ficar da bolsa: a média de (praça − bolsa) nos dias com preço nos dois. A bolsa é
/// a do mês do pregão, que no vencimento fecha no preço de São Paulo. Negativa: a região abaixo da bolsa.
/// </summary>
public sealed record DiferencaDaRegiao(decimal Valor, int Dias);

/// <summary>Um mês de entrega: o preço na bolsa e, com a diferença da região medida, perto de quanto fica na região.</summary>
public sealed record MesNaBolsa(DateOnly Mes, decimal Bolsa, decimal? NaRegiao);

/// <summary>
/// O boi gordo na bolsa na tela "Mercado do boi" (fase 0b, sem licença: o Boletim Diário público da B3). Regra pura:
/// recebe a curva do último pregão, o histórico da praça e o da bolsa; não prevê nada, só mostra o preço que a bolsa
/// paga hoje por cada mês de entrega e, com a diferença medida, perto de quanto isso fica na região.
/// </summary>
public static class ServicoBoiNaBolsa
{
    /// <summary>Quantos meses de entrega a tela mostra.</summary>
    public const int MesesNaTela = 6;

    /// <summary>A diferença da região só com pelo menos tantos dias comparados; com menos, "ainda juntando".</summary>
    public const int MinimoDias = 10;

    /// <summary>A comparação olha os últimos tantos dias.</summary>
    public const int JanelaDias = 120;

    /// <summary>Preço da praça até tantos dias antes do pregão vale para o pregão (a praça não tem preço todo dia).</summary>
    public const int FolgaDaPraca = 3;

    /// <summary>Fechamento da bolsa mais velho que isso (em dias corridos) ganha o aviso da idade.</summary>
    public const int DiasParaVelho = 5;

    /// <summary>Fechamento mais velho que isso (em dias corridos) sai da tela: a bolsa foi desligada ou parou de responder.</summary>
    public const int DiasParaSumir = 30;

    /// <summary>A curva que ainda vale mostrar (vazia: nenhuma lida, ou o último fechamento passou de <see cref="DiasParaSumir"/> dias).</summary>
    public static IReadOnlyList<PrecoFuturo> QueVale(IReadOnlyList<PrecoFuturo> curva, DateOnly hoje) =>
        curva.Count > 0 && hoje.DayNumber - curva.Max(c => c.Pregao).DayNumber <= DiasParaSumir ? curva : [];

    /// <summary>
    /// A diferença da região (nula: nenhum dia para comparar). Para cada pregão, vale o preço mais novo da praça do
    /// mesmo dia ou de até <see cref="FolgaDaPraca"/> dias antes.
    /// </summary>
    public static DiferencaDaRegiao? Diferenca(IEnumerable<PrecoDoDia> praca, IEnumerable<PrecoDoDia> bolsa, DateOnly hoje)
    {
        var inicio = hoje.AddDays(-JanelaDias);
        var precos = praca.Where(p => p.Data >= inicio.AddDays(-FolgaDaPraca) && p.Data <= hoje).OrderBy(p => p.Data).ToList();
        var diferencas = new List<decimal>();
        foreach (var b in bolsa.Where(b => b.Data >= inicio && b.Data <= hoje))
        {
            var p = precos.LastOrDefault(x => x.Data <= b.Data && x.Data >= b.Data.AddDays(-FolgaDaPraca));
            if (p is not null) diferencas.Add(p.Preco - b.Preco);
        }
        return diferencas.Count == 0 ? null : new(Math.Round(diferencas.Average(), 0, MidpointRounding.AwayFromZero), diferencas.Count);
    }

    /// <summary>A diferença que já vale para estimar a região (com pelo menos <see cref="MinimoDias"/> dias).</summary>
    public static DiferencaDaRegiao? QueVale(DiferencaDaRegiao? diferenca) => diferenca is { Dias: >= MinimoDias } ? diferenca : null;

    /// <summary>Os próximos meses de entrega (do mês de hoje em diante), até <paramref name="meses"/>.</summary>
    public static IReadOnlyList<MesNaBolsa> Curva(IEnumerable<PrecoFuturo> curva, DiferencaDaRegiao? diferenca, DateOnly hoje, int meses = MesesNaTela)
    {
        var mesDeHoje = new DateOnly(hoje.Year, hoje.Month, 1);
        var vale = QueVale(diferenca);
        return [.. curva.Where(c => c.Vencimento >= mesDeHoje).OrderBy(c => c.Vencimento).Take(meses)
            .Select(c => new MesNaBolsa(c.Vencimento, c.Ajuste, vale is null ? null : c.Ajuste + vale.Valor))];
    }

    /// <summary>O mês de entrega da venda do lote (nulo: a bolsa ainda não negocia aquele mês).</summary>
    public static MesNaBolsa? DaVenda(IEnumerable<PrecoFuturo> curva, DiferencaDaRegiao? diferenca, DateOnly venda)
    {
        var mes = new DateOnly(venda.Year, venda.Month, 1);
        var vale = QueVale(diferenca);
        return curva.FirstOrDefault(c => c.Vencimento == mes) is { } c ? new(c.Vencimento, c.Ajuste, vale is null ? null : c.Ajuste + vale.Valor) : null;
    }

    // ---------------------------------------------------------------------------------------------------- frases

    /// <summary>"Março", "março de 2027": o mês de entrega.</summary>
    public static string Mes(DateOnly mes, DateOnly hoje) => Datas.MesPorExtenso(mes.Year, mes.Month, hoje.Year);

    /// <summary>"Para setembro de 2027, a bolsa paga R$ 409 (perto de R$ 307 na sua região)".</summary>
    public static string DoLote(MesNaBolsa m, DateOnly hoje, FrasesMercado t) =>
        m.NaRegiao is { } regiao
            ? Preencher(t.BolsaLoteRegiao, ("mes", Mes(m.Mes, hoje)), ("preco", Numeros.ReaisRedondo(m.Bolsa)), ("regiao", Numeros.ReaisRedondo(regiao)))
            : Preencher(t.BolsaLote, ("mes", Mes(m.Mes, hoje)), ("preco", Numeros.ReaisRedondo(m.Bolsa)));

    /// <summary>"Na sua região, a arroba ficou em média R$ 98 abaixo da bolsa (18 dias comparados)" ou "ainda juntando".</summary>
    public static string Regiao(DiferencaDaRegiao? diferenca, FrasesMercado t) =>
        QueVale(diferenca) is { } d
            ? Preencher(d.Valor <= 0 ? t.BolsaDiferencaAbaixo : t.BolsaDiferencaAcima, ("valor", Numeros.ReaisRedondo(Math.Abs(d.Valor))), ("dias", d.Dias))
            : Preencher(t.BolsaJuntando, ("dias", diferenca?.Dias ?? 0), ("minimo", MinimoDias));

    /// <summary>"Na bolsa (B3): R$ 398 para dezembro · fechamento de 7 de dezembro" (o cartão do preço).</summary>
    public static string Agora(MesNaBolsa m, DateOnly pregao, DateOnly hoje, FrasesMercado t) =>
        Preencher(t.BolsaAgora, ("mes", Mes(m.Mes, hoje)), ("preco", Numeros.ReaisRedondo(m.Bolsa)), ("data", Datas.PorExtenso(pregao, hoje)));

    /// <summary>A região "parecida com a bolsa" até esta porcentagem do preço da bolsa, para cima ou para baixo.</summary>
    public const decimal ParecidaPct = 1m;

    /// <summary>
    /// O cenário da bolsa numa linha (o Início): o preço de agora e o de daqui a alguns meses e, com o preço da praça
    /// ainda valendo, onde a região está em relação à bolsa. Nulo sem bolsa ou com o fechamento velho: no Início só
    /// entra número atual.
    /// </summary>
    public static string? Cenario(IReadOnlyList<MesNaBolsa> bolsa, DateOnly pregao, PracaComPreco? praca, DateOnly hoje, FrasesMercado t)
    {
        if (bolsa.Count == 0 || Velho(pregao, hoje, t) is not null) return null;
        var (agora, depois) = (bolsa[0], bolsa[^1]);
        var texto = bolsa.Count == 1
            ? Preencher(t.CenarioBolsaUm, ("data", Datas.PorExtenso(pregao, hoje)), ("agora", Numeros.ReaisRedondo(agora.Bolsa)), ("mes", Mes(agora.Mes, hoje)))
            : Preencher(t.CenarioBolsa, ("data", Datas.PorExtenso(pregao, hoje)), ("agora", Numeros.ReaisRedondo(agora.Bolsa)), ("mes", Mes(agora.Mes, hoje)),
                ("depois", Numeros.ReaisRedondo(depois.Bolsa)), ("mesDepois", Mes(depois.Mes, hoje)));
        if (praca is not { Velha: false }) return texto;
        var diferenca = Math.Round(praca.Preco - agora.Bolsa, 0, MidpointRounding.AwayFromZero);
        var regiao = Math.Abs(diferenca) <= agora.Bolsa * ParecidaPct / 100m ? t.CenarioIgual
            : Preencher(diferenca > 0 ? t.CenarioAcima : t.CenarioAbaixo, ("valor", Numeros.ReaisRedondo(Math.Abs(diferenca))));
        return $"{texto} {regiao}";
    }

    /// <summary>"Fonte: bolsa B3, fechamento de 7 de dezembro."</summary>
    public static string Fonte(DateOnly pregao, DateOnly hoje, FrasesMercado t) => Preencher(t.BolsaFonte, ("data", Datas.PorExtenso(pregao, hoje)));

    /// <summary>"Fechamento de 9 dias atrás." quando a bolsa não foi lida há dias (nulo: recente).</summary>
    public static string? Velho(DateOnly pregao, DateOnly hoje, FrasesMercado t) =>
        hoje.DayNumber - pregao.DayNumber > DiasParaVelho ? Preencher(t.BolsaVelha, ("dias", hoje.DayNumber - pregao.DayNumber)) : null;
}
