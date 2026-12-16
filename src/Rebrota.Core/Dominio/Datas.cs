namespace Rebrota.Core.Dominio;

/// <summary>Datas por extenso, do jeito que se fala: "8 de novembro", "desde agosto".</summary>
public static class Datas
{
    public static readonly string[] Meses =
        ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    public static readonly string[] MesesCurtos = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

    public static string NomeDoMes(int mes) => Meses[mes - 1];

    public static string Maiuscula(string texto) => texto.Length == 0 ? texto : char.ToUpperInvariant(texto[0]) + texto[1..];

    /// <summary>"8 de novembro"; com o ano só quando não é o ano de <paramref name="hoje"/>.</summary>
    public static string PorExtenso(DateOnly data, DateOnly hoje) =>
        data.Year == hoje.Year ? $"{data.Day} de {NomeDoMes(data.Month)}" : $"{data.Day} de {NomeDoMes(data.Month)} de {data.Year}";

    /// <summary>
    /// Dias em lista, com o mês uma vez só quando se repete: "10 e 13 de dezembro", "28 de novembro, 3 e 10 de dezembro";
    /// com <paramref name="curta"/>, "10 e 13 dez". O ano só quando não é o de <paramref name="hoje"/>. Datas repetidas
    /// contam uma vez.
    /// </summary>
    public static string ListaDeDias(IEnumerable<DateOnly> datas, DateOnly hoje, bool curta = false)
    {
        var dias = datas.Distinct().Order().ToList();
        var partes = new List<string>(dias.Count);
        for (var i = 0; i < dias.Count; i++)
        {
            var d = dias[i];
            var fechaMes = i == dias.Count - 1 || dias[i + 1].Month != d.Month || dias[i + 1].Year != d.Year;
            partes.Add(fechaMes ? (curta ? Curta(d, hoje) : PorExtenso(d, hoje)) : d.Day.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        return partes.Count <= 1 ? string.Concat(partes) : string.Join(", ", partes.Take(partes.Count - 1)) + " e " + partes[^1];
    }

    /// <summary>"26 dez", "13 fev 2027": curta, para um quadro estreito no celular; o ano só quando não é o de <paramref name="hoje"/>.</summary>
    public static string Curta(DateOnly data, DateOnly hoje) =>
        data.Year == hoje.Year ? $"{data.Day} {MesesCurtos[data.Month - 1]}" : $"{data.Day} {MesesCurtos[data.Month - 1]} {data.Year}";

    /// <summary>"agosto", ou "dezembro de 2025" quando o mês é de outro ano.</summary>
    public static string MesPorExtenso(int ano, int mes, int anoReferencia) =>
        ano == anoReferencia ? NomeDoMes(mes) : $"{NomeDoMes(mes)} de {ano}";

    /// <summary>"o começo de março", "o meio de março", "o fim de março de 2027" (o ano só quando não é o de <paramref name="hoje"/>).</summary>
    public static string Periodo(DateOnly data, DateOnly hoje)
    {
        var parte = data.Day <= 10 ? "o começo" : data.Day <= 20 ? "o meio" : "o fim";
        return data.Year == hoje.Year ? $"{parte} de {NomeDoMes(data.Month)}" : $"{parte} de {NomeDoMes(data.Month)} de {data.Year}";
    }
}
