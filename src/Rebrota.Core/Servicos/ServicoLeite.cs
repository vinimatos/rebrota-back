using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// O leite do lote na última semana: o último lançamento, em quantos dias houve leite lançado, a média por dia e por
/// animal ordenhado e a mesma média na semana anterior (com a variação, quando as duas semanas têm dias suficientes).
/// </summary>
public sealed record ResumoLeite(ProducaoLeite? Ultimo, int Dias, decimal? LitrosDia, decimal? PorAnimal, decimal? LitrosDiaAntes, decimal? VariacaoPct)
{
    public bool SemLeite => Ultimo is null;
}

/// <summary>
/// Quanto a comida do trato custa por dia e por litro de leite. <see cref="FaltaPreco"/>: algum item em uso não tem preço
/// (nem no registro, nem numa compra); <see cref="SemComida"/>: nada lançado em "O que ele come".
/// </summary>
public sealed record CustoDoLitro(decimal? ComidaDia, decimal? PorLitro, bool FaltaPreco, bool SemComida);

/// <summary>O leite de um mês na fazenda: litros lançados (todos os lotes), litros vendidos e o valor recebido.</summary>
public sealed record MesDoLeite(int Ano, int Mes, decimal Produzido, decimal Vendido, decimal Valor)
{
    public decimal? PrecoLitro => Vendido > 0 ? Valor / Vendido : null;
}

/// <summary>Um lote de leite com o leite lançado (para os pontos de atenção e o resumo da fazenda).</summary>
public sealed record LoteComLeite(Guid LoteId, string Nome, IReadOnlyList<ProducaoLeite> Producoes);

/// <summary>
/// Regras do leite, sem banco e sem tela. Sempre com os números que o produtor lança; com pouco dado, nada de número.
/// <list type="bullet">
/// <item>A média é dos dias com leite lançado nos últimos <see cref="DiasDaMedia"/> dias (o dia sem lançamento não
/// conta como zero: o vaqueiro pode ter esquecido de lançar).</item>
/// <item>A variação compara com os 7 dias anteriores, e só com pelo menos <see cref="MinimoDeDias"/> dias em cada semana.
/// Queda de <see cref="ConfiguracaoLeite.QuedaDeAtencaoPct"/>% ou mais vai para "O que merece sua atenção?".</item>
/// <item>O custo por litro é só a comida do trato (o que o lote recebe no cocho, pelo preço do registro ou da última
/// compra): não conta o pasto.</item>
/// <item>O preço do litro é a média das vendas dos últimos <see cref="DiasDoPreco"/> dias (ou a última venda).</item>
/// </list>
/// </summary>
public sealed class ServicoLeite(Frases frases, ConfiguracaoLeite configuracao)
{
    public const int DiasDaMedia = 7;
    public const int MinimoDeDias = 3;
    public const int DiasDoPreco = 90;
    /// <summary>Sem lançamento há mais que isso, a ficha do lote pede o leite de hoje.</summary>
    public const int DiasSemLancar = 3;

    private FrasesLeite Textos => frases.Leite;

    public static ResumoLeite Resumir(IEnumerable<ProducaoLeite> producoes, DateOnly hoje)
    {
        var lista = producoes.Where(p => p.Data <= hoje).OrderByDescending(p => p.Data).ToList();
        if (lista.Count == 0) return new(null, 0, null, null, null, null);
        var semana = Janela(lista, hoje);
        var antes = Janela(lista, hoje.AddDays(-DiasDaMedia));
        decimal? Media(IReadOnlyList<ProducaoLeite> dias) => dias.Count == 0 ? null : dias.Average(p => p.Litros);
        decimal? variacao = semana.Count >= MinimoDeDias && antes.Count >= MinimoDeDias && Media(antes) is > 0 and var a
            ? Math.Round((Media(semana)!.Value - a) / a * 100, 1, MidpointRounding.AwayFromZero)
            : null;
        return new(lista[0], semana.Count, Media(semana), semana.Count == 0 ? null : semana.Sum(p => p.Litros) / semana.Sum(p => p.Animais),
            Media(antes), variacao);
    }

    /// <summary>Os lançamentos de [fim − 6, fim].</summary>
    private static List<ProducaoLeite> Janela(IEnumerable<ProducaoLeite> lista, DateOnly fim) =>
        [.. lista.Where(p => p.Data <= fim && p.Data > fim.AddDays(-DiasDaMedia))];

