using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// "O suplemento se paga?", sem banco e sem tela. Do preço do kg do suplemento (o proteico energético a R$ 2,80) e de
/// quanto o animal come (0,3% do peso, por exemplo): o custo por animal por dia e por mês, o ganho a mais por dia que paga
/// esse custo pela arroba (o kg vivo vale a arroba ÷ <see cref="ConfiguracaoGado.KgPorArroba"/>), o custo de cada arroba
/// ganha em cada ganho e a diferença para outra dose (subir de 0,3% para 0,5%). Com o ganho com o suplemento e só com o
/// sal, se o suplemento se paga e quanto sobra ou falta por mês. Olha só o suplemento (o sal que deixa de dar não entra).
/// </summary>
public sealed class ServicoSuplementoQuePaga(Frases frases, ConfiguracaoGado configuracao)
{
    /// <summary>Doses sugeridas: a do proteico energético e a de comparar.</summary>
    public const decimal PctPadrao = 0.3m;
    public const decimal OutraPctPadrao = 0.5m;

    /// <summary>O que se dá em % do peso, na ordem em que se procura no lote e no estoque (o sal é a base da comparação).</summary>
    public static readonly TipoSuplemento[] Tipos = [TipoSuplemento.ProteicoEnergetico, TipoSuplemento.Proteinado, TipoSuplemento.Racao, TipoSuplemento.Outro];

    /// <summary>O suplemento principal do lote: o primeiro em uso, com preço, na ordem de <see cref="Tipos"/> (nulo: nenhum).</summary>
    public static Suplemento? Principal(IEnumerable<Suplemento>? suplementos) =>
        (suplementos ?? []).Where(s => s is { EmUso: true, PrecoKg: > 0, KgDiaPorAnimal: > 0 } && Tipos.Contains(s.Tipo))
            .OrderBy(s => Array.IndexOf(Tipos, s.Tipo)).FirstOrDefault();

    /// <summary>
    /// A dose de um suplemento que o lote já come (o consumo em kg vira % do peso de hoje): o custo do dia e o ganho a
    /// mais que paga (nula: sem peso ou sem preço).
    /// </summary>
    public DoseSuplemento? DoLote(Suplemento s, decimal? pesoKg, decimal? arroba) =>
        pesoKg is > 0 && s.PrecoKg is > 0 && s.KgDiaPorAnimal > 0
            ? Calcular(new EntradaSuplemento(pesoKg.Value, s.PrecoKg.Value, s.KgDiaPorAnimal / pesoKg.Value * 100m, null, arroba)).Dose
            : null;

    /// <summary>Os ganhos da tabela (kg por dia), além do que o produtor informar.</summary>
    public static readonly decimal[] GanhosDaTabela = [0.25m, 0.35m, 0.45m, 0.55m, 0.65m];

    private FrasesSuplementoPaga Textos => frases.SuplementoPaga;

    public decimal KgPorArroba => configuracao.KgPorArroba;

    public ProjecaoSuplemento Calcular(EntradaSuplemento e)
    {
        decimal? valorKg = e.Arroba is > 0 ? e.Arroba.Value / KgPorArroba : null;
        DoseSuplemento Dose(decimal pct)
        {
            var kgDia = e.PesoKg * pct / 100m;
            var custoDia = kgDia * e.PrecoKg;
            return new(pct, Math.Round(kgDia, 3, MidpointRounding.AwayFromZero), Math.Round(custoDia, 2, MidpointRounding.AwayFromZero),
                Math.Round(custoDia * 30, 2, MidpointRounding.AwayFromZero), valorKg is { } v ? custoDia / v : null);
        }
        var dose = Dose(e.Pct);
        var outra = e.OutraPct is { } o && o != e.Pct ? Dose(o) : null;
        decimal CustoArroba(DoseSuplemento d, decimal ganho) =>
            Math.Round(e.PesoKg * d.Pct / 100m * e.PrecoKg / ganho * KgPorArroba, 2, MidpointRounding.AwayFromZero);
        var ganhos = GanhosDaTabela.Select(g => (Ganho: g, DoProdutor: false)).ToList();
        if (e.GanhoCom is { } com and > 0 && !GanhosDaTabela.Contains(com)) ganhos.Add((com, true));
        var tabela = ganhos.OrderBy(g => g.Ganho)
            .Select(g => new LinhaCustoDaArroba(g.Ganho, CustoArroba(dose, g.Ganho), outra is null ? null : CustoArroba(outra, g.Ganho),
                g.DoProdutor || g.Ganho == e.GanhoCom)).ToList();
        return new(e, dose, outra, valorKg, tabela) { CustoArrobaGanha = e.GanhoCom is > 0 ? CustoArroba(dose, e.GanhoCom.Value) : null };
    }

    /// <summary>Gramas arredondados de 5 em 5 ("110 g"): a conta é uma estimativa, não uma balança.</summary>
    public static string Gramas(decimal kg) => $"{Numeros.Inteiro((int)(Math.Round(kg * 1000m / 5m, MidpointRounding.AwayFromZero) * 5))} g";

