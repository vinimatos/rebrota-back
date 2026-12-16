namespace Rebrota.Core.Dominio;

/// <summary>O que é a estrutura. Gravado em minúsculas com sublinhado (<c>.Banco()</c>).</summary>
/// <remarks>
/// Colchete: a porteira simples de arame e varas, comum no sertão. Curral (de manejo), balança, tronco, embarcadouro e
/// galpão chegam também pela obra pronta de "Melhorias e obras".
/// </remarks>
public enum TipoEstrutura { Cerca, Porteira, Colchete, Bebedouro, Bomba, Poco, Cocho, Cisterna, CaixaDagua, AguaEncanada, Curral, Balanca, Tronco, Embarcadouro, Galpao, Outro }

/// <summary>O que aconteceu com a estrutura: problema visto, reparo feito ou revisão (olhou e está em ordem).</summary>
public enum TipoOcorrencia { Problema, Reparo, Revisao }

/// <summary>
/// Uma estrutura da fazenda, com o pasto (opcional) e o ponto no mapa (opcional). Um cadastro vale por um grupo num pasto
/// ("12 cochos de tonel"): a quantidade e as medidas dependem do tipo (<see cref="RotulosManutencao"/>).
/// </summary>
/// <param name="CapacidadeLitros">Cisterna e caixa d'água: quanto cabe.</param>
/// <param name="NivelPct">Cisterna e caixa d'água: como estava (0 a 100) no dia <paramref name="NivelEm"/>, informado pelo produtor.</param>
/// <param name="FundoPct">Cisterna e caixa d'água: o fundo que não se usa, em % da capacidade (nulo: não informado, conta tudo).</param>
/// <param name="Medidas">Quantos são e as medidas (o comprimento de cada cocho, os litros de cada bebedouro, os metros da cerca).</param>
public sealed record Estrutura(long Id, TipoEstrutura Tipo, string Nome, Guid? AreaId, string? AreaNome, double? Latitude, double? Longitude,
    int? CapacidadeLitros = null, int? NivelPct = null, DateOnly? NivelEm = null, int? FundoPct = null, MedidasEstrutura? Medidas = null)
{
    /// <summary>Litros que dá para usar: do nível até o fundo. Nulo sem capacidade ou sem nível.</summary>
    public double? LitrosUteis => CapacidadeLitros is { } c && NivelPct is { } n ? c * Math.Max(0, n - (FundoPct ?? 0)) / 100.0 : null;

    /// <summary>Quantos são (1 nos tipos que não se contam).</summary>
    public int Quantidade => Medidas?.Quantidade ?? 1;

    /// <summary>Cocho: os metros de todos juntos (o comprimento de cada um vezes quantos são). Nulo sem o comprimento.</summary>
    public decimal? MetrosDeCocho => Tipo == TipoEstrutura.Cocho && Medidas?.ComprimentoM is { } cada ? cada * Quantidade : null;

    /// <summary>Bebedouro: os litros de todos juntos. Nulo sem os litros de cada um.</summary>
    public int? LitrosDeBebedouro => Tipo == TipoEstrutura.Bebedouro && Medidas?.LitrosCada is { } cada ? cada * Quantidade : null;
}

/// <summary>
/// Quantos são e as medidas de uma estrutura, cada uma só no tipo que a usa: <paramref name="ComprimentoM"/> no cocho (de
/// cada um), <paramref name="LitrosCada"/> no bebedouro (de cada um), <paramref name="ExtensaoM"/> na cerca (ela toda).
/// </summary>
public sealed record MedidasEstrutura(int Quantidade = 1, decimal? ComprimentoM = null, int? LitrosCada = null, int? ExtensaoM = null)
{
    public static readonly MedidasEstrutura Uma = new();
}

/// <summary>O total de um tipo na fazenda, para o resumo da lista ("34 cochos em 3 pastos · 29 m de cocho").</summary>
/// <param name="Metros">Cocho: os metros de todos; cerca: os metros de todas. Nulo quando falta a medida de algum.</param>
/// <param name="Litros">Bebedouro: os litros de todos. Nulo quando falta a medida de algum.</param>
public sealed record TotalDeEstruturas(TipoEstrutura Tipo, int Quantidade, int Pastos, decimal? Metros, int? Litros);

/// <summary>Como o nível da cisterna foi medido. Gravado em minúsculas (<c>.Banco()</c>).</summary>
public enum MetodoMedicao { Olhado, Regua }

/// <summary>Uma medição do nível de uma cisterna ou caixa d'água. Não se edita: a mais recente vale.</summary>
/// <param name="Quem">Nome de quem lançou; nulo nas medições de antes do histórico.</param>
public sealed record MedicaoAgua(long Id, long EstruturaId, int NivelPct, DateOnly Data, MetodoMedicao Metodo, string? Quem);

/// <summary>Uma medição a gravar. <paramref name="Envio"/> é o código do formulário, para o reenvio sem sinal não duplicar.</summary>
public sealed record MedicaoNova(int NivelPct, DateOnly Data, MetodoMedicao Metodo, Guid UsuarioId, Guid? Envio);