    /// <summary>A comida do trato por dia (kg por animal × animais × preço) e por litro, com o leite do dia.</summary>
    public static CustoDoLitro Custo(IEnumerable<Suplemento> emUso, int animais, IReadOnlyList<CompraRacao> compras, decimal? litrosDia)
    {
        var itens = emUso.ToList();
        if (itens.Count == 0) return new(null, null, false, true);
        var total = 0m;
        foreach (var s in itens)
        {
            var preco = s.PrecoKg ?? compras.Where(c => c.Produto.Chave == new ProdutoRacao(s.Tipo, s.Nome).Chave && c.Valor > 0)
                .OrderBy(c => c.Data).ThenBy(c => c.Id).LastOrDefault()?.PrecoKg;
            if (preco is null) return new(null, null, true, false);
            total += s.KgDiaPorAnimal * animais * preco.Value;
        }
        return new(total, litrosDia is > 0 ? total / litrosDia.Value : null, false, false);
    }

    /// <summary>Preço do litro: a média (pelos litros) das vendas dos últimos 90 dias; sem elas, a última venda. Nulo sem venda.</summary>
    public static decimal? PrecoDoLitro(IEnumerable<VendaLeite> vendas, DateOnly hoje)
    {
        var ate = vendas.Where(v => v.Data <= hoje).ToList();
        var recentes = ate.Where(v => v.Data > hoje.AddDays(-DiasDoPreco)).ToList();
        if (recentes.Count > 0) return recentes.Sum(v => v.Valor) / recentes.Sum(v => v.Litros);
        return ate.OrderBy(v => v.Data).ThenBy(v => v.Id).LastOrDefault()?.PrecoLitro;
    }

    /// <summary>As frases do leite na ficha do lote, sem dinheiro (o vaqueiro vê): média, por animal, variação e o lembrete.</summary>
    public IReadOnlyList<string> FrasesDoLeite(ResumoLeite r, DateOnly hoje)
    {
        if (r.Ultimo is not { } ultimo) return [Textos.SemLancamento];
        var lista = new List<string>();
        if (r.LitrosDia is { } media)
        {
            var frase = Preencher(Textos.Media, ("dias", r.Dias == 1 ? Textos.UmDia : Preencher(Textos.VariosDias, ("n", r.Dias))),
                ("litros", RotulosLeite.Litros(media)), ("porAnimal", RotulosLeite.Litros(r.PorAnimal!.Value)));
            if (r.VariacaoPct is { } pct)
                frase += " " + (Math.Abs(pct) < 5 ? Textos.Parecido
                    : Preencher(pct > 0 ? Textos.Subiu : Textos.Caiu, ("pct", Math.Round(Math.Abs(pct)).ToString("0", Numeros.PtBr))));
            lista.Add(frase);
        }
        else lista.Add(Preencher(Textos.SoAntigo, ("data", Datas.PorExtenso(ultimo.Data, hoje)), ("litros", RotulosLeite.Litros(ultimo.Litros))));
        if (hoje.DayNumber - ultimo.Data.DayNumber > DiasSemLancar)
            lista.Add(Preencher(Textos.LembreteLancar, ("data", Datas.PorExtenso(ultimo.Data, hoje))));
        return lista;
    }

    /// <summary>As frases do dinheiro do leite (só o dono, o gerente e o suporte): custo da comida por litro, preço e o que sobra.</summary>
    public IReadOnlyList<string> FrasesDoDinheiro(ResumoLeite r, CustoDoLitro custo, decimal? preco)
    {
        if (r.LitrosDia is not { } litrosDia) return [];
        var lista = new List<string>();
        if (custo.FaltaPreco) lista.Add(Textos.CustoSemPreco);
        else if (custo.PorLitro is { } porLitro) lista.Add(Preencher(Textos.Custo, ("valor", Numeros.Reais(porLitro))));
        if (preco is { } p)
        {
            lista.Add(Preencher(Textos.Preco, ("valor", Numeros.Reais(p))));
            if (custo.PorLitro is { } c)
            {
                var sobra = p - c;
                lista.Add(sobra >= 0 ? Preencher(Textos.Sobra, ("valor", Numeros.Reais(sobra))) : Preencher(Textos.Falta, ("valor", Numeros.Reais(-sobra))));
                lista.Add(Preencher(Textos.PorDia, ("leite", Numeros.Reais(litrosDia * p)), ("comida", Numeros.Reais(custo.ComidaDia!.Value))));
            }
        }
        else lista.Add(Textos.SemPreco);
        return lista;
    }

