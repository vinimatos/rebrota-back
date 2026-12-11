namespace Rebrota.Core.Dominio;

/// <summary>O que é a obra planejada. Gravado em minúsculas com sublinhado (<c>.Banco()</c>).</summary>
/// <remarks>A limpeza de represa (tirar a lama com trator) é obra também: planejamento, orçamento e gasto.</remarks>
public enum TipoMelhoria { Curral, Balanca, Tronco, Embarcadouro, Cerca, Bebedouro, Cocho, Galpao, Aguada, LimpezaRepresa, Outro }

/// <summary>Em que pé está a obra: só a ideia, já orçada, em obra ou pronta.</summary>
public enum SituacaoMelhoria { Ideia, Orcado, EmObra, Pronto }

/// <summary>De que camada é a peça do desenho: como está hoje ou a melhoria (o plano).</summary>
public enum CamadaPeca { Hoje, Plano }

/// <summary>Como a peça se desenha: um ponto com medidas e giro, uma linha ou uma área.</summary>
public enum FormaPeca { Ponto, Linha, Area }

/// <summary>
/// As peças que se põem no mapa. Balança, tronco, brete, embarcadouro, cocho, bebedouro e porteira são um ponto com
/// largura, comprimento e giro; cerca é uma linha; curral, galpão e área são um polígono.
/// </summary>
public enum ModeloPeca { Balanca, Tronco, Brete, Embarcadouro, Cocho, Bebedouro, Porteira, Cerca, Curral, Galpao, Area }

/// <summary>A obra planejada, como aparece na lista e no alto da ficha.</summary>
/// <param name="Previsao">O mês em que pretende fazer (dia 1).</param>
/// <param name="EstruturaId">A estrutura da manutenção que a obra pronta virou.</param>
/// <param name="DesenhoEm">A versão do desenho que está valendo (a gravação de outra pessoa no meio é recusada).</param>
/// <param name="Orcado">A soma das linhas do orçamento.</param>
/// <param name="Gasto">A soma dos gastos lançados para a obra (que valem).</param>
/// <param name="RepresaId">Limpeza de represa: a represa que vai ser limpa.</param>
/// <param name="RepresaNome">O nome dela, para a ficha.</param>
/// <param name="RepresaM2">A área dela (o espelho cheio, como foi desenhada), calculada no banco.</param>
public sealed record Melhoria(long Id, string Nome, TipoMelhoria Tipo, SituacaoMelhoria Situacao, DateOnly? Previsao, string? Descricao,
    DateOnly? ProntaEm, long? EstruturaId, DateTimeOffset DesenhoEm, bool Arquivada, int Pecas, decimal Orcado, decimal Gasto,
    Guid? RepresaId = null, string? RepresaNome = null, decimal? RepresaM2 = null);

/// <summary>Uma peça do desenho, como está gravada, com os metros e a área calculados no banco.</summary>
/// <param name="GeoJson">A geometria (ponto, linha ou polígono) em GeoJSON, do PostGIS.</param>
/// <param name="Metros">Cerca: o comprimento; curral, galpão e área: o perímetro (a cerca em volta). Nulo no ponto.</param>
/// <param name="AreaM2">Curral, galpão e área: a área. Nula no ponto e na linha.</param>
public sealed record PecaMelhoria(long Id, CamadaPeca Camada, ModeloPeca Modelo, string GeoJson, string? Rotulo, decimal? LarguraM, decimal? ComprimentoM,
    decimal? Rotacao, decimal? AlturaM, decimal? Metros, decimal? AreaM2);

/// <summary>Uma peça vinda do editor, já conferida, para gravar.</summary>
/// <param name="GeoJson">A geometria em GeoJSON (o banco lê com ST_GeomFromGeoJSON).</param>
public sealed record PecaNova(CamadaPeca Camada, ModeloPeca Modelo, string GeoJson, string? Rotulo, decimal? LarguraM, decimal? ComprimentoM,
    decimal? Rotacao, decimal? AlturaM);

/// <summary>Uma linha do orçamento: "Tubo de ferro 4 pol · 12 barras × R$ 180,00".</summary>
public sealed record ItemOrcamento(long Id, string Descricao, decimal Quantidade, string? Unidade, decimal ValorUnitario, decimal Total);

/// <summary>Uma foto de referência da obra (como está hoje, o modelo do vizinho).</summary>
public sealed record FotoMelhoria(long Id, string? Legenda, DateTimeOffset CriadaEm);

/// <summary>As medidas que a peça ganha ao ser posta no mapa e a altura na vista 3D (o produtor muda depois).</summary>
public sealed record MedidasPadrao(decimal LarguraM, decimal ComprimentoM, decimal AlturaM);

public static class RotulosMelhoria
{
    public static string Nome(this TipoMelhoria tipo) => tipo switch
    {
        TipoMelhoria.Curral => "Curral",
        TipoMelhoria.Balanca => "Balança",
        TipoMelhoria.Tronco => "Tronco e brete",
        TipoMelhoria.Embarcadouro => "Embarcadouro",
        TipoMelhoria.Cerca => "Cerca",
        TipoMelhoria.Bebedouro => "Bebedouro",
        TipoMelhoria.Cocho => "Cocho",
        TipoMelhoria.Galpao => "Galpão",
        TipoMelhoria.Aguada => "Aguada",
        TipoMelhoria.LimpezaRepresa => "Limpeza de represa",
        _ => "Outra melhoria",
    };