/// <summary>
/// Um carro-pipa que encheu a cisterna ou a caixa d'água: o dia, os litros que vieram e quanto custou (nulo: não
/// informado). Não se edita: lançou errado, exclui e lança de novo.
/// </summary>
/// <param name="Quem">Nome de quem lançou.</param>
public sealed record CarroPipa(long Id, long EstruturaId, DateOnly Data, int Litros, decimal? Valor, string? Quem);

/// <summary>
/// Um carro-pipa a gravar e, quando o produtor disse como a cisterna ficou depois, a medição do nível que entra junto.
/// <paramref name="Envio"/> é o código do formulário, para o reenvio sem sinal não duplicar.
/// </summary>
public sealed record CarroPipaNovo(DateOnly Data, int Litros, decimal? Valor, int? NivelDepois, Guid UsuarioId, Guid? Envio);

/// <summary>Um problema, reparo ou revisão de uma estrutura.</summary>
/// <param name="Quantidade">Num grupo, quantos ele pegou ("3 dos 34 rachados"); nulo: não informado.</param>
public sealed record Ocorrencia(long Id, long EstruturaId, TipoOcorrencia Tipo, DateOnly Data, string Descricao, decimal? Custo,
    DateOnly? ProximaRevisao, bool TemFoto, int? Quantidade = null);

/// <summary>Como a estrutura está hoje: problemas em aberto, a próxima revisão e se ela passou.</summary>
public sealed record SituacaoEstrutura(Estrutura Estrutura, IReadOnlyList<Ocorrencia> ProblemasAbertos, DateOnly? ProximaRevisao, bool RevisaoVencida,
    Ocorrencia? Ultima)
{
    public bool EmOrdem => ProblemasAbertos.Count == 0 && !RevisaoVencida;

    /// <summary>Quantos do grupo estão com problema em aberto (os que o problema disse; nunca mais que o grupo).</summary>
    public int Afetados => Math.Min(Estrutura.Quantidade, ProblemasAbertos.Sum(p => p.Quantidade ?? 0));

    /// <summary>Quantos dá para usar: o grupo menos os com problema em aberto.</summary>
    public int EmUso => Estrutura.Quantidade - Afetados;
}

/// <summary>O que vai no cocho do pasto, do que pede menos cocho por cabeça para o que pede mais.</summary>
public enum UsoDoCocho { Sal, Proteinado, Racao }

/// <summary>Um lote que está agora num pasto: quantos animais e o que ele come no cocho (os suplementos em uso).</summary>
public sealed record GadoNoCocho(Guid AreaId, int Animais, IReadOnlyList<TipoSuplemento> Comendo);

/// <summary>
/// O cocho de um pasto contra o gado que está lá: os metros em uso (sem os com problema em aberto), o espaço por cabeça
/// para o que vai no cocho e quantos animais cabem. <paramref name="Cabem"/> nulo quando falta o comprimento de algum
/// cocho do pasto (a conta ficaria menor do que é).
/// </summary>
public sealed record CochoDoPasto(Guid AreaId, string AreaNome, int Animais, UsoDoCocho Uso, decimal CmPorCabeca, decimal MetrosEmUso,
    int SemMedida, int? Cabem)
{
    /// <summary>Tem gado e o cocho não dá para todos.</summary>
    public bool Falta => Cabem is { } cabem && Animais > cabem;
}

/// <summary>
/// Uma mudança de pasto de parte (ou de todo) um grupo: de qual saíram, para qual foram (o mesmo, quando o grupo todo
/// mudou), os pastos de antes e de depois, quantos, o dia e quem lançou.
/// </summary>
public sealed record MudancaDeEstrutura(long Id, long DeEstruturaId, long ParaEstruturaId, string? DeArea, string? ParaArea, int Quantidade,
    DateOnly Data, string? Quem);

/// <summary>Como ficou o pedido de levar para outro pasto.</summary>
public enum DesfechoMudanca { Feita, JaFeita, NaoTemTantos, DestinoInvalido }

/// <summary>O desfecho e o grupo para onde foram (nulo quando não foi feita).</summary>
public sealed record ResultadoMudanca(DesfechoMudanca Desfecho, long? ParaEstruturaId = null);

public static class RotulosManutencao
{
    public static string Nome(this TipoEstrutura tipo) => tipo switch
    {
        TipoEstrutura.Cerca => "Cerca",
        TipoEstrutura.Porteira => "Porteira",
        TipoEstrutura.Colchete => "Colchete",
        TipoEstrutura.Bebedouro => "Bebedouro",
        TipoEstrutura.Bomba => "Bomba",
        TipoEstrutura.Poco => "Poço",
        TipoEstrutura.Cocho => "Cocho",
        TipoEstrutura.Cisterna => "Cisterna",
        TipoEstrutura.CaixaDagua => "Caixa d'água",
        TipoEstrutura.AguaEncanada => "Água encanada",
        TipoEstrutura.Curral => "Curral",
        TipoEstrutura.Balanca => "Balança",
        TipoEstrutura.Tronco => "Tronco",
        TipoEstrutura.Embarcadouro => "Embarcadouro",
        TipoEstrutura.Galpao => "Galpão",
        _ => "Outra",
    };

