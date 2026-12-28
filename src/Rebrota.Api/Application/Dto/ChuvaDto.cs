using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>A época das chuvas da fazenda, numa linha, e de onde ela saiu.</summary>
public sealed record EpocaDasChuvasDto(string Resumo, string Explicacao);

/// <summary>Um mês na régua da época das chuvas ("nov") e a posição dele (0 a 1).</summary>
public sealed record MesDaEpocaDto(string Mes, double Posicao);

/// <summary>
/// A tela Chuva e clima: os números (este mês, quando o mês tem dado; os últimos 30 dias; a última chuva), a chuva de 7,
/// 30 e 90 dias com a origem e a linha do bloco fechado, quando cada fonte foi atualizada, as frases do resumo, a
/// previsão dos próximos dias com as fontes, a evaporação e o trimestre, o começo do inverno (cartão, linha do tempo,
/// régua dos meses, resumo dos anos) e os lançamentos do pluviômetro dos últimos 90 dias. <see cref="SoLeitura"/>:
/// esconde lançar e apagar.
/// </summary>
public sealed record ChuvaDto(
    DateOnly Hoje,
    double Mes,
    bool MesTemDado,
    double Ultimos30,
    ChuvaDia? Ultima,
    IReadOnlyList<ChuvaAcumulada> Acumulados,
    string? ResumoAcumulado,
    string? Atualizacao,
    IReadOnlyList<string> Frases,
    IReadOnlyList<DiaDaPrevisao> ProximosDias,
    string? FontesDaPrevisao,
    string? NaoBatem,
    string? ComoEscolhe,
    string? Creditos,
    string? Evaporacao,
    FraseComFonteDto? Trimestre,
    CartaoInverno? Inverno,
    IReadOnlyList<InvernoNaLinha> LinhaDoTempo,
    IReadOnlyList<MesDaEpocaDto> MesesDaEpoca,
    string? ResumoDosAnos,
    string RotuloAtual,
    string RegraInverno,
    string ComoDecide,
    string LegendaPegou,
    string LegendaEsperando,
    IReadOnlyList<ChuvaDia> Lancamentos,
    bool SoLeitura,
    string LinkRelatorio,
    EpocaDasChuvasDto Epoca);

/// <summary>Um pasto num mês do relatório: como estava contra os anos anteriores, com o texto.</summary>
public sealed record PastoNoMesDto(PastoNoMes Pasto, string Nome);

/// <summary>Um mês do relatório: a chuva e a normal do mês, o nível com o texto e cada pasto.</summary>
public sealed record MesDoRelatorioDto(int Ano, int Mes, double? ChuvaMm, double? ChuvaNormalMm, NivelChuva Chuva, string ChuvaNome,
    IReadOnlyList<PastoNoMesDto> Pastos);

/// <summary>
/// O relatório de seca, pronto para imprimir: a fazenda (nome, município, tamanho), o período (12 meses completos), as
/// áreas, o mês a mês e o resumo.
/// </summary>
public sealed record RelatorioSecaDto(string Fazenda, string? Municipio, string? Uf, string Tamanho, DateOnly Hoje, int AnoInicio, int MesInicio,
    int AnoFim, int MesFim, IReadOnlyList<string> Areas, IReadOnlyList<MesDoRelatorioDto> Meses, IReadOnlyList<string> Resumo);
