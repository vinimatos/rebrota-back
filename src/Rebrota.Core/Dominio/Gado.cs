namespace Rebrota.Core.Dominio;

/// <summary>
/// O que o lote é. A ordem é a da tela: gado, cabras, ovelhas, e por fim misto e outros. Gravada em minúsculas
/// (<c>.Banco()</c>); a espécie sai da categoria (<see cref="RotulosGado.Especie"/>).
/// </summary>
public enum CategoriaLote { Bezerro, Garrote, Novilha, Vaca, Boi, Touro, Cabrito, Cabra, Bode, Borrego, Ovelha, Carneiro, Misto, Outro }

/// <summary>A espécie do lote, tirada da categoria. Misto e outros não dizem a espécie.</summary>
public enum Especie { Bovino, Caprino, Ovino, NaoInformada }

/// <summary>Um lote de animais da fazenda, como o produtor cadastrou.</summary>
public sealed class Lote
{
    public Guid Id { get; init; }
    public Guid FazendaId { get; init; }
    public string Nome { get; init; } = "";
    public CategoriaLote Categoria { get; init; }
    /// <summary>Corte (peso, ganho, arroba) ou leite (o lote é ordenhado).</summary>
    public FinalidadeLote Finalidade { get; init; }
    public int Quantidade { get; init; }
    /// <summary>Peso médio informado no cadastro (opcional).</summary>
    public decimal? PesoMedioKg { get; init; }
    public DateOnly? DataPeso { get; init; }
    public bool Ativo { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
    /// <summary>Quando o lote foi encerrado (vendido, abatido...): sai da lista, o histórico fica.</summary>
    public DateOnly? EncerradoEm { get; init; }
    public MotivoEncerramento? MotivoEncerramento { get; init; }
}

public enum MotivoEncerramento { Vendido, Abatido, Morreram, Transferido, Engano }

/// <summary>
/// Uma edição do lote (nome, categoria ou quantidade), como foi registrada. <see cref="Correcao"/>: o número de animais
/// estava errado (ninguém entrou nem saiu).
/// </summary>
public sealed record AlteracaoLote(DateOnly Data, string Campo, string Antes, string Depois, bool Correcao = false);

/// <summary>Onde o lote esteve, de <see cref="Desde"/> até <see cref="Ate"/> (nulo = onde está agora).</summary>
public sealed class LoteLocal
{
    public long Id { get; init; }
    public Guid LoteId { get; init; }
    /// <summary>Nulo quando o produtor respondeu "não sei" ou quando o lote está num curral.</summary>
    public Guid? AreaId { get; init; }
    public string? AreaNome { get; init; }
    /// <summary>O curral do confinamento (nunca junto com a área).</summary>
    public Guid? CurralId { get; init; }
    public string? CurralNome { get; init; }
    public DateOnly Desde { get; init; }
    public DateOnly? Ate { get; init; }

    public bool Aberto => Ate is null;

    /// <summary>O nome do lugar: o pasto ou o curral (nulo: "não sei").</summary>
    public string? Lugar => AreaNome ?? CurralNome;
}

/// <summary>Lote com o lugar onde está agora, para as listas.</summary>
public sealed class LoteResumo
{
    public Guid Id { get; init; }
    public Guid FazendaId { get; init; }
    public string Nome { get; init; } = "";
    public CategoriaLote Categoria { get; init; }
    public FinalidadeLote Finalidade { get; init; }
    public int Quantidade { get; init; }
    public Guid? AreaId { get; init; }
    public string? AreaNome { get; init; }
    /// <summary>O curral do confinamento, quando o lote está nele (a área fica nula).</summary>
    public Guid? CurralId { get; init; }
    public string? CurralNome { get; init; }
    public DateOnly? Desde { get; init; }
    /// <summary>O nome do lugar: o pasto ou o curral (nulo: "não sei").</summary>
    public string? Lugar => AreaNome ?? CurralNome;
    /// <summary>Peso mais recente que se conhece (cadastro ou última pesagem).</summary>
    public decimal? PesoKg { get; init; }
    public DateOnly? DataPeso { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
}

/// <summary>
/// Números do gado que o responsável pode ajustar (seção <c>Gado</c> do appsettings). Nenhum deles é
/// referência validada para classificar a fazenda: servem só para as contas.
/// </summary>
public sealed class ConfiguracaoGado
{
    /// <summary>Uma unidade animal (UA) = 450 kg de peso vivo.</summary>
    public decimal KgPorUa { get; init; } = 450m;

