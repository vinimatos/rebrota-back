using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma etapa do calendário: o título, quando, o texto, como a fazenda está, se é agora, os itens, as fontes e a tela que a acompanha.</summary>
public sealed record EtapaDoCalendarioDto(EtapaCalendario Etapa, string Titulo, string Quando, string Texto, string? Situacao, bool Agora,
    IReadOnlyList<string> Itens, IReadOnlyList<string> Fontes, string Link);

/// <summary>O calendário da seca: de onde vieram as datas, as etapas e se a fazenda marcou água salobra (a erva-sal aparece).</summary>
public sealed record CalendarioDto(DateOnly Hoje, string Origem, IReadOnlyList<EtapaDoCalendarioDto> Etapas, bool AguaSalobra);

/// <summary>A chuva de cada mês do ano escolhido, para o gráfico: "Jan".."Dez", mm, garoa, parcial, a média e o link de cada mês (nulo: ainda não chegou).</summary>
public sealed record GraficoChuvaDto(int Ano, IReadOnlyList<string> Meses, IReadOnlyList<double?> Mm, IReadOnlyList<double?> Garoa,
    IReadOnlyList<bool> Parcial, IReadOnlyList<double?> Media, int? Selecionado, IReadOnlyList<string?> Links);

/// <summary>A chuva de um ano, para comparar.</summary>
public sealed record ChuvaDoAnoDto(int Ano, IndicadoresDeChuva Numeros);

/// <summary>A média da chuva que molhou nos anos fechados com todos os dias medidos.</summary>
public sealed record MediaAnualDto(double Mm, int Anos);

/// <summary>Um ano com chuva, com o link.</summary>
public sealed record AnoDoHistoricoDto(int Ano, string Link);

/// <summary>
/// O histórico do clima: os anos com chuva, o ano e o mês escolhidos ("novembro de 2026"), se o período está correndo, os
/// números do período, as notas do clima da região, o gráfico, o ano a ano, a média anual, as chuvas fortes e o pasto
/// verdejando, e o resumo. Sem nenhum ano com chuva, <see cref="Ano"/> vem nulo.
/// </summary>
public sealed record HistoricoClimaDto(DateOnly Hoje, IReadOnlyList<AnoDoHistoricoDto> Anos, int? Ano, int? Mes, string Periodo, bool EmCurso,
    IndicadoresDeChuva? Numeros, IReadOnlyList<NotaClimaNaTela> Clima, GraficoChuvaDto? Grafico, IReadOnlyList<ChuvaDoAnoDto> AnoAAno, MediaAnualDto? MediaAnual,
    IReadOnlyList<EventoFazenda> Eventos, IReadOnlyList<string> Resumo, string LinkAtividades);

/// <summary>Uma opção do filtro: o valor do endereço e o texto.</summary>
public sealed record OpcaoDoFiltroDto(string Valor, string Texto);

/// <summary>Uma atividade com o tipo e a categoria em código (o do endereço) e em texto.</summary>
public sealed record AtividadeDto(EventoFazenda Evento, string? Tipo, string? TipoNome, string? Categoria, string? CategoriaNome);

/// <summary>
/// As atividades da fazenda: os períodos, as categorias e os tipos disponíveis para o filtro, o filtro aplicado e em
/// frase ("nos últimos 3 meses"), a página (40 por página), se a fazenda tem alguma atividade e o ganho de peso dos
/// períodos entre pesagens que passam pelo período.
/// </summary>
public sealed record AtividadesDto(IReadOnlyList<OpcaoDoFiltroDto> Periodos, IReadOnlyList<OpcaoDoFiltroDto> Categorias, IReadOnlyList<OpcaoDoFiltroDto> Tipos,
    string Periodo, string? Categoria, string? Tipo, bool ComFiltro, string TextoDoPeriodo, int Total, int Pagina, int TotalPaginas, bool TemAlguma,
    IReadOnlyList<AtividadeDto> Atividades, IReadOnlyList<GanhoNaLinha> Ganhos, DateOnly Hoje);

/// <summary>Uma notificação: de qual fazenda, o tipo, o dia, o título, o texto, se já foi vista e o ícone.</summary>
public sealed record NotificacaoDto(long Id, Guid FazendaId, string Fazenda, TipoNotificacao Tipo, DateOnly Data, string Titulo, string Texto, bool Lida,
    string Icone);

/// <summary>Um relatório do CAR que espera a resposta: o aviso em frase e a tela para responder.</summary>
public sealed record RelatorioCarAguardandoDto(long Id, string Aviso, DateTimeOffset EnviadoEm, string Link);

/// <summary>Um pedido de agente de crédito para ver os dados, esperando a resposta: o aviso em frase e a tela para responder.</summary>
public sealed record PedidoDadosAguardandoDto(long Id, string Aviso, DateTimeOffset PedidoEm, string Link);

/// <summary>
/// O sino: os relatórios do CAR e os pedidos de dados esperando a resposta (no alto), as notificações novas e as vistas
/// dos últimos 30 dias, se são de mais de uma fazenda e, para quem usa uma fazenda só, a fazenda do menu.
/// </summary>
public sealed record NotificacoesDto(DateOnly Hoje, IReadOnlyList<RelatorioCarAguardandoDto> RelatoriosCar, IReadOnlyList<PedidoDadosAguardandoDto> PedidosDados,
    IReadOnlyList<NotificacaoDto> Novas, IReadOnlyList<NotificacaoDto> Vistas, bool VariasFazendas, Guid? FazendaDoMenu);

/// <summary>
/// O número do sino: as notificações que a pessoa ainda não abriu mais o que espera a resposta dela (relatório do CAR,
/// pedido de dados), a mesma conta da lista (<see cref="NotificacoesDto"/>: novas, relatórios e pedidos). <c>Ultima</c>:
/// o id da notificação mais nova que ela vê, lida ou não (nulo: nenhuma); mudou, chegou notificação e vale trazer a lista.
/// </summary>
public sealed record SinoDto(int NaoLidas, long? Ultima);

/// <summary>A notificação aberta: a tela para onde ir (só caminho do próprio sistema; sem ele, a lista).</summary>
public sealed record NotificacaoAbertaDto(string Link);