    /// <summary>"0,3%".</summary>
    public static string Pct(decimal pct) => $"{pct.ToString("0.##", Numeros.PtBr)}%";

    /// <summary>"0,54 kg" ou, abaixo de 1 kg, "540 g".</summary>
    public static string Consumo(decimal kg) => kg < 1 ? $"{Numeros.Inteiro((int)Math.Round(kg * 1000m, MidpointRounding.AwayFromZero))} g" : Numeros.Kg(Math.Round(kg, 2));

    // ---------------------------------------------------------------------------------------------------- frases

    /// <summary>"R$ 1,51 por dia por animal".</summary>
    public string CustoDia(DoseSuplemento d) => Preencher(Textos.CustoDia, ("valor", Numeros.Reais(d.CustoDia)));

    /// <summary>"cerca de R$ 45 por mês".</summary>
    public string CustoMes(DoseSuplemento d) => Preencher(Textos.CustoMes, ("valor", Numeros.ReaisRedondo(d.CustoMes)));

    /// <summary>"Se paga com 110 g a mais de ganho por dia" (nulo: sem a arroba).</summary>
    public string? SePagaCom(DoseSuplemento d) => d.GanhoQuePaga is { } g ? Preencher(Textos.SePagaCom, ("g", Gramas(g))) : null;

    /// <summary>"0,3% de 180 kg: 540 g por animal por dia."</summary>
    public string AjudaConsumo(decimal pct, decimal pesoKg) =>
        Preencher(Textos.AjudaConsumo, ("pct", Pct(pct)), ("peso", Numeros.Kg(pesoKg)), ("kg", Consumo(pesoKg * pct / 100m)));

    /// <summary>A comparação com a outra dose (nula: sem comparar ou sem a arroba).</summary>
    public string? Comparacao(ProjecaoSuplemento p) => p is { Outra: { } outra, DiferencaDia: { } dif, GanhoQuePagaDiferenca: { } g }
        ? Preencher(dif >= 0 ? Textos.Subir : Textos.Baixar, ("pct", Pct(outra.Pct)), ("valor", Numeros.Reais(Math.Abs(dif))), ("g", Gramas(g)))
        : null;

    /// <summary>"Dá 150 g a mais por dia: sobram R$ 16 por animal por mês." (nulo: falta um dos ganhos ou a arroba).</summary>
    public string? Veredito(ProjecaoSuplemento p) => p is { GanhoAMais: { } aMais, SobraMes: { } sobra }
        ? Preencher(sobra >= 0 ? Textos.Sobra : Textos.FaltaPagar, ("g", Gramas(aMais)), ("valor", Numeros.ReaisRedondo(Math.Abs(sobra))))
        : null;

    /// <summary>"Cada arroba ganha sai a R$ 101 de suplemento." (nulo: sem o ganho com o suplemento).</summary>
    public string? CustoArroba(ProjecaoSuplemento p) =>
        p.CustoArrobaGanha is { } c ? Preencher(Textos.CustoArroba, ("valor", Numeros.ReaisRedondo(c))) : null;

    /// <summary>A linha do suplemento no lote: o custo do dia e, com a arroba, o ganho a mais que paga.</summary>
    public string NoLote(DoseSuplemento d) => d.GanhoQuePaga is { } g
        ? Preencher(Textos.NoLote, ("valor", Numeros.Reais(d.CustoDia)), ("g", Gramas(g)))
        : Preencher(Textos.NoLoteSemArroba, ("valor", Numeros.Reais(d.CustoDia)), ("mes", Numeros.ReaisRedondo(d.CustoMes)));

    /// <summary>"Como funciona", com os kg por arroba da fazenda.</summary>
    public string ComoFunciona => Preencher(Textos.ComoFunciona, ("kg", Numeros.UmaCasa(KgPorArroba)));

    // ---------------------------------------------------------------------------------------------------- validação

    /// <summary>Erros por campo: Preco, Peso, Pct, OutraPct, Arroba, GanhoCom, GanhoSal (só os que vieram).</summary>
    public Dictionary<string, string> Validar(decimal? preco, decimal? peso, decimal? pct, decimal? outraPct, decimal? arroba, decimal? ganhoCom, decimal? ganhoSal)
    {
        var t = Textos;
        var erros = new Dictionary<string, string>();
        if (preco is null or <= 0 or > 1_000) erros["Preco"] = t.ErroPreco;
        if (peso is null or < 30 or > 1_200) erros["Peso"] = t.ErroPeso;
        if (pct is null or < 0.05m or > 3) erros["Pct"] = t.ErroConsumo;
        if (outraPct is < 0.05m or > 3) erros["OutraPct"] = t.ErroConsumo;
        if (arroba is <= 0 or > 10_000) erros["Arroba"] = t.ErroArroba;
        if (ganhoCom is < 0 or > 3) erros["GanhoCom"] = t.ErroGanho;
        if (ganhoSal is < 0 or > 3) erros["GanhoSal"] = t.ErroGanho;
        return erros;
    }
}
