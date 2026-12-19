namespace Rebrota.Core.Dominio;

/// <summary>Um produto do estoque: o tipo e o nome (sem nome, vale o tipo), o mesmo par do "O que ele come".</summary>
public sealed record ProdutoRacao(TipoSuplemento Tipo, string? Nome)
{
    public string NomeNaTela => string.IsNullOrWhiteSpace(Nome) ? Tipo.Nome() : Nome.Trim();

    /// <summary>A chave para juntar compras, contagens e o que os lotes comem (sem diferença de maiúscula ou espaço). Não vai no JSON.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public (TipoSuplemento, string) Chave => (Tipo, (Nome ?? "").Trim().ToLowerInvariant());
}

/// <summary>Uma compra de ração: quantos kg e quanto custou (o preço por kg sai daí).</summary>
/// <param name="KgSaco">O peso do saco, quando chegou em sacos (os kg continuam sendo o total).</param>
/// <param name="VenceEm">A validade do que chegou (nula: não informada).</param>
public sealed record CompraRacao(long Id, ProdutoRacao Produto, decimal Kg, decimal Valor, DateOnly Data, decimal? KgSaco = null, DateOnly? VenceEm = null)
{
    public decimal PrecoKg => Kg > 0 ? Math.Round(Valor / Kg, 2, MidpointRounding.AwayFromZero) : 0;
}

/// <summary>O que a compra traz além do produto, dos kg e do valor: o peso do saco, quando chegou em sacos, e a validade.</summary>
public sealed record DetalhesDaCompra(decimal? KgSaco = null, DateOnly? VenceEm = null)
{
    public static readonly DetalhesDaCompra Nenhum = new();
}

/// <summary>"Contei o estoque": quanto tinha de verdade no dia.</summary>
public sealed record ContagemRacao(long Id, ProdutoRacao Produto, decimal Kg, DateOnly Data);

/// <summary>Saída avulsa: ração que saiu do depósito sem ser comida pelos lotes (estragou, emprestou, outro uso).</summary>
public sealed record SaidaRacao(long Id, ProdutoRacao Produto, decimal Kg, DateOnly Data);

/// <summary>Os três lançamentos do estoque: entra (compra), sai (saída avulsa) e confere (contagem).</summary>
public enum TipoMovimento { Compra, Contagem, Saida }

/// <summary>Por que a ração saiu sem ser comida pelos lotes.</summary>
public enum MotivoSaida { Perda, Emprestimo, OutroUso }

/// <summary>
/// Um lançamento do estoque, para a lista e para a correção: o produto, os kg, o valor (só na compra), o motivo
/// (só na saída), o dia e o rastro (quem lançou, corrigiu ou excluiu).
/// </summary>
/// <param name="KgSaco">Na compra em sacos, o peso do saco.</param>
/// <param name="VenceEm">Na compra, a validade (nula: não informada).</param>
public sealed record MovimentoEstoque(TipoMovimento Tipo, long Id, ProdutoRacao Produto, decimal Kg, decimal? Valor, MotivoSaida? Motivo,
    string? Descricao, DateOnly Data, Rastro Rastro, decimal? KgSaco = null, DateOnly? VenceEm = null)
{
    public RegistroAlterado Registro => Tipo.Registro();
}

public static class RotulosEstoque
{
    public static string Nome(this TipoMovimento tipo) => tipo switch
    {
        TipoMovimento.Compra => "Compra",
        TipoMovimento.Contagem => "Contagem",
        _ => "Saída",
    };

    /// <summary>O pedaço do endereço: /estoque/compra, /estoque/contagem, /estoque/saida.</summary>
    public static string Rota(this TipoMovimento tipo) => tipo.Banco();

    public static RegistroAlterado Registro(this TipoMovimento tipo) => tipo switch
    {
        TipoMovimento.Compra => RegistroAlterado.RacaoCompra,
        TipoMovimento.Contagem => RegistroAlterado.RacaoContagem,
        _ => RegistroAlterado.RacaoSaida,
    };

    public static string Nome(this MotivoSaida motivo) => motivo switch
    {
        MotivoSaida.Perda => "Perdeu (molhou, estragou)",
        MotivoSaida.Emprestimo => "Emprestou ou vendeu",
        _ => "Outro uso",
    };
}

