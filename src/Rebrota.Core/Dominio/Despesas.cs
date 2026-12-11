namespace Rebrota.Core.Dominio;

/// <summary>
/// Tipos de despesa que não se repetem todo mês. A ração comprada não entra aqui: fica em Alimentação e estoque
/// (compra) e o relatório financeiro soma as duas.
/// </summary>
/// <remarks><c>Deslocamento</c> é a ida à fazenda: tem tela própria e soma à parte nos totais.</remarks>
public enum CategoriaDespesa { Medicamentos, MaoDeObra, Manutencao, Combustivel, Compras, Outros, Reposicao, Frete, Deslocamento }

/// <summary>Uma despesa: tipo, descrição, valor, dia e, quando foi de um lote, o lote.</summary>
public sealed record Despesa(long Id, CategoriaDespesa Categoria, string? Descricao, decimal Valor, DateOnly Data, Guid? LoteId, string? LoteNome)
{
    /// <summary>A engorda a que a despesa foi ligada (a compra do gado magro, o frete...), quando foi.</summary>
    public Guid? CicloId { get; init; }
    /// <summary>A estrutura da manutenção que foi comprada com esta despesa (cocho, bebedouro, cerca...), quando foi.</summary>
    public long? EstruturaId { get; init; }
    /// <summary>A obra de "Melhorias e obras" de que o gasto foi (material, mão de obra, empreita), quando foi.</summary>
    public long? MelhoriaId { get; init; }
    /// <summary>Na ida à fazenda (<see cref="CategoriaDespesa.Deslocamento"/>): como foi, o caminho, os km e a conta.</summary>
    public Viagem? Viagem { get; init; }
    public bool EhDeslocamento => Categoria == CategoriaDespesa.Deslocamento;
    public string NomeNaTela => string.IsNullOrWhiteSpace(Descricao) ? Categoria.Nome() : $"{Categoria.Nome()}: {Descricao.Trim()}";
    /// <summary>Curto, para caber numa frase: a descrição ou, sem ela, o tipo ("Arame e estacas", "Manutenção").</summary>
    public string NaFrase => string.IsNullOrWhiteSpace(Descricao) ? Categoria.NomeCurto() : Descricao.Trim();
}

/// <summary>De que tela vem um gasto que entra nas contas sem estar nas despesas.</summary>
public enum OrigemDoGasto { Manutencao, Saude }

/// <summary>
/// Um gasto lançado em outra tela (o custo do conserto na manutenção, da vacina na saúde do rebanho) que já entra nas
/// contas como despesa: a tela de despesas avisa antes de lançar de novo. <paramref name="Link"/> abre onde foi lançado.
/// </summary>
public sealed record GastoDeOutraTela(Despesa Gasto, OrigemDoGasto Origem, string Link);

/// <summary>Uma despesa como foi lançada, com quem lançou, corrigiu ou excluiu.</summary>
public sealed record DespesaLancada(Despesa Despesa, Rastro Rastro);

public static class RotulosDespesa
{
    /// <summary>Os tipos que se lançam no formulário de despesa (a ida à fazenda tem formulário próprio).</summary>
    public static IReadOnlyList<CategoriaDespesa> NoFormulario { get; } =
        [.. Enum.GetValues<CategoriaDespesa>().Where(c => c != CategoriaDespesa.Deslocamento)];

    public static string Nome(this CategoriaDespesa categoria) => categoria switch
    {
        CategoriaDespesa.Medicamentos => "Remédios e vacinas",
        CategoriaDespesa.MaoDeObra => "Diárias e mão de obra",
        CategoriaDespesa.Manutencao => "Manutenção e conserto",
        CategoriaDespesa.Combustivel => "Combustível",
        CategoriaDespesa.Compras => "Compras (ferramentas, arame, equipamentos)",
        CategoriaDespesa.Reposicao => "Compra de gado magro",
        CategoriaDespesa.Frete => "Frete do gado",
        CategoriaDespesa.Deslocamento => "Deslocamento / visitas",
        _ => "Outros",
    };

    /// <summary>O nome curto, para os botões de escolha e as tabelas.</summary>
    public static string NomeCurto(this CategoriaDespesa categoria) => categoria switch
    {
        CategoriaDespesa.Medicamentos => "Remédios e vacinas",
        CategoriaDespesa.MaoDeObra => "Diárias",
        CategoriaDespesa.Manutencao => "Manutenção",
        CategoriaDespesa.Combustivel => "Combustível",
        CategoriaDespesa.Compras => "Compras",
        CategoriaDespesa.Reposicao => "Gado magro",
        CategoriaDespesa.Frete => "Frete",
        CategoriaDespesa.Deslocamento => "Ida à fazenda",
        _ => "Outros",
    };
}

/// <summary>Despesa paga por diária: o valor (dias × diária) e a descrição com o resumo ("3 diárias de R$ 80,00").</summary>
public sealed record PagamentoPorDiaria(decimal Total, string Descricao);
