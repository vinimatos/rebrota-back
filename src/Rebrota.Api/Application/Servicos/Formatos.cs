using System.Globalization;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Servicos;

/// <summary>Números na linguagem do produtor: área sempre em tarefas.</summary>
public static class Formatos
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"329,5 tarefas", "291 tarefas" (casa decimal só quando o valor tem).</summary>
    public static string Tarefas(decimal? tarefas) => Core.Dominio.Tarefas.Formatar(tarefas);

    public static string TarefasEHectares(decimal? tarefas, decimal? hectares) =>
        hectares is { } ha ? $"{Tarefas(tarefas)} ({ha.ToString("#,##0.#", PtBr)} ha)" : Tarefas(tarefas);

    public static string Data(DateOnly data, DateOnly hoje) => Datas.PorExtenso(data, hoje);

    public static string Instante(DateTimeOffset? instante, TimeZoneInfo fuso) =>
        instante is { } i ? TimeZoneInfo.ConvertTime(i, fuso).ToString("dd/MM/yyyy HH:mm", PtBr) : "—";

    /// <summary>"18 de novembro, às 9:41" (o ano só quando não é o de hoje), no fuso da fazenda.</summary>
    public static string Quando(DateTimeOffset instante, TimeZoneInfo fuso, DateOnly hoje)
    {
        var local = TimeZoneInfo.ConvertTime(instante, fuso);
        return $"{Datas.PorExtenso(DateOnly.FromDateTime(local.DateTime), hoje)}, às {local:H:mm}";
    }

    public static string Indice(double valor) => valor.ToString("0.000", CultureInfo.InvariantCulture);
}
