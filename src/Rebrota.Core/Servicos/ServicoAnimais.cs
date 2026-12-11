using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Animal individual, sem banco e sem tela: validação do cadastro e da pesagem, a idade por extenso e a média dos animais
/// pesados num dia (só balança e fita: a estimativa a olho nunca vira peso aferido).
/// </summary>
public static class ServicoAnimais
{
    public const int TamanhoBrinco = 30;
    public const int TamanhoRaca = 60;
    /// <summary>Animal com mais que isso de idade: provavelmente um ano digitado errado.</summary>
    public const int AnosMaximos = 30;

    /// <summary>O cadastro. Erros por campo ("Brinco", "Raca", "Nascimento").</summary>
    public static Dictionary<string, string> ValidarAnimal(string? brinco, string? raca, DateOnly? nascimento, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(brinco)) erros["Brinco"] = "Informe o brinco ou o número do animal.";
        else if (brinco.Trim().Length > TamanhoBrinco) erros["Brinco"] = $"Use até {TamanhoBrinco} letras ou números.";
        if (raca is not null && raca.Trim().Length > TamanhoRaca) erros["Raca"] = $"Use até {TamanhoRaca} letras.";
        if (nascimento > hoje) erros["Nascimento"] = "O nascimento não pode ser depois de hoje.";
        else if (nascimento < hoje.AddYears(-AnosMaximos)) erros["Nascimento"] = "Confira o ano do nascimento.";
        return erros;
    }

    /// <summary>A pesagem. Erros por campo ("Peso", "Data", "Metodo").</summary>
    public static Dictionary<string, string> ValidarPesagem(decimal? peso, DateOnly? data, MetodoPesagem? metodo, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (peso is null or < 1 or > 2000) erros["Peso"] = "Informe o peso em kg, ex.: 380.";
        else if (peso != Math.Round(peso.Value, 1)) erros["Peso"] = "Use no máximo uma casa decimal, ex.: 380,5.";
        if (data is null) erros["Data"] = "Informe o dia da pesagem.";
        else if (data > hoje) erros["Data"] = "A pesagem não pode ser depois de hoje.";
        else if (data < hoje.AddYears(-1)) erros["Data"] = "Lance pesagens de até um ano atrás.";
        if (metodo is null) erros["Metodo"] = "Diga como pesou.";
        return erros;
    }

    /// <summary>"2 anos e 3 meses", "8 meses", "20 dias".</summary>
    public static string Idade(DateOnly nascimento, DateOnly hoje)
    {
        var meses = (hoje.Year - nascimento.Year) * 12 + hoje.Month - nascimento.Month - (hoje.Day < nascimento.Day ? 1 : 0);
        if (meses < 1)
        {
            var dias = hoje.DayNumber - nascimento.DayNumber;
            return dias == 1 ? "1 dia" : $"{dias} dias";
        }
        var (anos, resto) = (meses / 12, meses % 12);
        string Meses(int m) => m == 1 ? "1 mês" : $"{m} meses";
        if (anos == 0) return Meses(resto);
        var textoAnos = anos == 1 ? "1 ano" : $"{anos} anos";
        return resto == 0 ? textoAnos : $"{textoAnos} e {Meses(resto)}";
    }

    /// <summary>As pesagens que valem (as corrigidas saem), da mais nova para a mais antiga.</summary>
    public static IReadOnlyList<PesagemAnimal> Validas(IEnumerable<PesagemAnimal> pesagens) =>
        [.. pesagens.Where(p => !p.Corrigida).OrderByDescending(p => p.Data).ThenByDescending(p => p.Id)];

    /// <summary>
    /// A média dos animais pesados no dia (balança e fita, a última pesagem que vale de cada animal naquele dia) e
    /// quantos foram. Nula quando nenhum foi pesado assim no dia.
    /// </summary>
    public static (decimal PesoMedio, int Animais)? MediaDoDia(IEnumerable<PesagemAnimal> pesagens, DateOnly dia)
    {
        var doDia = Validas(pesagens).Where(p => p.Data == dia && p.Metodo != MetodoPesagem.Estimado)
            .GroupBy(p => p.AnimalId).Select(g => g.First().PesoKg).ToList();
        return doDia.Count == 0 ? null : (Math.Round(doDia.Average(), 1), doDia.Count);
    }
}