    public static string Nome(this SituacaoMelhoria situacao) => situacao switch
    {
        SituacaoMelhoria.Ideia => "Ideia",
        SituacaoMelhoria.Orcado => "Orçado",
        SituacaoMelhoria.EmObra => "Em obra",
        _ => "Pronto",
    };

    public static string Nome(this CamadaPeca camada) => camada == CamadaPeca.Hoje ? "Como é hoje" : "A melhoria";

    public static string Nome(this ModeloPeca modelo) => modelo switch
    {
        ModeloPeca.Balanca => "Balança",
        ModeloPeca.Tronco => "Tronco",
        ModeloPeca.Brete => "Brete",
        ModeloPeca.Embarcadouro => "Embarcadouro",
        ModeloPeca.Cocho => "Cocho",
        ModeloPeca.Bebedouro => "Bebedouro",
        ModeloPeca.Porteira => "Porteira",
        ModeloPeca.Cerca => "Cerca",
        ModeloPeca.Curral => "Curral",
        ModeloPeca.Galpao => "Galpão",
        _ => "Área",
    };

    public static FormaPeca Forma(this ModeloPeca modelo) => modelo switch
    {
        ModeloPeca.Cerca => FormaPeca.Linha,
        ModeloPeca.Curral or ModeloPeca.Galpao or ModeloPeca.Area => FormaPeca.Area,
        _ => FormaPeca.Ponto,
    };

    /// <summary>
    /// As medidas de partida (largura × comprimento, em metros) e a altura na vista 3D. Balança de gado individual,
    /// tronco de contenção, brete (o corredor até o tronco), rampa do embarcadouro, cocho, bebedouro de alvenaria e
    /// porteira de 3 m. Cerca, curral e galpão: só a altura (a forma é desenhada).
    /// </summary>
    public static MedidasPadrao Padrao(this ModeloPeca modelo) => modelo switch
    {
        ModeloPeca.Balanca => new(1.0m, 2.6m, 1.6m),
        ModeloPeca.Tronco => new(0.8m, 2.4m, 1.8m),
        ModeloPeca.Brete => new(0.8m, 8m, 1.8m),
        ModeloPeca.Embarcadouro => new(1.0m, 6m, 1.6m),
        ModeloPeca.Cocho => new(0.6m, 5m, 0.6m),
        ModeloPeca.Bebedouro => new(1.0m, 2m, 0.7m),
        ModeloPeca.Porteira => new(0.15m, 3m, 1.6m),
        ModeloPeca.Cerca => new(0, 0, 1.5m),
        ModeloPeca.Curral => new(0, 0, 1.8m),
        ModeloPeca.Galpao => new(0, 0, 4.5m),
        _ => new(0, 0, 0.1m),
    };

    /// <summary>A peça com que a obra começa no editor ("Marcar o local"): o curral desenha o curral, a balança põe a balança.</summary>
    public static ModeloPeca PecaPrincipal(this TipoMelhoria tipo) => tipo switch
    {
        TipoMelhoria.Curral => ModeloPeca.Curral,
        TipoMelhoria.Balanca => ModeloPeca.Balanca,
        TipoMelhoria.Tronco => ModeloPeca.Tronco,
        TipoMelhoria.Embarcadouro => ModeloPeca.Embarcadouro,
        TipoMelhoria.Cerca => ModeloPeca.Cerca,
        TipoMelhoria.Bebedouro => ModeloPeca.Bebedouro,
        TipoMelhoria.Cocho => ModeloPeca.Cocho,
        TipoMelhoria.Galpao => ModeloPeca.Galpao,
        _ => ModeloPeca.Area,
    };

    /// <summary>
    /// Se a obra pronta vira uma estrutura da manutenção. A limpeza de represa não: a represa já está cadastrada na
    /// água, e a limpeza é um serviço feito nela.
    /// </summary>
    public static bool VaiParaManutencao(this TipoMelhoria tipo) => tipo != TipoMelhoria.LimpezaRepresa;

    /// <summary>O tipo da estrutura da manutenção que a obra pronta vira (a aguada e a outra viram "Outra").</summary>
    public static TipoEstrutura Estrutura(this TipoMelhoria tipo) => tipo switch
    {
        TipoMelhoria.Curral => TipoEstrutura.Curral,
        TipoMelhoria.Balanca => TipoEstrutura.Balanca,
        TipoMelhoria.Tronco => TipoEstrutura.Tronco,
        TipoMelhoria.Embarcadouro => TipoEstrutura.Embarcadouro,
        TipoMelhoria.Cerca => TipoEstrutura.Cerca,
        TipoMelhoria.Bebedouro => TipoEstrutura.Bebedouro,
        TipoMelhoria.Cocho => TipoEstrutura.Cocho,
        TipoMelhoria.Galpao => TipoEstrutura.Galpao,
        _ => TipoEstrutura.Outro,
    };
}
