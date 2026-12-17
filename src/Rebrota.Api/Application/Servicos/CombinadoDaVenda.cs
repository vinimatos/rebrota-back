using Rebrota.Api.Application.Dto;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>O combinado da venda pelo brinco lido do que a pessoa digitou, conferido pelo Core.</summary>
public sealed record CombinadoLido(IReadOnlyDictionary<string, string> Erros, CondicoesDaVenda? Condicoes, IReadOnlyList<AnimalNaVenda> Animais);

/// <summary>
/// O que a conta e a gravação da venda pelo brinco dividem: ler os números digitados ("1,5", "1.200,00"), conferir pelo
/// <see cref="ServicoVendaPorAnimal"/> e montar a conta em palavras para a tela.
/// </summary>
public static class CombinadoDaVenda
{
    /// <summary>Lê e confere. Os descontos e o frete vazios valem zero; as parcelas vazias, uma (à vista).</summary>
    public static CombinadoLido Ler(IReadOnlyList<(Guid Id, string Brinco, string? Peso)> animais, int animaisNoLote, string? forma, string? preco,
        string? rendimento, string? funrural, string? comissao, string? frete, string? parcelas, DateOnly? primeiraParcela, DateOnly? data,
        string? comprador, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        var lidos = animais.Select(a => new AnimalNaVenda(a.Id, a.Brinco, Numeros.Ler(a.Peso))).ToList();
        if (animais.Zip(lidos).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p.First.Peso) && p.Second.PesoKg is null) is { First.Brinco: { } brinco })
            erros["Animais"] = $"O peso do brinco {brinco} não é um número.";
        FormaDoPreco? qual = ValoresBanco.TentarDoBanco<FormaDoPreco>(forma, out var f) ? f : null;
        decimal? Numero(string? texto, string campo, decimal vazio)
        {
            if (string.IsNullOrWhiteSpace(texto)) return vazio;
            if (Numeros.Ler(texto) is { } n) return n;
            erros[campo] = "Use só números, ex.: 1,5.";
            return null;
        }
        var (vPreco, vRendimento) = (Numeros.Ler(preco), Numeros.Ler(rendimento));
        var (vFunrural, vComissao, vFrete) = (Numero(funrural, "Funrural", 0), Numero(comissao, "Comissao", 0), Numero(frete, "Frete", 0));
        var vParcelas = Numero(parcelas, "Parcelas", 1);
        foreach (var (campo, mensagem) in ServicoVendaPorAnimal.Validar(lidos, animaisNoLote, qual, vPreco, vRendimento, vFunrural, vComissao, vFrete,
                     vParcelas, primeiraParcela, data, comprador, hoje))
            erros.TryAdd(campo, mensagem);
        if (erros.Count > 0) return new(erros, null, lidos);
        return new(erros, new CondicoesDaVenda(qual!.Value, vPreco!.Value, vRendimento ?? 0, vFunrural!.Value, vComissao!.Value, vFrete!.Value,
            (int)vParcelas!.Value, primeiraParcela), lidos);
    }

    /// <summary>A conta para a tela: a resposta, o bruto e cada desconto em linhas, e as parcelas.</summary>
    public static ResumoDaVendaDto Resumo(ContaDaVendaPorAnimal conta, CondicoesDaVenda c, FrasesVendaPorAnimal t)
    {
        var preco = Numeros.Reais(c.Preco).Replace(",00", "", StringComparison.Ordinal);
        var bruto = c.Forma switch
        {
            FormaDoPreco.ArrobaCarcaca or FormaDoPreco.ArrobaViva => Frases.Preencher(t.LinhaArrobas, ("arrobas", (conta.Arrobas ?? 0).ToString("#,##0.00", Numeros.PtBr)),
                ("preco", preco)),
            FormaDoPreco.Quilo => Frases.Preencher(t.LinhaQuilos, ("kg", Numeros.UmaCasa(conta.PesoKg)), ("preco", preco)),
            _ => Frases.Preencher(t.LinhaCabecas, ("n", Numeros.Inteiro(conta.Animais)), ("preco", preco)),
        };
        var linhas = new List<LinhaDaVendaDto> { new(bruto, conta.Bruto) };
        if (conta.Funrural > 0) linhas.Add(new(Frases.Preencher(t.LinhaFunrural, ("pct", Pct(c.FunruralPct))), -conta.Funrural));
        if (conta.Comissao > 0) linhas.Add(new(Frases.Preencher(t.LinhaComissao, ("pct", Pct(c.ComissaoPct))), -conta.Comissao));
        if (conta.Frete > 0) linhas.Add(new(t.LinhaFrete, -conta.Frete));
        return new(Frases.Preencher(t.Resposta, ("valor", Numeros.ReaisRedondo(conta.Liquido)), ("n", Numeros.Inteiro(conta.Animais))), conta.Animais,
            conta.PesoKg, conta.PesoMedioKg, conta.Arrobas, conta.Bruto, conta.Liquido, conta.PorCabeca, linhas,
            [.. conta.Parcelas.Select(p => new ParcelaDaVendaDto(p.Numero, p.Data, p.Valor))]);
    }

    private static string Pct(decimal valor) => valor.ToString("0.##", Numeros.PtBr);
}
