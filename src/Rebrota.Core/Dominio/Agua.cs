namespace Rebrota.Core.Dominio;

/// <summary>
/// Premissas da conta da água das represas (seção "Represa" do appsettings). Todas são estimativas da
/// região, à vista na nota da tela; ajustar quando houver medição da própria fazenda.
/// </summary>
public sealed class ConfiguracaoRepresa
{
    /// <summary>
    /// Água que a represa perde por dia, em mm de lâmina, sem contar o gado: evaporação do espelho (sol e
    /// vento do sertão na seca) mais a infiltração no chão. A conta usa a faixa inteira: o mínimo para a data
    /// mais tarde e o máximo para a mais cedo.
    /// </summary>
    public double PerdaMinimaMmDia { get; init; } = 5;
    public double PerdaMaximaMmDia { get; init; } = 8;

    /// <summary>Água que uma unidade animal (450 kg) bebe por dia no calor.</summary>
    public double LitrosPorUaDia { get; init; } = 50;

    /// <summary>
    /// Água a mais por litro de leite do lote, além da água pelo peso. A vaca tira do corpo a água do leite e come mais
    /// para produzir: perto de 1,5 litro de água a mais por litro de leite (Murphy e outros, 1983). Com 50 litros por UA,
    /// uma vaca de 450 kg com 10 litros de leite fica perto de 65 litros por dia, a faixa que a Embrapa mediu em vacas de
    /// leite a pasto (Comunicado Técnico 115, 2024).
    /// </summary>
    public double LitrosPorLitroDeLeite { get; init; } = 1.5;

    /// <summary>Para o lote sem peso: litros por cabeça por dia.</summary>
    public double LitrosPorCabecaDia { get; init; } = 40;

    /// <summary>
    /// Sem a profundidade informada pelo produtor, a profundidade no meio quando cheia fica nesta faixa
    /// (pequenos açudes do sertão). A previsão sai como faixa larga até ele informar.
    /// </summary>
    public double ProfundidadeTipicaMinimaM { get; init; } = 1.5;
    public double ProfundidadeTipicaMaximaM { get; init; } = 3.5;

    /// <summary>
    /// Expoente do formato da bacia dos pequenos açudes do Nordeste (volume = K × profundidade^α, Molle,
    /// SUDENE, 1994). Liga o tamanho do espelho, que o satélite mede, ao volume de água.
    /// </summary>
    public double AlfaDaBacia { get; init; } = 2.7;

    /// <summary>Abaixo desta profundidade no meio, a água não serve mais para o gado (lama, atoleiro).</summary>
    public double ProfundidadeMinimaUtilM { get; init; } = 0.3;
}

/// <summary>Uma medição do espelho d'água numa foto do satélite.</summary>
public sealed record LeituraAgua(DateOnly Data, double AreaM2, double PctLimpa);

/// <summary>Um lote que bebe na represa (para a conta do consumo).</summary>
/// <param name="DataPeso">De quando é o <paramref name="PesoKg"/> (pesagem ou cadastro).</param>
/// <param name="GanhoKgDia">Ganho por dia das últimas pesagens (nulo: sem dado); com ganho, o lote bebe mais a cada dia.</param>
/// <param name="LeiteLitrosDia">Litros de leite que o lote dá por dia (lote de leite; 0 nos outros): o lote bebe mais.</param>
/// <param name="LitrosCabecaDia">Litros por cabeça por dia do lote no curral (o número do confinamento); nulo: a conta do pasto.</param>
/// <param name="Parte">A parte do que o lote bebe que sai desta água: 1 quando bebe numa só; com duas águas, metade em cada.</param>
public sealed record LoteBebendo(Guid Id, string Nome, int Quantidade, decimal? PesoKg, DateOnly? DataPeso = null, decimal? GanhoKgDia = null,
    decimal LeiteLitrosDia = 0, decimal? LitrosCabecaDia = null, decimal Parte = 1m);

