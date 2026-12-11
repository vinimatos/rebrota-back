namespace Rebrota.Core.Dominio;

public enum CategoriaCusto { MaoDeObra, Diesel, Manutencao, Energia, Outros }

/// <summary>Um custo fixo: valor por mês, num mês só ou todo mês (de <see cref="Mes"/> até <see cref="AteMes"/>, nulo = continua).</summary>
public sealed record CustoFixo(long Id, CategoriaCusto Categoria, string? Descricao, decimal Valor, DateOnly Mes, bool TodoMes, DateOnly? AteMes)
{
    /// <summary>Vale neste mês (dia 1)?</summary>
    public bool ValeNo(DateOnly mes) => mes >= Mes && (TodoMes ? AteMes is null || mes <= AteMes : mes == Mes);

    public string NomeNaTela => string.IsNullOrWhiteSpace(Descricao) ? Categoria.Nome() : $"{Categoria.Nome()}: {Descricao.Trim()}";
}

/// <summary>Um lote na divisão dos custos fixos: quantos animais e o peso (sem peso, fica fora da divisão).</summary>
public sealed record LoteNoCusto(Guid Id, string Nome, int Quantidade, decimal? PesoKg);

/// <summary>A parte de um lote no custo fixo do mês, pelo peso (UA).</summary>
public sealed record ParteDoCusto(Guid LoteId, string Nome, decimal Valor, decimal PorCabeca);

/// <summary>
/// O custo fixo de um mês: total, por categoria e a parte de cada lote. As idas à fazenda do mês
/// (<paramref name="Deslocamento"/>) entram na parte de cada lote junto com os custos fixos.
/// </summary>
public sealed record CustoDoMes(DateOnly Mes, decimal Total, IReadOnlyList<(CategoriaCusto Categoria, decimal Valor)> PorCategoria,
    IReadOnlyList<ParteDoCusto> Lotes, int LotesSemPeso, decimal Deslocamento = 0)
{
    /// <summary>O que se divide entre os lotes: os custos fixos e as idas à fazenda.</summary>
    public decimal ParaDividir => Total + Deslocamento;
}

public static class RotulosCusto
{
    public static string Nome(this CategoriaCusto categoria) => categoria switch
    {
        CategoriaCusto.MaoDeObra => "Mão de obra",
        CategoriaCusto.Diesel => "Óleo diesel",
        CategoriaCusto.Manutencao => "Manutenção",
        CategoriaCusto.Energia => "Energia",
        _ => "Outros",
    };
}

/// <summary>Um custo fixo como foi lançado, com quem lançou, corrigiu ou excluiu.</summary>
public sealed record CustoLancado(CustoFixo Custo, Rastro Rastro);

/// <summary>
/// Um gasto na lista do mês ("Gastos e manutenção"): um custo fixo que vale no mês (o de todo mês ou o de uma vez) ou uma
/// despesa do mês. Um dos dois é preenchido.
/// </summary>
public sealed record GastoDoMes(CustoFixo? Fixo, Despesa? Despesa)
{
    public decimal Valor => Fixo?.Valor ?? Despesa!.Valor;
    /// <summary>O que aparece como título: o custo fixo com o tipo (o selo diz "Todo mês"); a despesa pela descrição (o selo diz o tipo).</summary>
    public string Nome => Fixo?.NomeNaTela ?? Despesa!.NaFrase;
}
