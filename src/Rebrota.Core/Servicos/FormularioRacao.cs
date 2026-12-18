using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Um tipo do formulário "O que ele come", como veio da tela (texto ainda não lido).</summary>
/// <param name="Kg">Quanto cada animal come por dia (quando não é <paramref name="PeloLote"/>).</param>
/// <param name="PeloLote">Informado pelo lote todo: <paramref name="Quantidade"/> por dia, em kg ou, com <paramref name="KgSaco"/>, em sacos.</param>
/// <param name="ProtocoloId">O protocolo de adaptação escolhido no item (quem chama confere se é da fazenda).</param>
/// <param name="TemUreia">"Tem ureia na mistura?": sim, não ou nulo ("não sei"). Só vale nos tipos de
/// <see cref="RotulosSuplemento.PodeTerUreia"/>; nos outros é ignorada.</param>
public sealed record ItemRacaoDigitado(TipoSuplemento Tipo, bool Marcado, string? Nome, string? Kg, string? Preco, bool PeloLote = false,
    string? Quantidade = null, string? KgSaco = null, long? ProtocoloId = null, bool? TemUreia = null);

/// <summary>Um suplemento pronto para gravar.</summary>
/// <param name="ProtocoloId">Protocolo de adaptação que o lote segue com esta ração (opcional).</param>
/// <param name="KgDiaDoLote">Quanto o lote todo come por dia, quando foi informado assim.</param>
/// <param name="KgSaco">O peso do saco, quando foi informado em sacos.</param>
/// <param name="TemUreia">"Tem ureia na mistura?" (nulo: "não sei", ou o tipo não tem a pergunta).</param>
public sealed record NovoSuplemento(TipoSuplemento Tipo, string? Nome, decimal KgDiaPorAnimal, decimal? PrecoKg, long? ProtocoloId = null,
    decimal? KgDiaDoLote = null, decimal? KgSaco = null, bool? TemUreia = null);

/// <summary>
/// Validação do "O que ele come" com vários itens de uma vez (sal mineral, proteinado, silagem…): cada
/// item marcado precisa de quanto cada animal come; preço é opcional, e o nome também, menos no "Outro" (milho, caroço,
/// ureia...), em que é o nome que diz o que é. O que o lote já come não entra de novo (para mudar, é "Trocar"): nos
/// tipos, um de cada; no "Outro", um de cada insumo (<see cref="Insumos.MesmoItem"/>). Os erros vêm por campo, com o
/// índice do item.
/// </summary>
public static class FormularioRacao
{
    public const string CampoItens = "Itens";

    /// <summary>O mais que um animal come por dia, em kg, de qualquer coisa (palma e silagem chegam perto disso).</summary>
    public const decimal MaximoPorAnimal = 200;

    /// <summary>"Outro" sem nome: o mesmo erro na compra do estoque e no que o lote come.</summary>
    public const string ErroOutroSemNome = "Diga qual é o insumo, ex.: milho moído ou caroço de algodão.";

    /// <param name="animaisDoLote">Os animais do lote, para passar o que o lote todo come para o que cada animal come.</param>
    public static (IReadOnlyList<NovoSuplemento> Itens, IReadOnlyDictionary<string, string> Erros) Validar(
        IReadOnlyList<ItemRacaoDigitado> digitados, IEnumerable<ProdutoRacao> jaEmUso, int animaisDoLote = 0)
    {
        var erros = new Dictionary<string, string>();
        var itens = new List<NovoSuplemento>();
        var emUso = jaEmUso.ToList();
        var naLista = new List<ProdutoRacao>();
        if (!digitados.Any(d => d.Marcado))
        {
            erros[CampoItens] = "Marque pelo menos uma coisa que ele come.";
            return (itens, erros);
        }

        for (var i = 0; i < digitados.Count; i++)
        {
            var d = digitados[i];
            if (!d.Marcado) continue;
            string Campo(string nome) => $"{CampoItens}[{i}].{nome}";
            var nomeTipo = d.Tipo.Nome().ToLowerInvariant();

            var produto = new ProdutoRacao(d.Tipo, d.Nome);
            var semNome = d.Tipo == TipoSuplemento.Outro && string.IsNullOrWhiteSpace(d.Nome);
            if (!semNome && emUso.Any(e => Insumos.MesmoItem(e, produto)))
            {
                var nome = d.Tipo == TipoSuplemento.Outro ? produto.NomeNaTela.ToLowerInvariant() : nomeTipo;
                erros[Campo(d.Tipo == TipoSuplemento.Outro ? "Nome" : "Marcado")] =
                    $"Ele já come {nome}. Para mudar a quantidade ou o preço, use \"Trocar\" no lote.";
                continue;
            }
            var errosAntes = erros.Count;
            if (semNome) erros[Campo("Nome")] = ErroOutroSemNome;
            else if (naLista.Any(e => Insumos.MesmoItem(e, produto))) erros[Campo("Nome")] = "Esse insumo já está na lista.";
            naLista.Add(produto);
            if (d.Nome is { Length: > 60 }) erros[Campo("Nome")] = "Use um nome mais curto (até 60 letras).";
            var quantidade = d.PeloLote ? PeloLote(d, animaisDoLote, Campo, erros) : PorAnimal(d, nomeTipo, Campo, erros);
            decimal? preco = null;
            if (!string.IsNullOrWhiteSpace(d.Preco))
            {
                preco = Numeros.Ler(d.Preco);
                if (preco is null or < 0 or > 100000) erros[Campo("Preco")] = "Informe o preço do kg em reais, ex.: 2,30. Se não souber, deixe em branco.";
            }
            if (erros.Count == errosAntes && quantidade is { } q)
                itens.Add(new NovoSuplemento(d.Tipo, string.IsNullOrWhiteSpace(d.Nome) ? null : d.Nome.Trim(), q.PorAnimal,
                    preco is null ? null : Math.Round(preco.Value, 2), d.ProtocoloId, q.DoLote, q.KgSaco, d.Tipo.PodeTerUreia() ? d.TemUreia : null));
        }
        return (erros.Count == 0 ? itens : [], erros);
    }

