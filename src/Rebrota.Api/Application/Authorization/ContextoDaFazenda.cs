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

    internal void Definir(Fazenda fazenda, AcessoNaFazenda acesso) => (_fazenda, _acesso) = (fazenda, acesso);
}
