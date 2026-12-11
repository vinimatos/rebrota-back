namespace Rebrota.Core.Dominio;

/// <summary>
/// Os primeiros passos para a fazenda usar o app: o que lançar, em que ordem. Gravado em minúsculas com sublinhado
/// (<c>passo_inicial.passo</c>) só para o "não uso isso" e a confirmação dos pastos.
/// </summary>
public enum PassoInicial
{
    Pastos, Rebanho, Pesagem, Leite, AguaDoLote, AguaGuardada, Comida, ContagemEstoque, EstoqueMinimo,
    CustosFixos, Estruturas, ComidaNoCampo, Saude, NotaDoCorpo, Pluviometro, Equipe,
}

/// <summary>Essencial: sem ele as contas do app não fecham. Recomendado: deixa o acompanhamento completo.</summary>
public enum EtapaPasso { Essencial, Recomendado }

/// <summary>
/// Depois: depende de um passo anterior (pesar o lote sem lote cadastrado). Adiado: o produtor deixou para depois ("Fazer
/// depois"); continua faltando, mas o próximo passo pula ele até os outros acabarem, para nenhum passo travar o cartão.
/// </summary>
public enum SituacaoPasso { Feito, Falta, NaoUso, Depois, Adiado }

/// <summary>A parte do administrador: desenho da fazenda (KML) e a primeira foto boa do satélite.</summary>
public enum PreparoFazenda { SemDesenho, SemFoto, Pronta }

/// <summary>Um lote, represa ou cisterna que ainda falta num passo (o Id é o do endereço da tela dele).</summary>
public sealed record ItemPendente(string Id, string Nome);

/// <summary>O que já foi lançado na fazenda, contado no banco (<c>RepositorioPrimeirosPassos</c>), para a regra dos passos.</summary>
public sealed record RetratoDaFazenda
{
    public bool TemDesenho { get; init; }
    public bool TemFoto { get; init; }
    /// <summary>O produtor já mexeu nos pastos (renomeou, dividiu ou juntou): conta como conferido.</summary>
    public bool PastosMexidos { get; init; }
    public bool PastosConfirmados { get; init; }
    public IReadOnlyList<ItemPendente> Lotes { get; init; } = [];
    public IReadOnlyList<ItemPendente> LotesSemPeso { get; init; } = [];
    public IReadOnlyList<ItemPendente> LotesSemAgua { get; init; } = [];
    public IReadOnlyList<ItemPendente> LotesSemComida { get; init; } = [];
    /// <summary>Lotes ativos marcados como de leite (sem nenhum, o passo do leite não aparece).</summary>
    public IReadOnlyList<ItemPendente> LotesDeLeite { get; init; } = [];
    /// <summary>Lotes de leite sem nenhum leite lançado.</summary>
    public IReadOnlyList<ItemPendente> LotesDeLeiteSemLeite { get; init; } = [];
    public int Represas { get; init; }
    public IReadOnlyList<ItemPendente> RepresasSemProfundidade { get; init; } = [];
    /// <summary>Cisternas e caixas d'água cadastradas na manutenção.</summary>
    public int Reservatorios { get; init; }
    public IReadOnlyList<ItemPendente> ReservatoriosSemCapacidade { get; init; } = [];
    /// <summary>Produtos no estoque (com compra ou contagem valendo).</summary>
    public int ProdutosNoEstoque { get; init; }
    public int Contagens { get; init; }
    public int Minimos { get; init; }
    public int CustosFixos { get; init; }
    public int Estruturas { get; init; }
    public int ReservasNoCampo { get; init; }
    public int EventosSaude { get; init; }
    public int NotasDoCorpo { get; init; }
    public int DiasDePluviometro { get; init; }
    public int Equipe { get; init; }
    public IReadOnlySet<PassoInicial> NaoUsa { get; init; } = new HashSet<PassoInicial>();
    /// <summary>Os passos que o produtor deixou para depois.</summary>
    public IReadOnlySet<PassoInicial> Adiados { get; init; } = new HashSet<PassoInicial>();
}

/// <param name="Pendentes">O que falta no passo (lotes sem pesagem, represas sem profundidade...), para a tela levar direto.</param>
/// <param name="Antes">O passo que precisa vir antes (só com <see cref="SituacaoPasso.Depois"/>).</param>
public sealed record PassoDaFazenda(
    PassoInicial Tipo,
    EtapaPasso Etapa,
    SituacaoPasso Situacao,
    string Titulo,
    string OQueFazer,
    string PorQue,
    string Botao,
    string? Detalhe,
    IReadOnlyList<ItemPendente> Pendentes,
    bool PodeNaoUsar,
    PassoInicial? Antes = null)
{
    public bool Pronto => Situacao is SituacaoPasso.Feito or SituacaoPasso.NaoUso;
    /// <summary>Ainda por fazer, deixado ou não para depois: mostra o que fazer e o botão do passo.</summary>
    public bool PorFazer => Situacao is SituacaoPasso.Falta or SituacaoPasso.Adiado;
}

/// <summary>Os passos da fazenda, o próximo a fazer e quantos dos essenciais estão prontos.</summary>
public sealed record GuiaPrimeirosPassos(
    PreparoFazenda Preparo,
    string? FrasePreparo,
    IReadOnlyList<PassoDaFazenda> Passos,
    PassoDaFazenda? Proximo,
    int EssenciaisProntos,
    int Essenciais,
    string Progresso)
{
    public bool EssenciaisFeitos => EssenciaisProntos == Essenciais;
    public IEnumerable<PassoDaFazenda> DaEtapa(EtapaPasso etapa) => Passos.Where(p => p.Etapa == etapa);
}

/// <summary>O andamento de uma fazenda no painel de suporte.</summary>
public sealed record AndamentoDaFazenda(Guid FazendaId, string Fazenda, string? Dono, DateTimeOffset? UltimoAcessoDono, GuiaPrimeirosPassos Guia);
