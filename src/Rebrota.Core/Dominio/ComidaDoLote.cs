namespace Rebrota.Core.Dominio;

/// <summary>
/// A troca de comida combinada com o produtor: quando a comida de agora do lote (<see cref="DepoisDe"/>, o registro em
/// suplemento) acabar, ele passa a comer <see cref="Produto"/> (copiado do que outro lote come: "Quando a ração acabar,
/// os Garrotes passam para o Proteico-energético, como os Bezerros?"). Sem <see cref="Tipo"/>, o produtor disse que não
/// troca. <see cref="FeitaEm"/>: a troca foi lançada. <see cref="PerguntarAPartir"/>: a pergunta "Acabou?" não aparece
/// antes desse dia ("Ainda não" adia).
/// </summary>
public sealed record TrocaDeComida(long Id, Guid LoteId, long DepoisDe, TipoSuplemento? Tipo, string? Nome, decimal? KgDiaPorAnimal,
    decimal? PrecoKg, bool? TemUreia, DateOnly PerguntarAPartir, DateOnly? FeitaEm)
{
    /// <summary>O produtor disse que o lote não passa para outra comida.</summary>
    public bool Recusada => Tipo is null;

    /// <summary>Combinada e ainda não feita: entra na conta dos dias e na pergunta "Acabou?".</summary>
    public bool Pendente => Tipo is not null && KgDiaPorAnimal is not null && FeitaEm is null;

    public ProdutoRacao? Produto => Tipo is { } tipo ? new ProdutoRacao(tipo, Nome) : null;

    /// <summary>O nome que o produtor deu ("Boi Forte") ou o tipo ("proteico-energético"), como <see cref="Suplemento.NomeNaTela"/>.</summary>
    public string NomeNaTela => string.IsNullOrWhiteSpace(Nome) ? Tipo?.Nome().ToLowerInvariant() ?? "" : Nome.Trim();
}

/// <summary>O que a tela de perguntas sobre a comida do lote precisa saber de cada lote ativo.</summary>
/// <param name="Come">Os registros do que ele come, os em uso e os encerrados (a troca olha o que ele comia).</param>
/// <param name="SoPasto">O produtor respondeu "Nada no cocho, só pasto".</param>
public sealed record LoteParaAComida(Guid Id, string Nome, int Quantidade, IReadOnlyList<Suplemento> Come, bool SoPasto);

/// <summary>
/// Os dias do suplemento com os lotes que combinaram passar para ele: "Só com o lote Bezerros" (quem come hoje) e "Com o
/// lote Garrotes comendo também: cerca de 22 dias, até 11 jan".
/// </summary>
/// <param name="Produto">Como a conta chama o produto (o nome da linha do estoque).</param>
/// <param name="Antes">As comidas que os lotes deixam (o resto de ração), pelo nome da linha do estoque: a linha delas
/// também diz para onde os lotes vão quando acabarem.</param>
public sealed record ProjecaoDaTroca(string Produto, IReadOnlyList<string> ComemHoje, IReadOnlyList<string> Lotes, int Dias, DateOnly Ate,
    IReadOnlyList<string>? Antes = null)
{
    /// <summary>A linha é a comida que os lotes deixam (não o produto novo).</summary>
    public bool Deixam(string nome) =>
        !string.Equals(Produto, nome, StringComparison.OrdinalIgnoreCase) && (Antes ?? []).Contains(nome, StringComparer.OrdinalIgnoreCase);
}
