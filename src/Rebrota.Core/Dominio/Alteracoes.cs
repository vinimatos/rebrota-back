namespace Rebrota.Core.Dominio;

/// <summary>O tipo de registro que foi corrigido ou excluído (coluna <c>alteracao.registro</c>).</summary>
public enum RegistroAlterado { RacaoCompra, RacaoContagem, RacaoSaida, CustoFixo, Protocolo, Despesa, LeiteProducao, LeiteVenda, Ingrediente, LoteConta }

/// <summary>O que foi feito: corrigido (antes e depois), excluído (sai das contas, fica guardado) ou parado (custo que se repete).</summary>
public enum OperacaoAlteracao { Corrigiu, Excluiu, Parou }

/// <summary>
/// Uma linha do rastro: o registro como estava (<see cref="Antes"/>) e como ficou (<see cref="Depois"/>, nulo na
/// exclusão), em JSON com os nomes das colunas do banco, quem fez e quando.
/// </summary>
public sealed record Alteracao(long Id, RegistroAlterado Registro, long RegistroId, OperacaoAlteracao Operacao, string Antes, string? Depois,
    string Usuario, DateTimeOffset Em);

/// <summary>Quem lançou e quando, a última correção e a exclusão (se houve) de um lançamento.</summary>
public sealed record Rastro(DateTimeOffset CriadoEm, string CriadoPor, DateTimeOffset? AtualizadoEm, string? AtualizadoPor,
    DateTimeOffset? ExcluidoEm, string? ExcluidoPor)
{
    public bool Excluido => ExcluidoEm is not null;

    /// <summary>
    /// A versão do lançamento (a última gravação), que vai escondida no formulário de correção: se outra pessoa
    /// corrigiu nesse meio-tempo, a correção é recusada em vez de passar por cima.
    /// </summary>
    public DateTimeOffset Versao => AtualizadoEm ?? CriadoEm;
}

/// <summary>O resultado de uma correção: feita, lançamento que não existe (ou já excluído) ou corrigido por outra pessoa antes.</summary>
public enum ResultadoCorrecao { Corrigido, NaoEncontrado, AlteradoPorOutro }

public static class RotulosAlteracao
{
    /// <summary>"a compra", "o custo fixo"... para "Corrigiu a compra".</summary>
    public static string ComArtigo(this RegistroAlterado registro) => registro switch
    {
        RegistroAlterado.RacaoCompra => "a compra",
        RegistroAlterado.RacaoContagem => "a contagem",
        RegistroAlterado.RacaoSaida => "a saída",
        RegistroAlterado.CustoFixo => "o custo",
        RegistroAlterado.Despesa => "a despesa",
        RegistroAlterado.LeiteProducao => "o leite do dia",
        RegistroAlterado.LeiteVenda => "a venda do leite",
        RegistroAlterado.Ingrediente => "o alimento",
        RegistroAlterado.LoteConta => "a conta do lote",
        _ => "o protocolo",
    };

    public static string Nome(this OperacaoAlteracao operacao) => operacao switch
    {
        OperacaoAlteracao.Corrigiu => "Corrigiu",
        OperacaoAlteracao.Excluiu => "Excluiu",
        _ => "Parou",
    };
}
