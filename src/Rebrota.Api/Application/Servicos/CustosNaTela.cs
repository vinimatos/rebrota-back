using System.Globalization;
using Rebrota.Api.Application.Dto;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>O que as telas de gastos dividem: o mês no endereço ("2026-11"), quando o custo vale em frase e as telas de cada lançamento.</summary>
public static class CustosNaTela
{
    public static DateOnly? LerMes(string? texto) =>
        DateOnly.TryParseExact((texto ?? "") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) ? m : null;

    public static string TextoMes(DateOnly mes) => mes.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>A aba Gastos no mês de um lançamento, com a lista à vista.</summary>
    public static string NoMes(Guid fazendaId, DateOnly dia, DateOnly hoje) =>
        $"/fazenda/{fazendaId}/custos" + (dia.Year == hoje.Year && dia.Month == hoje.Month ? "" : $"?mes={TextoMes(dia)}") + "#gastos";

    /// <summary>"todo mês desde janeiro de 2026, até novembro de 2026" ou "só em novembro de 2026".</summary>
    public static string Quando(CustoFixo c) => c.TodoMes
        ? $"todo mês desde {Datas.NomeDoMes(c.Mes.Month)} de {c.Mes.Year}" + (c.AteMes is { } ate ? $", até {Datas.NomeDoMes(ate.Month)} de {ate.Year}" : "")
        : $"só em {Datas.NomeDoMes(c.Mes.Month)} de {c.Mes.Year}";

    public static string LinkCusto(Guid fazendaId, long custo) => $"/fazenda/{fazendaId}/custos/{custo}";

    /// <summary>A tela da despesa: a ida à fazenda tem a dela.</summary>
    public static string LinkDespesa(Guid fazendaId, Despesa d) =>
        d.EhDeslocamento ? $"/fazenda/{fazendaId}/custos/deslocamento/{d.Id}" : $"/fazenda/{fazendaId}/custos/despesas/{d.Id}";

    public static CustoNaListaDto Custo(Guid fazendaId, CustoLancado c, DateOnly mesAtual) =>
        new(c.Custo, c.Custo.NomeNaTela, Quando(c.Custo), !c.Rastro.Excluido && c.Custo.ValeNo(mesAtual), c.Rastro, LinkCusto(fazendaId, c.Custo.Id));

    public static DespesaNaListaDto Despesa(Guid fazendaId, DespesaLancada d) =>
        new(d.Despesa, d.Despesa.NomeNaTela, d.Despesa.Categoria.Nome(), d.Rastro, LinkDespesa(fazendaId, d.Despesa));

    public static IReadOnlyList<TipoDeGastoDto> TiposDeCusto { get; } = [.. Enum.GetValues<CategoriaCusto>().Select(c => new TipoDeGastoDto(c.Banco(), c.Nome()))];

    public static IReadOnlyList<TipoDeGastoDto> TiposDeDespesa(bool comDeslocamento) =>
        [.. (comDeslocamento ? Enum.GetValues<CategoriaDespesa>() : RotulosDespesa.NoFormulario).Select(c => new TipoDeGastoDto(c.Banco(), c.Nome()))];

    /// <summary>O número como o produtor digita ("1.234,5"), ou vazio.</summary>
    public static string? N(decimal? valor) => valor?.ToString("#,##0.##", Numeros.PtBr);
}