    /// <summary>
    /// Opcional e vazio por padrão: sem referência validada, o app não diz se a lotação é alta ou baixa.
    /// Preenchido, a tela avisa quando a área passa desse número de UA por tarefa.
    /// </summary>
    public decimal? LimiteUaPorTarefa { get; init; }

    /// <summary>Menor intervalo entre duas pesagens para calcular o ganho por dia.</summary>
    public int IntervaloMinimoPesagemDias { get; init; } = 14;

    /// <summary>Kg de peso vivo por arroba, na conta do custo (a regra que o Cássio usa).</summary>
    public decimal KgPorArroba { get; init; } = 30m;

    /// <summary>
    /// Reserva legal mínima, em % do imóvel, para a conferência na área técnica. 20% fora da Amazônia
    /// Legal (Código Florestal, art. 12); ajuste para imóveis em outra situação.
    /// </summary>
    public decimal PercentualReservaLegal { get; init; } = 20m;
}

public static class RotulosGado
{
    /// <summary>"Vacas", "Bois": o nome do grupo nos botões e nos cartões.</summary>
    public static string Nome(this CategoriaLote categoria) => categoria switch
    {
        CategoriaLote.Bezerro => "Bezerros",
        CategoriaLote.Garrote => "Garrotes",
        CategoriaLote.Novilha => "Novilhas",
        CategoriaLote.Vaca => "Vacas",
        CategoriaLote.Boi => "Bois",
        CategoriaLote.Touro => "Touros",
        CategoriaLote.Cabrito => "Cabritos",
        CategoriaLote.Cabra => "Cabras",
        CategoriaLote.Bode => "Bodes",
        CategoriaLote.Borrego => "Borregos",
        CategoriaLote.Ovelha => "Ovelhas",
        CategoriaLote.Carneiro => "Carneiros",
        CategoriaLote.Misto => "Misto",
        _ => "Outros",
    };

    public static Dominio.Especie Especie(this CategoriaLote categoria) => categoria switch
    {
        CategoriaLote.Bezerro or CategoriaLote.Garrote or CategoriaLote.Novilha or CategoriaLote.Vaca or CategoriaLote.Boi
            or CategoriaLote.Touro => Dominio.Especie.Bovino,
        CategoriaLote.Cabrito or CategoriaLote.Cabra or CategoriaLote.Bode => Dominio.Especie.Caprino,
        CategoriaLote.Borrego or CategoriaLote.Ovelha or CategoriaLote.Carneiro => Dominio.Especie.Ovino,
        _ => Dominio.Especie.NaoInformada,
    };

    /// <summary>Grupo da categoria na tela de cadastro ("Gado", "Cabras", "Ovelhas", "Outros").</summary>
    public static string Grupo(this Dominio.Especie especie) => especie switch
    {
        Dominio.Especie.Bovino => "Gado",
        Dominio.Especie.Caprino => "Cabras",
        Dominio.Especie.Ovino => "Ovelhas",
        _ => "Outros",
    };

    /// <summary>Peso de exemplo no campo de peso ("ex.: 380"): de um animal adulto típico da espécie.</summary>
    public static string ExemploPeso(this Dominio.Especie especie) => especie switch
    {
        Dominio.Especie.Caprino => "35",
        Dominio.Especie.Ovino => "40",
        _ => "380",
    };