    /// <summary>"O leite caiu": lote de leite com queda de pelo menos <see cref="ConfiguracaoLeite.QuedaDeAtencaoPct"/>% na semana.</summary>
    public IReadOnlyList<PontoDeAtencao> Pontos(IEnumerable<LoteComLeite> lotes, DateOnly hoje)
    {
        var pontos = new List<PontoDeAtencao>();
        foreach (var lote in lotes)
        {
            var r = Resumir(lote.Producoes, hoje);
            if (r.VariacaoPct is not { } pct || -pct < configuracao.QuedaDeAtencaoPct) continue;
            pontos.Add(new(RecursoAtencao.Rebanho, -pct >= configuracao.QuedaDeAtencaoPct * 2 ? 3 : 2, lote.LoteId, lote.Nome, Textos.CaiuRotulo,
                Preencher(Textos.CaiuVimos, ("pct", Math.Round(-pct).ToString("0", Numeros.PtBr)), ("antes", RotulosLeite.Litros(r.LitrosDiaAntes!.Value)),
                    ("agora", RotulosLeite.Litros(r.LitrosDia!.Value))),
                Textos.CaiuPorQue, Textos.CaiuConferir, r.Ultimo!.Data, OrigemDado.Produtor));
        }
        return pontos;
    }

    /// <summary>O leite do dia. Erros por campo ("Litros", "Animais", "Data").</summary>
    public Dictionary<string, string> ValidarProducao(decimal? litros, decimal? animais, DateOnly? data, CategoriaLote categoria, int animaisNoLote, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (animais is null || animais != Math.Floor(animais.Value) || animais < 1) erros["Animais"] = "Informe quantos animais foram ordenhados, só com números.";
        else if (animais > animaisNoLote) erros["Animais"] = $"O lote tem {Numeros.Inteiro(animaisNoLote)} animais: informe no máximo esse número.";
        var maximo = categoria.Especie() is Especie.Caprino or Especie.Ovino ? configuracao.MaximoPorCabraDia : configuracao.MaximoPorVacaDia;
        if (litros is null or <= 0 or > 100000) erros["Litros"] = "Informe os litros do dia, somando as ordenhas, ex.: 120.";
        else if (!erros.ContainsKey("Animais") && litros / animais > maximo)
            erros["Litros"] = $"Deu mais de {Numeros.Inteiro((int)maximo)} litros por animal. Confira os litros e os animais ordenhados.";
        if (data is null) erros["Data"] = "Informe o dia do leite.";
        else if (data > hoje) erros["Data"] = "O dia não pode ser depois de hoje.";
        else if (data < hoje.AddYears(-1)) erros["Data"] = "Lance o leite de até um ano atrás.";
        return erros;
    }

    /// <summary>A venda do leite. Erros por campo ("Litros", "Valor", "Data", "Comprador").</summary>
    public static Dictionary<string, string> ValidarVenda(decimal? litros, decimal? valor, DateOnly? data, string? comprador, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (litros is null or <= 0 or > 10000000) erros["Litros"] = "Informe os litros entregues, ex.: 3.600.";
        if (valor is null or <= 0 or > 100000000) erros["Valor"] = "Informe o valor recebido em reais, ex.: 8.640.";
        if (data is null) erros["Data"] = "Informe o dia em que recebeu.";
        else if (data > hoje) erros["Data"] = "O dia não pode ser depois de hoje.";
        if (comprador?.Trim().Length > 80) erros["Comprador"] = "Use até 80 letras.";
        return erros;
    }

    /// <summary>Os últimos <paramref name="quantos"/> meses até hoje (o mais novo primeiro), com o leite lançado e vendido.</summary>
    public static IReadOnlyList<MesDoLeite> Meses(IEnumerable<ProducaoLeite> producoes, IEnumerable<VendaLeite> vendas, DateOnly hoje, int quantos = 6)
    {
        var p = producoes.ToList();
        var v = vendas.ToList();
        return [.. Enumerable.Range(0, quantos).Select(i => new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-i)).Select(m => new MesDoLeite(m.Year, m.Month,
            p.Where(x => x.Data.Year == m.Year && x.Data.Month == m.Month && x.Data <= hoje).Sum(x => x.Litros),
            v.Where(x => x.Data.Year == m.Year && x.Data.Month == m.Month && x.Data <= hoje).Sum(x => x.Litros),
            v.Where(x => x.Data.Year == m.Year && x.Data.Month == m.Month && x.Data <= hoje).Sum(x => x.Valor)))];
    }

    /// <summary>O leite da fazenda por dia na última semana, somando os lotes (cada lote pela média dele). Nulo sem lote com leite recente.</summary>
    public static decimal? LitrosDiaDaFazenda(IEnumerable<LoteComLeite> lotes, DateOnly hoje)
    {
        var medias = lotes.Select(l => Resumir(l.Producoes, hoje).LitrosDia).Where(m => m is not null).ToList();
        return medias.Count == 0 ? null : medias.Sum();
    }
}
