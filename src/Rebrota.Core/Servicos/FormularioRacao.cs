using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Um tipo do formulário "O que ele come", como veio da tela (texto ainda não lido).</summary>
public sealed record ItemRacaoDigitado(TipoSuplemento Tipo, bool Marcado, string? Nome, string? Kg, string? Preco);

/// <summary>Um suplemento pronto para gravar.</summary>
/// <param name="ProtocoloId">Protocolo de adaptação que o lote segue com esta ração (opcional).</param>
public sealed record NovoSuplemento(TipoSuplemento Tipo, string? Nome, decimal KgDiaPorAnimal, decimal? PrecoKg, long? ProtocoloId = null);

/// <summary>
/// Validação do "O que ele come" com vários itens de uma vez (sal mineral, proteinado, silagem…): cada
/// item marcado precisa de quanto cada animal come; preço e nome são opcionais. Um tipo que o lote já
/// come não entra de novo (para mudar, é "Trocar"). Os erros vêm por campo, com o índice do item.
/// </summary>
public static class FormularioRacao
{
    public const string CampoItens = "Itens";

    public static (IReadOnlyList<NovoSuplemento> Itens, IReadOnlyDictionary<string, string> Erros) Validar(
        IReadOnlyList<ItemRacaoDigitado> digitados, IEnumerable<TipoSuplemento> jaEmUso)
    {
        var erros = new Dictionary<string, string>();
        var itens = new List<NovoSuplemento>();
        var emUso = jaEmUso.ToHashSet();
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

            if (emUso.Contains(d.Tipo))
            {
                erros[Campo("Marcado")] = $"Ele já come {nomeTipo}. Para mudar a quantidade ou o preço, use \"Trocar\" no lote.";
                continue;
            }
            if (d.Nome is { Length: > 60 }) erros[Campo("Nome")] = "Use um nome mais curto (até 60 letras).";
            var kg = Numeros.Ler(d.Kg);
            if (kg is null or <= 0 or > 200) erros[Campo("Kg")] = $"Informe quantos kg de {nomeTipo} cada animal come por dia, ex.: 0,4.";
            decimal? preco = null;
            if (!string.IsNullOrWhiteSpace(d.Preco))
            {
                preco = Numeros.Ler(d.Preco);
                if (preco is null or < 0 or > 100000) erros[Campo("Preco")] = "Informe o preço do kg em reais, ex.: 2,30. Se não souber, deixe em branco.";
            }
            if (kg is > 0 and <= 200 && !erros.ContainsKey(Campo("Preco")) && !erros.ContainsKey(Campo("Nome")))
                itens.Add(new NovoSuplemento(d.Tipo, string.IsNullOrWhiteSpace(d.Nome) ? null : d.Nome.Trim(),
                    Math.Round(kg.Value, 3), preco is null ? null : Math.Round(preco.Value, 2)));
        }
        return (erros.Count == 0 ? itens : [], erros);
    }
}
