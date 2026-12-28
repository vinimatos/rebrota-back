using System.Text.Json.Nodes;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>"Como pode ficar": a previsão do modelo que passou no teste (vazia sem modelo aprovado).</summary>
public sealed record ComoPodeFicarDto(string Titulo, string Condicao, IReadOnlyList<PrevisaoNaTela> Linhas);

/// <summary>Um ponto do gráfico da hora de mudar (viewBox 326 × 200).</summary>
public sealed record PontoXYDto(double X, double Y);

/// <summary>Um traço do gráfico da hora de mudar (o caminho mais rápido ou o mais lento).</summary>
public sealed record SegmentoXYDto(double X1, double Y1, double X2, double Y2);

/// <summary>Uma marca do eixo do tempo ("1 nov"; em destaque, a faixa de datas).</summary>
public sealed record MarcaDoEixoDto(double X, string Texto, bool Destaque);

/// <summary>
/// O desenho do gráfico "Quando mudar o lote", já nas coordenadas do SVG (viewBox 326 × 200): a comida nas fotos desde
/// que o lote entrou, a faixa em que o gado costuma sair e o caminho provável até ela. Sem números no eixo.
/// </summary>
public sealed record GraficoHoraDeMudarDto(string Linha, IReadOnlyList<PontoXYDto> Pontos, double FaixaY, double FaixaAltura, double HojeX,
    SegmentoXYDto? Rapido, SegmentoXYDto? Lento, IReadOnlyList<MarcaDoEixoDto> Marcas);

/// <summary>"Quando mudar o lote" (pasto e piquete com gado): a conta, a faixa por extenso, os lotes no pasto e o gráfico.</summary>
public sealed record HoraDeMudarDto(HoraDeMudar Hora, string Faixa, IReadOnlyList<LoteNoPasto> Lotes, bool TemSaidasContadas,
    GraficoHoraDeMudarDto? Grafico);

/// <summary>
/// "Altura do capim" (pasto e piquete): o lembrete, as últimas medidas, os últimos cortes de 1 m², as frases do capim
/// medido e o capim seco pelo corte (com <c>podeUsar</c> para "Usar como medida do pasto").
/// </summary>
public sealed record CapimDto(LembreteCapim? Lembrete, IReadOnlyList<MedidaCapim> Medidas, IReadOnlyList<CorteCapim> Cortes,
    IReadOnlyList<string> Medido, QuadroCapimSeco? Seco);

/// <summary>Uma barra do gráfico "este mês em cada ano".</summary>
public sealed record BarraDoAnoDto(int Ano, double Valor, bool Atual, string Lado);

/// <summary>Um ponto da linha deste ano (dia do ano).</summary>
public sealed record PontoDoAnoDto(int X, double? Y);

/// <summary>Um ponto da faixa do ano normal (dia do ano).</summary>
public sealed record FaixaDoAnoDto(int X, double P25, double P75);

/// <summary>A faixa normal do mês, no gráfico das barras.</summary>
public sealed record NormalDoMesDto(double P25, double P75);

/// <summary>
/// Os dois gráficos do detalhe (o mesmo JSON que o protótipo dava ao Chart.js): este ano contra o normal e o mês em
/// cada ano. Sem eixo com número na tela do produtor.
/// </summary>
public sealed record GraficosDaAreaDto(int Ano, IReadOnlyList<string> Meses, IReadOnlyList<int> InicioMes, IReadOnlyList<PontoDoAnoDto> Linha,
    IReadOnlyList<FaixaDoAnoDto> Faixa, IReadOnlyList<BarraDoAnoDto>? Barras, NormalDoMesDto? NormalMes, IReadOnlyList<int> AnosSemFoto,
    string? NomeMes, bool TemLinha);

/// <summary>Um retorno de campo da área ("Isso bate?"), com o comentário e o link da foto.</summary>
public sealed record RetornoDeCampoDto(long Id, DateOnly Data, string Resposta, string UsuarioNome, string? Comentario, string? Foto);

/// <summary>
/// O detalhe de uma área: a situação com todas as frases, a régua dos anos, os gráficos, o mapa, os retornos de campo
/// e, para quem vê o gado, as frases do gado, "Quando mudar o lote", "Altura do capim", "Pasto vedado" e a terra do pasto.
/// </summary>
public sealed record AreaDetalheDto(
    Guid AreaId,
    int? Numero,
    string Nome,
    string Tipo,
    decimal Tarefas,
    bool ReservaLegal,
    DateOnly Hoje,
    SeloDto Selo,
    string FrasePrincipal,
    IReadOnlyList<string> Frases,
    string? OQueSignifica,
    string? Acao,
    string? FraseFoto,
    DateOnly? DataUltimaFoto,
    ReguaDosAnos? Regua,
    PrevisaoDaAreaDto? OQuePodeVir,
    ComoPodeFicarDto ComoPodeFicar,
    AntesDaDivisaoDto? Antes,
    bool VeGado,
    bool SoLeitura,
    string? EmNomeDe,
    IReadOnlyList<string> Gado,
    HoraDeMudarDto? HoraDeMudar,
    CapimDto? Capim,
    CartaoVedacao? Vedacao,
    SoloDoPastoDto? Solo,
    GraficosDaAreaDto Graficos,
    JsonObject Mapa,
    IReadOnlyList<RetornoDeCampoDto> Retornos);

/// <summary>Uma saída contada: mês (1 a 12), ano e parte do mês (comeco, meio, fim), ou "não lembro desta".</summary>
public sealed record SaidaContadaDto(int? Mes, int? Ano, ParteDoMes? Parte, bool NaoLembro);

/// <summary>"Quando você tirou o gado deste pasto?": as últimas três vezes, já preenchidas com o que foi contado.</summary>
public sealed record SaidasDto(string AreaNome, DateOnly Hoje, IReadOnlyList<SaidaContadaDto> Respostas, string? EmNomeDe);
