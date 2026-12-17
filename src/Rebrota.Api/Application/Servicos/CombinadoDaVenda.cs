using Rebrota.Api.Application.Dto;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>O combinado da venda lido do que a pessoa digitou, conferido pelo Core. <c>Animais</c>: os da venda, com o peso de hoje.</summary>
public sealed record CombinadoLido(IReadOnlyDictionary<string, string> Erros, CondicoesDaVenda? Condicoes, IReadOnlyList<AnimalNaVenda> Animais);

/// <summary>Os números do combinado como a pessoa digitou ("1,5", "1.200,00"), iguais na venda pela quantidade e pelo brinco.</summary>
public sealed record CombinadoDigitado(string? Forma, string? Preco, string? Rendimento, string? Funrural, string? Comissao, string? Frete,
    string? Parcelas, DateOnly? PrimeiraParcela, DateOnly? Data, string? Comprador);

/// <summary>
/// O que a conta e a gravação da venda dividem: ler os números digitados, conferir pelo <see cref="ServicoVendaPorAnimal"/>
/// e montar a conta em palavras para a tela. A venda é pela quantidade (quantos e o peso médio) ou pelo brinco.
/// </summary>
public static class CombinadoDaVenda
{
    /// <summary>Pelo brinco: cada animal com o peso como digitado.</summary>
    public static CombinadoLido Ler(IReadOnlyList<(Guid Id, string Brinco, string? Peso)> animais, int animaisNoLote, CombinadoDigitado d, DateOnly hoje,
        bool simulacao = false)
    {
        var erros = new Dictionary<string, string>();
        var lidos = animais.Select(a => new AnimalNaVenda(a.Id, a.Brinco, Numeros.Ler(a.Peso))).ToList();
        if (animais.Zip(lidos).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p.First.Peso) && p.Second.PesoKg is null) is { First.Brinco: { } brinco })
            erros["Animais"] = $"O peso do brinco {brinco} não é um número.";
        return Conferir(erros, lidos, animaisNoLote, d, hoje, peloBrinco: true, simulacao);
    }

    /// <summary>Pela quantidade: quantos saem e o peso médio (vazio: sem peso, que só serve por cabeça e no valor do lote).</summary>
    public static CombinadoLido LerPelaQuantidade(string? quantidade, string? peso, int animaisNoLote, CombinadoDigitado d, DateOnly hoje,
        bool simulacao = false)
    {
        var erros = new Dictionary<string, string>();
        var quantos = Numeros.Ler(quantidade);
        if (!string.IsNullOrWhiteSpace(quantidade) && (quantos is null || quantos != Math.Floor(quantos.Value) || quantos < 0))
            erros["Quantidade"] = "Use um número inteiro, ex.: 12.";
        var pesoMedio = Numeros.Ler(peso);
        if (!string.IsNullOrWhiteSpace(peso) && pesoMedio is null) erros["Peso"] = "Use só números, ex.: 480.";
        var lidos = AnimalNaVenda.PelaQuantidade(erros.ContainsKey("Quantidade") ? 0 : (int)Math.Min(quantos ?? 0, 100_000), pesoMedio);
        return Conferir(erros, lidos, animaisNoLote, d, hoje, peloBrinco: false, simulacao);
    }

    private static CombinadoLido Conferir(Dictionary<string, string> erros, IReadOnlyList<AnimalNaVenda> lidos, int animaisNoLote, CombinadoDigitado d,
        DateOnly hoje, bool peloBrinco, bool simulacao)
    {
        FormaDoPreco? qual = ValoresBanco.TentarDoBanco<FormaDoPreco>(d.Forma, out var f) ? f : null;
        decimal? Numero(string? texto, string campo, decimal vazio)
        {
            if (string.IsNullOrWhiteSpace(texto)) return vazio;
            if (Numeros.Ler(texto) is { } n) return n;
            erros[campo] = "Use só números, ex.: 1,5.";
            return null;
        }
        var (vPreco, vRendimento) = (Numeros.Ler(d.Preco), Numeros.Ler(d.Rendimento));
        var (vFunrural, vComissao, vFrete) = (Numero(d.Funrural, "Funrural", 0), Numero(d.Comissao, "Comissao", 0), Numero(d.Frete, "Frete", 0));
        var vParcelas = Numero(d.Parcelas, "Parcelas", 1);
        foreach (var (campo, mensagem) in ServicoVendaPorAnimal.Validar(lidos, animaisNoLote, qual, vPreco, vRendimento, vFunrural, vComissao, vFrete,
                     vParcelas, d.PrimeiraParcela, d.Data, d.Comprador, hoje, peloBrinco, simulacao))
            erros.TryAdd(campo, mensagem);
        if (erros.Count > 0) return new(erros, null, lidos);
        return new(erros, new CondicoesDaVenda(qual!.Value, vPreco!.Value, vRendimento ?? 0, vFunrural!.Value, vComissao!.Value, vFrete!.Value,
            (int)vParcelas!.Value, d.PrimeiraParcela), lidos);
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
            FormaDoPreco.Total => Frases.Preencher(t.LinhaTotal, ("n", Numeros.Inteiro(conta.Animais))),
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
