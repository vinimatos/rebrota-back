using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dominio;

/// <summary>De onde vem a água do curral: uma represa da fazenda ou uma estrutura (cisterna, caixa d'água, poço, encanada).</summary>
public sealed record FonteDoCurral(Guid? RepresaId, long? EstruturaId, string Nome, TipoEstrutura? Tipo, int? CapacidadeLitros)
{
    /// <summary>Poço e água encanada não acabam (como na autonomia da fazenda).</summary>
    public bool NaoAcaba => Tipo is TipoEstrutura.Poco or TipoEstrutura.AguaEncanada;

    /// <summary>Cisterna e caixa d'água: guardam uma quantidade que dá para conferir com a reserva do curral.</summary>
    public bool Guarda => Tipo is TipoEstrutura.Cisterna or TipoEstrutura.CaixaDagua;

    /// <summary>"r:{guid}" ou "e:{id}": o valor da escolha no formulário.</summary>
    public string Valor => RepresaId is { } r ? $"r:{r}" : $"e:{EstruturaId}";
}

/// <summary>Um lote que está agora dentro do curral.</summary>
public sealed record LoteNoCurral(Guid LoteId, string Nome, int Quantidade, DateOnly Desde);

/// <summary>
/// O curral do confinamento. Área = comprimento × largura (calculada no banco); sombra = as duas medidas da sombra.
/// <see cref="Versao"/>: a última gravação (o formulário aberto antes de outra pessoa corrigir é recusado).
/// </summary>
public sealed record Curral(Guid Id, Guid FazendaId, string Nome, decimal ComprimentoM, decimal LarguraM, decimal AreaM2, decimal? CochoM,
    bool CochoDoisLados, decimal? SombraComprimentoM, decimal? SombraLarguraM, decimal? SombraM2, FonteDoCurral? Fonte, PontoNoMapa? Ponto,
    DateTimeOffset Versao, IReadOnlyList<LoteNoCurral> Lotes)
{
    /// <summary>As cabeças que estão no curral agora.</summary>
    public int Cabecas => Lotes.Sum(l => l.Quantidade);
}

/// <summary>O que o produtor digitou no cadastro do curral, já lido e conferido.</summary>
public sealed record CurralNovo(string Nome, decimal ComprimentoM, decimal LarguraM, decimal? CochoM, bool CochoDoisLados, decimal? SombraComprimentoM,
    decimal? SombraLarguraM, Guid? RepresaId, long? EstruturaId, PontoNoMapa? Ponto);

/// <summary>O que limita quantas cabeças cabem no curral.</summary>
public enum LimiteDoCurral { Area, Cocho, Sombra }

/// <summary>
/// Quantas cabeças cabem: o menor entre a área (<c>area_m2_por_cabeca</c>), o cocho (<c>cocho_cm_por_cabeca</c>, em
/// dobro dos dois lados) e a sombra (<c>sombra_m2_por_cabeca</c>), os que foram informados. <see cref="Maximo"/>: acima
/// disso o app não deixa pôr gado (<c>area_m2_minima_por_cabeca</c>).
/// </summary>
public sealed record CapacidadeDoCurral(int Cabecas, LimiteDoCurral Limite, int PelaArea, int? PeloCocho, int? PelaSombra, int Maximo);

/// <summary>Como fica o curral com tantas cabeças.</summary>
public enum LotacaoDoCurral { Vazio, Cabe, AcimaDoRecomendado, AcimaDoMaximo }

/// <summary>
/// A água do curral para tantas cabeças: o consumo do dia (<c>agua_litros_cabeca_dia</c>) e a reserva pedida
/// (<c>agua_dias_reserva</c>). <see cref="DiasGuardados"/>: para cisterna e caixa d'água com o tamanho informado.
/// </summary>
public sealed record AguaDoCurral(decimal LitrosPorDia, decimal ReservaLitros, decimal? DiasGuardados, bool ReservaCurta, bool SemFonte);

/// <summary>O resultado da exclusão: feita, curral com gado dentro (não sai) ou curral que não existe mais.</summary>
public enum ExclusaoDoCurral { Excluido, ComGado, NaoEncontrado }

/// <summary>
/// O curral pronto para a tela do produtor: as contas e as frases (sem sigla nem número técnico). <see cref="AvisoAgua"/>:
/// a frase da água pede atenção (sem fonte ou reserva curta).
/// </summary>
public sealed record CurralNaTela(Curral Curral, CapacidadeDoCurral Capacidade, LotacaoDoCurral Lotacao, AguaDoCurral Agua, Selo Selo,
    string SeloTexto, string Medidas, string Cabem, string Limite, string? Maximo, string Dentro, string? AvisoLotacao, string Cocho,
    bool SemCocho, string Sombra, bool SemSombra, string AguaDoDia, string? AguaReserva, string AguaFonte, bool AvisoAgua);