    public static string Nome(this MetodoMedicao metodo) => metodo switch
    {
        MetodoMedicao.Regua => "Na régua ou marca",
        _ => "Olhando",
    };

    /// <summary>"cochos", "porteiras": o nome com mais de um ("unidades" na outra).</summary>
    public static string NomePlural(this TipoEstrutura tipo) => tipo switch
    {
        TipoEstrutura.Cerca => "cercas",
        TipoEstrutura.Porteira => "porteiras",
        TipoEstrutura.Colchete => "colchetes",
        TipoEstrutura.Bebedouro => "bebedouros",
        TipoEstrutura.Bomba => "bombas",
        TipoEstrutura.Poco => "poços",
        TipoEstrutura.Cocho => "cochos",
        TipoEstrutura.Cisterna => "cisternas",
        TipoEstrutura.CaixaDagua => "caixas d'água",
        TipoEstrutura.AguaEncanada => "pontos de água encanada",
        TipoEstrutura.Curral => "currais",
        TipoEstrutura.Balanca => "balanças",
        TipoEstrutura.Tronco => "troncos",
        TipoEstrutura.Embarcadouro => "embarcadouros",
        TipoEstrutura.Galpao => "galpões",
        _ => "unidades",
    };

    /// <summary>"1 cocho", "12 cochos", "1 unidade".</summary>
    public static string Quantos(this TipoEstrutura tipo, int quantidade) =>
        $"{Numeros.Inteiro(quantidade)} {(quantidade == 1 ? tipo == TipoEstrutura.Outro ? "unidade" : tipo.Nome().ToLowerInvariant() : tipo.NomePlural())}";

    /// <summary>
    /// Tipos que se contam: um cadastro vale por um grupo ("12 cochos"). Bomba, poço, cisterna, caixa d'água e água
    /// encanada ficam um por cadastro (cada um tem nível, conserto e história próprios); cerca se mede em metros.
    /// </summary>
    public static bool SeConta(this TipoEstrutura tipo) =>
        tipo is TipoEstrutura.Cocho or TipoEstrutura.Bebedouro or TipoEstrutura.Porteira or TipoEstrutura.Colchete or TipoEstrutura.Outro;

    /// <summary>Cocho: o comprimento de cada um, para saber quantos metros de cocho há no pasto.</summary>
    public static bool MedeComprimento(this TipoEstrutura tipo) => tipo == TipoEstrutura.Cocho;

    /// <summary>Bebedouro: os litros de cada um.</summary>
    public static bool MedeLitros(this TipoEstrutura tipo) => tipo == TipoEstrutura.Bebedouro;

    /// <summary>Cerca: os metros dela toda.</summary>
    public static bool MedeExtensao(this TipoEstrutura tipo) => tipo == TipoEstrutura.Cerca;

    /// <summary>O tipo tem quantidade ou medida para informar.</summary>
    public static bool TemMedidas(this TipoEstrutura tipo) => tipo.SeConta() || tipo.MedeExtensao();

    /// <summary>Muda de pasto: os que se contam e a bomba. Cerca, poço, cisterna, caixa d'água e água encanada ficam onde estão.</summary>
    public static bool SeMuda(this TipoEstrutura tipo) => tipo.SeConta() || tipo == TipoEstrutura.Bomba;

    public static string Nome(this UsoDoCocho uso) => uso switch
    {
        UsoDoCocho.Sal => "sal mineral",
        UsoDoCocho.Proteinado => "proteinado",
        _ => "ração ou volumoso no cocho",
    };

    /// <summary>Cisterna e caixa d'água: o nível é medido pelo produtor (poço e água encanada não têm nível na conta).</summary>
    public static bool TemNivel(this TipoEstrutura tipo) => tipo is TipoEstrutura.Cisterna or TipoEstrutura.CaixaDagua;

    public static string Nome(this TipoOcorrencia tipo) => tipo switch
    {
        TipoOcorrencia.Problema => "Problema",
        TipoOcorrencia.Reparo => "Reparo",
        _ => "Revisão",
    };

    /// <summary>Estrutura que leva água ao gado: problema nela é mais urgente.</summary>
    public static bool DaAgua(this TipoEstrutura tipo) =>
        tipo is TipoEstrutura.Bebedouro or TipoEstrutura.Bomba or TipoEstrutura.Poco or TipoEstrutura.Cisterna or TipoEstrutura.CaixaDagua
            or TipoEstrutura.AguaEncanada;

    /// <summary>Fonte onde o lote pode beber (fora as represas, que o satélite vê).</summary>
    public static bool FonteDeAgua(this TipoEstrutura tipo) =>
        tipo is TipoEstrutura.Cisterna or TipoEstrutura.CaixaDagua or TipoEstrutura.Poco or TipoEstrutura.AguaEncanada;

    /// <summary>Poço e água encanada: a conta trata como fonte que não acaba (depende da bomba e do fornecimento).</summary>
    public static bool NaoAcaba(this TipoEstrutura tipo) => tipo is TipoEstrutura.Poco or TipoEstrutura.AguaEncanada;
}
