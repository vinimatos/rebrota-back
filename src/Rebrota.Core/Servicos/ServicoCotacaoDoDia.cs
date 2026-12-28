using System.Security.Cryptography;
using System.Text;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Uma linha de "Lançar o dia": a praça, o preço como digitado e se é para lançar.</summary>
public sealed record LinhaDoDia(string? Praca, string? Uf, string? Preco, bool Lancar);

/// <summary>Uma cotação de "Lançar o dia" pronta para gravar, com o código que impede gravar duas vezes.</summary>
public sealed record CotacaoDoDia(string Praca, string Uf, decimal Preco, Guid Envio);

public static partial class ServicoCotacao
{
    /// <summary>
    /// "Lançar o dia" (área técnica): o mesmo dia, a mesma fonte e várias praças de uma vez, preço por arroba. Cada linha
    /// marcada e com preço passa pela mesma conferência do lançamento de uma praça (<see cref="ValidarManual"/>); linha
    /// desmarcada ou sem preço fica de fora. Erros do dia e da fonte vão uma vez só ("Data", "Fonte", "Url"); os de cada
    /// praça vão para "Linhas[i].Preco" ou "Linhas[i].Praca". Nenhuma linha para lançar é erro ("Linhas").
    /// O dia vai até amanhã (<see cref="UltimoDiaDoLancamento"/>).
    /// </summary>
    /// <param name="envio">O código do formulário: cada praça ganha o seu (<see cref="EnvioDaPraca"/>), e o reenvio não duplica.</param>
    public static (IReadOnlyList<CotacaoDoDia> Lancar, Dictionary<string, string> Erros) ValidarDia(CategoriaCotacao categoria,
        IReadOnlyList<LinhaDoDia> linhas, DateOnly? data, string? fonte, string? url, Guid envio, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        // O dia, a fonte e o endereço valem para todas: conferidos uma vez, com uma praça e um preço que passam
        foreach (var (campo, erro) in ValidarManual(categoria, UnidadeCotacao.Arroba, null, "Praça", "BA", data, 100, fonte, url, hoje, naFazenda: false,
            ate: UltimoDiaDoLancamento(hoje)))
            erros[campo] = erro;

        var lancar = new List<CotacaoDoDia>();
        var chaves = new HashSet<string>();
        for (var i = 0; i < linhas.Count; i++)
        {
            var linha = linhas[i];
            if (!linha.Lancar || string.IsNullOrWhiteSpace(linha.Preco)) continue;
            var preco = Numeros.Ler(linha.Preco);
            var daLinha = ValidarManual(categoria, UnidadeCotacao.Arroba, null, linha.Praca, linha.Uf, hoje, preco, "fonte", null, hoje, naFazenda: false);
            if (preco is null) daLinha["Preco"] = "Informe o preço em reais, ex.: 410.";
            foreach (var campo in new[] { "Praca", "Uf", "Preco" })
                if (daLinha.TryGetValue(campo, out var erro)) erros[$"Linhas[{i}].{(campo == "Uf" ? "Praca" : campo)}"] = erro;
            if (daLinha.Count > 0) continue;

            var chave = $"{linha.Uf!.Trim().ToUpperInvariant()}|{ChavePraca(linha.Praca!)}";
            if (!chaves.Add(chave))
            {
                erros[$"Linhas[{i}].Praca"] = "Essa praça já está na lista: lance o preço uma vez só.";
                continue;
            }
            lancar.Add(new(linha.Praca!.Trim(), linha.Uf.Trim().ToUpperInvariant(), preco!.Value, EnvioDaPraca(envio, chave)));
        }
        if (lancar.Count == 0 && !erros.Keys.Any(k => k.StartsWith("Linhas[", StringComparison.Ordinal)))
            erros["Linhas"] = "Informe o preço de pelo menos uma praça.";
        return (lancar, erros);
    }

    /// <summary>
    /// O código de envio de uma praça dentro do mesmo formulário: sempre o mesmo para o mesmo formulário e a mesma praça
    /// (o reenvio não grava de novo) e diferente entre praças.
    /// </summary>
    public static Guid EnvioDaPraca(Guid envio, string chaveDaPraca)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{envio:N}|{chaveDaPraca}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
}