    private sealed record Quantidade(decimal PorAnimal, decimal? DoLote = null, decimal? KgSaco = null);

    private static Quantidade? PorAnimal(ItemRacaoDigitado d, string nomeTipo, Func<string, string> campo, Dictionary<string, string> erros)
    {
        var kg = Numeros.Ler(d.Kg);
        if (kg is > 0 and <= MaximoPorAnimal) return new(Math.Round(kg.Value, 3));
        erros[campo("Kg")] = $"Informe quantos kg de {nomeTipo} cada animal come por dia, ex.: 0,4.";
        return null;
    }

    /// <summary>"1 saco de 30 kg por dia para os 64": o total do lote fica guardado e o de cada animal sai da conta.</summary>
    private static Quantidade? PeloLote(ItemRacaoDigitado d, int animais, Func<string, string> campo, Dictionary<string, string> erros)
    {
        var t = Frases.Padrao.Gado;
        if (animais <= 0)
        {
            erros[campo("Quantidade")] = t.ErroLoteSemAnimais;
            return null;
        }
        var emSacos = !string.IsNullOrWhiteSpace(d.KgSaco);
        var kgSaco = emSacos ? Numeros.Ler(d.KgSaco) : null;
        if (emSacos && kgSaco is not (> 0 and <= 2000)) erros[campo("KgSaco")] = t.ErroKgSaco;
        var quantidade = Numeros.Ler(d.Quantidade);
        if (quantidade is not (> 0 and <= 1_000_000))
        {
            erros[campo("Quantidade")] = t.ErroQuantidadeLote;
            return null;
        }
        if (emSacos && kgSaco is not (> 0 and <= 2000)) return null;
        var doLote = Math.Round(quantidade.Value * (kgSaco ?? 1), 3);
        var porAnimal = Math.Round(doLote / animais, 3);
        if (doLote > 1_000_000 || porAnimal is <= 0 or > MaximoPorAnimal)
        {
            erros[campo("Quantidade")] = porAnimal > MaximoPorAnimal
                ? Frases.Preencher(t.ErroPorAnimalDemais, ("kg", Numeros.Kg(porAnimal)))
                : t.ErroQuantidadeLote;
            return null;
        }
        return new(porAnimal, doLote, kgSaco is { } k ? Math.Round(k, 2) : null);
    }

    /// <summary>
    /// O erro do "Desde quando?" (nulo: a data vale). Nunca depois de hoje. Na troca, não antes do início do que ele come
    /// agora (o antigo encerra nessa data). Na correção, não antes do fim do registro anterior do mesmo tipo no lote: os
    /// dois contariam juntos no estoque e no custo.
    /// </summary>
    /// <param name="doLote">O que o lote come e já comeu (os lançados por engano ficam de fora).</param>
    public static string? ErroDoInicio(DateOnly? desde, DateOnly hoje, Suplemento? trocando, Suplemento? corrigindo, IEnumerable<Suplemento> doLote)
    {
        if (desde is not { } data) return "Informe desde quando.";
        if (data > hoje) return "A data não pode ser depois de hoje.";
        if (trocando is not null && data < trocando.Desde)
            return $"A troca não pode ser antes de {Datas.PorExtenso(trocando.Desde, hoje)}, quando começou o que ele come agora.";
        if (corrigindo is not null
            && doLote.Where(s => s.Id != corrigindo.Id && s.Tipo == corrigindo.Tipo && s.Ate is { } ate && ate <= corrigindo.Desde)
                .Select(s => s.Ate!.Value).DefaultIfEmpty(DateOnly.MinValue).Max() is var fimAnterior && data < fimAnterior)
            return $"Até {Datas.PorExtenso(fimAnterior, hoje)} o lote comia outro {corrigindo.Tipo.Nome().ToLowerInvariant()}: " +
                   "o início não pode ser antes disso.";
        return null;
    }
}