/// <summary>Um lote ativo e as represas onde ele bebe (a principal e as outras), para o "quais lotes bebem aqui".</summary>
public sealed record LoteNaRepresa(LoteBebendo Lote, Guid? RepresaId, IReadOnlyList<Guid>? Outras = null)
{
    public bool BebeEm(Guid represa) => RepresaId == represa || (Outras?.Contains(represa) ?? false);
}

/// <summary>Um lote que passa a beber nesta fonte num dia (a fonte principal dele acaba nesse dia e esta é a reserva).</summary>
public sealed record LoteChegando(LoteBebendo Lote, DateOnly Desde);

public enum NivelAgua { Boa, Atencao, Acabando, Seca, SemDados }

/// <summary>Como o produtor viu a água da represa num dia: de 0 (vazia) a 100 (cheia), na escala da cisterna.</summary>
public sealed record NivelInformado(int Pct, DateOnly Data);

/// <summary>
/// O que o produtor diz de uma represa que o satélite não vê: cadastrada por ele (<paramref name="Informada"/>, sem foto
/// nenhuma) ou achada pelo satélite e coberta de plantas (<paramref name="Coberta"/>, a foto não vale para hoje). Nas duas,
/// a água de hoje vem do <paramref name="Nivel"/> informado; o tamanho de cheia, do satélite ou do <paramref name="CheiaM2"/>.
/// </summary>
public sealed record InformacaoDoProdutor(bool Informada, bool Coberta, double? CheiaM2, NivelInformado? Nivel);

/// <summary>O espelho de um mês, em % do tamanho de cheia, para a faixa de barrinhas do cartão.</summary>
public sealed record EspelhoDoMes(int Ano, int Mes, double Pct);

/// <summary>Como está a água de uma represa e até quando ela deve durar se não chover. Sem número técnico.</summary>
/// <param name="AteDe">Até quando a água dura sem chuva, data mais cedo (com o ganho de peso de agora).</param>
/// <param name="AteAte">Data mais tarde (sem ganho); nula com <paramref name="AteDe"/> também nula e nível bom: mais de um ano.</param>
public sealed record SituacaoRepresa(
    Guid AreaId, string Nome, NivelAgua Nivel, string FrasePrincipal, IReadOnlyList<string> Linhas, string? Fonte,
    DateOnly? DataFoto, double? ProfundidadeM, bool PedirProfundidade, int Animais, IReadOnlyList<EspelhoDoMes> Espelho,
    DateOnly? AteDe = null, DateOnly? AteAte = null, int AnimaisQueChegam = 0, InformacaoDoProdutor? Produtor = null, string? Pasto = null)
{
    /// <summary>A água de hoje veio do nível informado pelo produtor (represa cadastrada por ele ou coberta de plantas).</summary>
    public bool PeloProdutor => Produtor is { Informada: true } or { Coberta: true };
}

public static class RotulosAgua
{
    public static string Nome(this NivelAgua nivel) => nivel switch
    {
        NivelAgua.Boa => "Água para muitos meses",
        NivelAgua.Atencao => "Fique de olho na água",
        NivelAgua.Acabando => "Água acabando",
        NivelAgua.Seca => "Água não identificada",
        _ => "Sem foto recente",
    };

    /// <summary>O texto do selo: com o nível informado pelo produtor, "Sem água" e "Sem previsão" no lugar dos da foto.</summary>
    public static string Selo(this SituacaoRepresa represa) => represa.PeloProdutor
        ? represa.Nivel switch { NivelAgua.Seca => "Sem água", NivelAgua.SemDados => "Sem previsão", var n => n.Nome() }
        : represa.Nivel.Nome();
}

/// <summary>Represa que o produtor tirou da lista (nada se apaga): quando e quem tirou, para trazer de volta.</summary>
public sealed record RepresaTirada(Guid Id, string Nome, DateTimeOffset TiradaEm, string Quem);
