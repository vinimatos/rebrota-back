using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Authorization;

/// <summary>
/// A fazenda da rota, já conferida pelo <see cref="AcessoFazendaAttribute"/> (por requisição). Os handlers usam daqui
/// em vez de ler a fazenda de novo, e nunca a comparam com o usuário por conta própria.
/// </summary>
public sealed class ContextoDaFazenda
{
    private Fazenda? _fazenda;
    private AcessoNaFazenda? _acesso;

    public bool Carregado => _fazenda is not null;

    public Fazenda Fazenda => _fazenda ?? throw new InvalidOperationException("Rota sem [AcessoFazenda]: a fazenda não foi conferida.");

    public AcessoNaFazenda Acesso => _acesso ?? throw new InvalidOperationException("Rota sem [AcessoFazenda]: a fazenda não foi conferida.");

    public Guid Id => Fazenda.Id;

    /// <summary>Vê os dados do produtor (gado, estoque, custos): dono, equipe e suporte; o administrador comum não.</summary>
    public bool VeGado => Acesso.VeDadosDoProdutor;

    /// <summary>Só lê (o administrador comum vendo como o produtor): a resposta esconde as ações de gravar.</summary>
    public bool SoLeitura => !Acesso.Grava;

    /// <summary>O vaqueiro: sem preço, custo, venda ou conta.</summary>
    public bool SemDinheiro => Acesso.SemDinheiro;

    /// <summary>Vê dinheiro: vê os dados do produtor e não é vaqueiro.</summary>
    public bool VeDinheiro => VeGado && !SemDinheiro;

    /// <summary>Nome do dono quando o suporte grava em nome dele; nulo nos outros casos.</summary>
    public string? EmNomeDe => Acesso.EmNomeDoDono ? Fazenda.DonoNome ?? "o produtor" : null;

    /// <summary>
    /// O que foi feito, com o detalhe que só o handler sabe ("apagou de vez o lote Garrotes, com 3 pesagens"): troca o
    /// texto fixo da <see cref="AcessoFazendaAttribute.Trilha"/> na trilha do suporte.
    /// </summary>
    public string? TrilhaDetalhada { get; set; }

    internal void Definir(Fazenda fazenda, AcessoNaFazenda acesso) => (_fazenda, _acesso) = (fazenda, acesso);
}
