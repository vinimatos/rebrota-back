namespace Rebrota.Core.Dominio;

/// <summary>
/// O papel do alimento na dieta: palma; volumoso com fibra (silagem, feno, capim); concentrado (grão, farelo, caroço);
/// ureia; mineral (núcleo, sal). Palma e volumoso são o volumoso da dieta; o resto é o concentrado.
/// </summary>
public enum ClasseIngrediente { Palma, Volumoso, Concentrado, Ureia, Mineral }

/// <summary>
/// Do que o alimento é feito: matéria seca em % da matéria natural; proteína bruta, energia (NDT), fibra (FDN) e
/// gordura (extrato etéreo) em % da matéria seca. A proteína da ureia é a equivalente (~280%).
/// </summary>
public sealed record ComposicaoIngrediente(decimal MsPct, decimal PbPct, decimal NdtPct, decimal FdnPct, decimal EePct);

/// <summary>Um alimento do catálogo do sistema, com a composição média e a fonte (<see cref="AValidar"/>: aproximado).</summary>
public sealed record IngredienteCatalogo(string Codigo, string Nome, ClasseIngrediente Classe, bool NaoUsual, ComposicaoIngrediente Composicao,
    string Fonte, bool AValidar, int Ordem, DateTimeOffset? AtualizadoEm, string? AtualizadoPor);

/// <summary>
/// Um alimento da fazenda: a cópia de um do catálogo (<see cref="Codigo"/>) ou um cadastrado lá, com a composição do
/// laudo (<see cref="Laudo"/>: de onde vêm os números; nulo = a tabela) e o produto do estoque de onde vem o preço da compra.
/// </summary>
public sealed record Ingrediente(long Id, string? Codigo, string Nome, ClasseIngrediente Classe, bool NaoUsual, ComposicaoIngrediente Composicao,
    string? Laudo, ProdutoRacao? Produto, Rastro Rastro)
{
    /// <summary>O caroço de algodão tem limite próprio (gordura).</summary>
    public bool Caroco => Codigo == CodigosIngrediente.CarocoAlgodao;
}

/// <summary>Os dados de um alimento para cadastrar ou corrigir.</summary>
public sealed record DadosIngrediente(string Nome, ClasseIngrediente Classe, bool NaoUsual, ComposicaoIngrediente Composicao, string? Laudo,
    ProdutoRacao? Produto);

/// <summary>Um preço informado do alimento (reais por kg como chega, na matéria natural).</summary>
public sealed record PrecoIngrediente(long Id, long IngredienteId, decimal PrecoKg, DateOnly Data, string Usuario, DateTimeOffset CriadoEm);

/// <summary>De onde vem o preço em uso: informado no alimento ou da compra mais recente do produto ligado no estoque.</summary>
public enum OrigemPreco { Informado, Compra }

/// <summary>O preço em uso de um alimento: o mais recente entre o informado e o da compra do produto ligado.</summary>
public sealed record PrecoEmUso(decimal PrecoKg, DateOnly Data, OrigemPreco Origem);

/// <summary>O alimento com o preço em uso, para a lista e para a conta da dieta.</summary>
public sealed record IngredienteComPreco(Ingrediente Ingrediente, PrecoEmUso? Preco);

/// <summary>Como acabou o cadastro ou a correção de um alimento.</summary>
public enum ResultadoIngrediente { Gravado, Repetido, NomeEmUso, ProdutoEmUso, NaoEncontrado, AlteradoPorOutro, EmUso }

/// <summary>Os códigos do catálogo que alguma regra usa.</summary>
public static class CodigosIngrediente
{
    public const string CarocoAlgodao = "caroco_algodao";
    public const string Palma = "palma";
    public const string SilagemSorgo = "silagem_sorgo";
    public const string FenoBuffel = "feno_buffel";
}

public static class RotulosIngrediente
{
    /// <summary>O nome do papel do alimento, em palavras do produtor.</summary>
    public static string Nome(this ClasseIngrediente classe) => classe switch
    {
        ClasseIngrediente.Palma => "Palma",
        ClasseIngrediente.Volumoso => "Volumoso com fibra (silagem, feno, capim)",
        ClasseIngrediente.Concentrado => "Ração e grão (milho, sorgo, farelo, caroço)",
        ClasseIngrediente.Ureia => "Ureia",
        _ => "Sal mineral ou núcleo",
    };

    /// <summary>Palma e volumoso com fibra são o volumoso da dieta; o resto é concentrado.</summary>
    public static bool Volumoso(this ClasseIngrediente classe) => classe is ClasseIngrediente.Palma or ClasseIngrediente.Volumoso;
}
