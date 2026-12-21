namespace Rebrota.Core.Dominio;

/// <summary>O que a cotação precifica. Gravada em minúsculas (<c>boi_gordo</c>).</summary>
public enum CategoriaCotacao { BoiGordo, VacaGorda, NovilhaGorda, BoiMagro }

/// <summary>Preço por arroba (15 kg de carcaça) ou por cabeça (com o peso de referência).</summary>
public enum UnidadeCotacao { Arroba, Cabeca }

/// <summary>De onde veio: a busca automática da SEAGRI-BA, um lançamento à mão ou as referências do documento técnico.</summary>
public enum OrigemCotacao { Automatica, Manual, Documento }

public enum StatusBuscaCotacao { Executando, Concluida, ForaDoAr }

/// <summary>
/// Uma cotação guardada. <see cref="FazendaId"/> preenchido: o preço que ofereceram ao produtor daquela fazenda; nulo:
/// referência pública. <see cref="ExcluidaEm"/>: lançada por engano, fica no histórico e sai das contas.
/// </summary>
public sealed record Cotacao(long Id, Guid? FazendaId, CategoriaCotacao Categoria, UnidadeCotacao Unidade, decimal? PesoReferenciaKg, string Praca,
    string PracaChave, string Uf, DateOnly Data, decimal Preco, OrigemCotacao Origem, string Fonte, string? Url, string? Usuario,
    DateTimeOffset CriadoEm, DateTimeOffset? ExcluidaEm = null)
{
    public bool Valendo => ExcluidaEm is null;
}

/// <summary>Uma linha lida da fonte automática, antes de gravar.</summary>
public sealed record CotacaoLida(DateOnly Data, string Praca, string Uf, CategoriaCotacao Categoria, UnidadeCotacao Unidade, decimal Preco);

/// <summary>Uma rodada da busca automática: o período pedido, o que veio e, se falhou, o motivo.</summary>
public sealed record BuscaCotacao(long Id, string Fonte, DateTimeOffset Inicio, DateTimeOffset? Fim, DateOnly Desde, DateOnly Ate,
    StatusBuscaCotacao Status, int Lidas, int Novas, DateOnly? UltimaData, string? Mensagem, string? Usuario);

/// <summary>
/// O preço que vale numa conta: a cotação escolhida, há quantos dias ela é e se já passou da validade
/// (<c>cotacao_validade_dias</c>: a tela pede para conferir o preço de hoje).
/// </summary>
public sealed record PrecoDeReferencia(Cotacao Cotacao, int DiasAtras, bool Velha)
{
    public decimal Preco => Cotacao.Preco;
}

/// <summary>
/// A cotação mais nova de uma praça, para o produtor: só as públicas da busca automática e as lançadas à mão. A
/// distância vai do centro da cidade da praça até a fazenda desenhada, calculada no banco (nula: a praça ainda não tem
/// ponto ou a fazenda não tem desenho). <see cref="Fonte"/>: de onde veio, para a atribuição que a fonte pede
/// (<see cref="Servicos.LeitorAgroDoc"/>); a tela não mostra as outras. <see cref="DataAnterior"/> e
/// <see cref="PrecoAnterior"/>: a cotação anterior da mesma praça (de um dia antes do da mais nova, com as mesmas regras),
/// para a variação; nulas na primeira cotação da praça.
/// </summary>
public sealed record PrecoNaPraca(string Praca, string PracaChave, string Uf, DateOnly Data, decimal Preco, int? DistanciaKm, string? Fonte = null,
    DateOnly? DataAnterior = null, decimal? PrecoAnterior = null)
{
    /// <summary>É a média de um estado (AgroDoc AI), não o preço de uma cidade.</summary>
    public bool MediaDoEstado => Fonte == Servicos.LeitorAgroDoc.Fonte;

    /// <summary>Quanto o preço mudou desde a cotação anterior da praça, em reais (negativo: caiu); nula sem a anterior.</summary>
    public decimal? Variacao => PrecoAnterior is { } antes ? Preco - antes : null;
}

/// <summary>Uma praça na lista do produtor: o preço, há quantos dias ele é, se já passou da validade e se é a cidade da fazenda.</summary>
public sealed record PracaComPreco(PrecoNaPraca Cotacao, int DiasAtras, bool Velha, bool MesmaCidade)
{
    public decimal Preco => Cotacao.Preco;
}

/// <summary>
/// As praças com preço da arroba de uma categoria, da mais perto para a mais longe. <see cref="Sugerida"/>: a mais
/// perto, quando o preço dela ainda vale (vem no campo do preço); nula quando a mais perto está velha ou não há praça.
/// </summary>
public sealed record PrecosNasPracas(CategoriaCotacao Categoria, IReadOnlyList<PracaComPreco> Pracas, PracaComPreco? Sugerida)
{
    /// <summary>
    /// Quantas ficam à vista, do começo da lista: a da cidade da fazenda e as até o raio
    /// (<see cref="Servicos.ServicoCotacao.RaioPracasKm"/>); nenhuma no raio, só a mais perto.
    /// </summary>
    public int AVista { get; init; }

    /// <summary>As do raio, da mais perto para a mais longe (a primeira em destaque).</summary>
    public IEnumerable<PracaComPreco> Principais => Pracas.Take(AVista);
    /// <summary>As de fora do raio e as sem distância (no fim), em "Ver mais praças".</summary>
    public IEnumerable<PracaComPreco> MaisPracas => Pracas.Skip(AVista);
    public bool Vazia => Pracas.Count == 0;
    /// <summary>A categoria do lote que ficou sem cotação (a lista é a do boi gordo); nula quando é a pedida.</summary>
    public CategoriaCotacao? SemPrecoDe { get; init; }
    /// <summary>O estado da fazenda (para dizer de onde é a média de estado na atribuição).</summary>
    public string Uf { get; init; } = "";
}

/// <summary>
/// Uma praça acompanhada (<c>praca_monitorada</c>) sem cotação pública do boi gordo recente: a última (nula: nunca
/// lançada) e há quantos dias. <see cref="Praca"/>: o nome do cadastro da praça acompanhada.
/// </summary>
public sealed record PracaSemAtualizacao(string Uf, string PracaChave, string Praca, DateOnly? UltimaCotacao, int? DiasSemAtualizar);

/// <summary>Uma praça com cotação pública e o ponto dela no mapa (nulo: falta completar na área técnica).</summary>
public sealed record PracaNoMapa(string Uf, string PracaChave, string Praca, double? Latitude, double? Longitude)
{
    public bool TemPonto => Latitude is not null;
}

public static class RotulosCotacao
{
    public static string Nome(this CategoriaCotacao categoria) => categoria switch
    {
        CategoriaCotacao.BoiGordo => "Boi gordo",
        CategoriaCotacao.VacaGorda => "Vaca gorda",
        CategoriaCotacao.NovilhaGorda => "Novilha gorda",
        _ => "Boi magro",
    };

    public static string Nome(this UnidadeCotacao unidade) => unidade == UnidadeCotacao.Arroba ? "por arroba" : "por cabeça";

    public static string Nome(this OrigemCotacao origem) => origem switch
    {
        OrigemCotacao.Automatica => "Busca automática",
        OrigemCotacao.Manual => "Lançada à mão",
        _ => "Documento técnico",
    };
}
