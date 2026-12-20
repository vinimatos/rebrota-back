using Rebrota.Api.Application.Servicos;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>A chuva do cartão: este mês, os últimos 30 dias e a última (com a origem).</summary>
public sealed record ChuvaDoInicioDto(double Mes, double Ultimos30, ChuvaDia? Ultima, bool UltimaDoPluviometro, DateOnly? UltimoDado);

/// <summary>Uma frase com a fonte dela (a previsão do trimestre).</summary>
public sealed record FraseComFonteDto(string Frase, string Fonte);

/// <summary>As frases do cartão da autonomia: até quando a comida e a água dão, e qual acaba primeiro.</summary>
public sealed record AutonomiaDoCartaoDto(string Comida, string Agua, string? Primeiro);

/// <summary>
/// "Até quando aguenta sem chuva" no Início: os quadros da tela da seca (comida e água, com os dias, as datas e a nota de
/// cada um) e, entre eles, o do Pasto pela conta da lotação (<see cref="ServicoAutonomia.RespostaComPasto"/>), cada um com
/// o link da sua tela; uma linha curta embaixo (a troca combinada e a comida guardada; nula: nada a dizer) e o link da tela
/// da seca.
/// </summary>
public sealed record SemChuvaNoInicioDto(IReadOnlyList<LadoDaResposta> Lados, string? Rodape, string Link);

/// <summary>O alerta do CAR na fazenda, com o endereço do relatório e o texto do botão.</summary>
public sealed record AlertaCarDto(string Titulo, string Texto, string Link, string Ver);

/// <summary>Um ponto de "O que merece sua atenção?" com a tela que ele abre.</summary>
public sealed record PontoDeAtencaoDto(PontoDeAtencao Ponto, string Link);

/// <summary>Um pedido de ajuda agrupado, cada item com a tela onde se informa.</summary>
public sealed record GrupoDeAjudaDto(string Titulo, string PorQue, string OQueConferir, IReadOnlyList<PontoDeAtencaoDto> Itens);

/// <summary>Uma linha do painel com a tela que abre.</summary>
public sealed record IndicadorDto(string? Rotulo, string Valor, DestinoPainel Destino, string Link);

/// <summary>Um grupo do painel; as <see cref="AVista"/> primeiras linhas à vista, o resto em "Ver mais".</summary>
public sealed record GrupoNoPainelDto(GrupoPainel Grupo, string Titulo, int Atencao, string? SeloAtencao, IReadOnlyList<IndicadorDto> Indicadores, int AVista);

/// <summary>Um número grande do alto do Início com a tela que abre e, embaixo do valor, o que ele quer dizer (<c>detalhe</c>).</summary>
public sealed record NumeroNoPainelDto(NumeroPainel Numero, string Rotulo, string? Valor, bool Falta, string Acao, DestinoPainel Destino, string Link,
    string? Detalhe);

/// <summary>O financeiro do ano no alto do Início.</summary>
public sealed record FinanceiroNoPainelDto(string? Frase, string Acao, DestinoPainel Destino, string Link, IReadOnlyList<BarraDoMes> Barras);

/// <summary>O alto do Início: números grandes, a faixa de atenção e o financeiro (nulo para quem não vê dinheiro).</summary>
public sealed record VisaoGeralDto(IReadOnlyList<NumeroNoPainelDto> Numeros, AtencaoNoPainel Atencao, FinanceiroNoPainelDto? Financeiro);

/// <summary>Um passo inicial com o endereço do botão.</summary>
public sealed record PassoDto(PassoDaFazenda Passo, string Link);

/// <summary>Os primeiros passos enquanto falta algum essencial.</summary>
public sealed record PrimeirosPassosDto(GuiaPrimeirosPassos Guia, IReadOnlyList<PassoDto> Passos);

/// <summary>Uma represa no Início, com o texto do selo.</summary>
public sealed record RepresaDto(SituacaoRepresa Represa, string Selo);

/// <summary>
/// O Início da fazenda (a tela inicial do produtor): o alto (visão geral), o painel por grupo, o que merece atenção,
/// os pastos, a água, a chuva, o clima, a autonomia, o rebanho e o mercado. <see cref="SemChuva"/>: a comida e a água
/// sem chuva, no lugar do número "Comida para o gado" (nulo: sem gado ou sem conta). Campo nulo: a pessoa não vê (sem gado ou
/// sem dinheiro) ou não há dado; o texto do que falta já vem nas frases.
/// </summary>
public sealed record InicioDto(
    DateOnly Hoje,
    AcessoDto Acesso,
    bool VeGado,
    bool PodeSimular,
    VisaoGeralDto Visao,
    IReadOnlyList<GrupoNoPainelDto> Painel,
    IReadOnlyList<PontoDeAtencaoDto> Pontos,
    IReadOnlyList<GrupoDeAjudaDto> Ajudas,
    PrimeirosPassosDto? PrimeirosPassos,
    Notificacao? FotoNova,
    Notificacao? DoisSatelites,
    AlertaCarDto? AlertaCar,
    IReadOnlyList<SituacaoArea> Areas,
    ResumoFazenda? Resumo,
    int AreasEmAtencao,
    string? ComoPodeFicar,
    IReadOnlyList<RepresaDto> Represas,
    ChuvaDoInicioDto? Chuva,
    FraseComFonteDto? Trimestre,
    IReadOnlyList<NotaClimaNaTela> Clima,
    AutonomiaDoCartaoDto? Autonomia,
    string? ChanceDeFaltar,
    TesteDeSeca? SecaDeUmAno,
    CartaoComidaParaASeca? ComidaParaASeca,
    bool SemRebanho,
    LotacaoDaArea? Rebanho,
    bool TemLeite,
    decimal? LeiteDia,
    GadoQueDa? Ganhos,
    PrecoDoBoi? PrecoMercado,
    string? CenarioMercado,
    SemChuvaNoInicioDto? SemChuva = null);