    public static bool TentarLer(string? texto, out CategoriaLote categoria)
    {
        categoria = default;
        return !string.IsNullOrWhiteSpace(texto) && Enum.GetNames<CategoriaLote>().Any(n => n.Equals(texto.Trim(), StringComparison.OrdinalIgnoreCase))
            && Enum.TryParse(texto.Trim(), ignoreCase: true, out categoria);
    }
}

public enum TipoSuplemento { SalMineral, Proteinado, ProteicoEnergetico, Racao, Silagem, Palma, Feno, Capineira, Outro }

/// <summary>Uma pesagem do lote: peso médio dos animais pesados naquele dia.</summary>
public sealed record Pesagem(DateOnly Data, decimal PesoMedioKg, int QtdAnimais, long Id = 0);

/// <summary>
/// O que o lote come, em uso de <see cref="Desde"/> até <see cref="Ate"/> (nulo = em uso).
/// <see cref="PrecoKg"/> nulo: o produtor não informou o preço.
/// </summary>
/// <param name="KgDiaDoLote">Quanto o lote todo come por dia, quando foi informado assim (nulo: por animal).</param>
/// <param name="KgSaco">O peso do saco, quando foi informado em sacos ("1 saco de 30 kg por dia").</param>
/// <param name="TemUreia">"Tem ureia na mistura?" (só nos tipos de <see cref="RotulosSuplemento.PodeTerUreia"/>): verdadeiro, falso ou
/// nulo ("não sei", não respondeu ou tipo sem a pergunta).</param>
public sealed record Suplemento(long Id, TipoSuplemento Tipo, string? Nome, decimal KgDiaPorAnimal, decimal? PrecoKg, DateOnly Desde, DateOnly? Ate,
    long? ProtocoloId = null, decimal? KgDiaDoLote = null, decimal? KgSaco = null, bool? TemUreia = null)
{
    public bool EmUso => Ate is null;

    /// <summary>
    /// O lote come ureia com isto: o produtor respondeu que a mistura tem ureia, ou o nome diz ("Ureia pecuária",
    /// "Sal ureado"). "Não sei" e sem resposta não contam: o aviso direto é só para quem informou.
    /// </summary>
    public bool ComUreia => TemUreia == true || Insumos.EUreia(Nome);

    public bool PeloLote => KgDiaDoLote is not null;

    /// <summary>O nome que o produtor deu ("Boi Forte"), ou o tipo ("proteinado") quando não deu nome.</summary>
    public string NomeNaTela => string.IsNullOrWhiteSpace(Nome) ? Tipo.Nome().ToLowerInvariant() : Nome.Trim();
}

public static class RotulosSuplemento
{
    /// <summary>
    /// Os tipos em que a ureia pode vir misturada (sal ureado, proteinado da seca, ração feita na fazenda): neles a tela pergunta
    /// "Tem ureia na mistura?". Silagem, palma, feno e capineira não têm; no "Outro", o nome diz.
    /// </summary>
    public static bool PodeTerUreia(this TipoSuplemento tipo) =>
        tipo is TipoSuplemento.SalMineral or TipoSuplemento.Proteinado or TipoSuplemento.ProteicoEnergetico or TipoSuplemento.Racao;

    public static string Nome(this TipoSuplemento tipo) => tipo switch
    {
        TipoSuplemento.SalMineral => "Sal mineral",
        TipoSuplemento.Proteinado => "Proteinado",
        TipoSuplemento.ProteicoEnergetico => "Proteico-energético",
        TipoSuplemento.Racao => "Ração",
        TipoSuplemento.Silagem => "Silagem",
        TipoSuplemento.Palma => "Palma",
        TipoSuplemento.Feno => "Feno",
        TipoSuplemento.Capineira => "Capineira",
        _ => "Outro",
    };

    public static bool TentarLer(string? texto, out TipoSuplemento tipo)
    {
        tipo = default;
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var limpo = texto.Trim().Replace("_", "", StringComparison.Ordinal);
        return Enum.GetNames<TipoSuplemento>().Any(n => n.Equals(limpo, StringComparison.OrdinalIgnoreCase))
            && Enum.TryParse(limpo, ignoreCase: true, out tipo);
    }
}

public static class RotulosEncerramento
{
    public static string Nome(this MotivoEncerramento motivo) => motivo switch
    {
        MotivoEncerramento.Vendido => "Vendido",
        MotivoEncerramento.Abatido => "Abatido",
        MotivoEncerramento.Morreram => "Os animais morreram",
        MotivoEncerramento.Transferido => "Foi para outra fazenda",
        _ => "Cadastrado por engano",
    };
}