/// <summary>Um registro do "O que ele come" com o tamanho do lote, para a baixa estimada do estoque.</summary>
/// <param name="LoteId">O lote que come (para a autonomia e o simulador saberem de quem é o consumo).</param>
/// <param name="SuplementoId">O registro do "O que ele come" (nulo: comida da engorda).</param>
public sealed record ConsumoRacao(ProdutoRacao Produto, decimal KgDiaPorAnimal, int Animais, DateOnly Desde, DateOnly? Ate, Guid? LoteId = null,
    long? SuplementoId = null);

/// <summary>
/// Uma mudança no tamanho do lote (o histórico do lote): no dia <see cref="Data"/>, passou de <see cref="Antes"/> para
/// <see cref="Depois"/> animais. <see cref="Correcao"/>: o número estava errado; o lote não mudou de tamanho nesse dia.
/// </summary>
public sealed record MudancaDeTamanho(DateOnly Data, int Antes, int Depois, bool Correcao = false);

public enum NivelEstoque { Bom, Atencao, Acabando, Acabou, SemConsumo }

/// <summary>
/// Como está um produto: o que deve ter hoje (conta, não contagem), o consumo de agora, até quando dá e o preço
/// por kg da compra mais recente.
/// </summary>
/// <param name="MinimoKg">O estoque mínimo que o produtor definiu para o produto (nulo: não definiu).</param>
/// <param name="FraseMinimo">"Abaixo do mínimo..." quando o saldo chegou ao mínimo (nula acima dele ou sem mínimo).</param>
/// <param name="KgSaco">O peso do saco da compra mais recente em sacos (nulo: comprado em kg): o saldo também sai em sacos.</param>
/// <param name="Validades">As compras com validade que ainda devem estar no depósito, da que vence primeiro para a última.</param>
/// <param name="UltimaEntrada">O dia da última compra ou contagem (os avisos do estoque voltam a valer depois dela).</param>
public sealed record SituacaoEstoque(
    ProdutoRacao Produto,
    decimal SaldoKg,
    decimal ConsumoKgDia,
    DateOnly? Ate,
    decimal? PrecoKg,
    NivelEstoque Nivel,
    DateOnly? UltimaContagem,
    string Frase,
    decimal? MinimoKg = null,
    string? FraseMinimo = null,
    decimal? KgSaco = null,
    IReadOnlyList<ValidadeNoEstoque>? Validades = null,
    DateOnly? UltimaEntrada = null)
{
    public IReadOnlyList<ValidadeNoEstoque> Validades { get; init; } = Validades ?? [];

    /// <summary>O saldo pela conta chegou ao mínimo que o produtor definiu (ou acabou, com mínimo definido).</summary>
    public bool AbaixoDoMinimo => MinimoKg is { } minimo && SaldoKg <= minimo;
}

/// <summary>"Me avise quando tiver menos de X kg": o estoque mínimo de um produto, definido pelo produtor.</summary>
public sealed record MinimoRacao(long Id, ProdutoRacao Produto, decimal Kg);

/// <summary>
/// Um produto que um lote come e que não está no estoque (nem nas compras, nem nas contagens): o app não desconta nada
/// dele. Quase sempre é o mesmo produto lançado com outro nome ou outro tipo na compra.
/// </summary>
/// <param name="Parecidos">Os produtos do estoque que podem ser o mesmo: primeiro os do mesmo tipo, depois os de outro tipo com nome parecido.</param>
/// <param name="SuplementoId">O registro do "O que ele come" (nulo: comida da engorda).</param>
public sealed record ComidaSemEstoque(Guid LoteId, long? SuplementoId, ProdutoRacao Produto, IReadOnlyList<ProdutoRacao> Parecidos);

/// <summary>Como está uma compra com validade: já venceu, vai vencer antes de ser usada no ritmo de hoje, ou acaba antes.</summary>
public enum NivelValidade { Vencida, VaiSobrar, SemConsumo, AcabaAntes }

/// <summary>
/// Uma compra com validade que ainda deve estar no depósito (pela conta, gastando primeiro o que vence primeiro): quanto
/// dela resta, quanto vai vencer sem ser usado no ritmo de hoje e a frase.
/// </summary>
public sealed record ValidadeNoEstoque(long CompraId, DateOnly Compra, DateOnly VenceEm, decimal KgNoEstoque, decimal KgQueVence, NivelValidade Nivel,
    string Frase)
{
    /// <summary>Precisa de atenção: venceu ou vai vencer sem ser usada.</summary>
    public bool Alerta => Nivel is NivelValidade.Vencida or NivelValidade.VaiSobrar or NivelValidade.SemConsumo;
}
