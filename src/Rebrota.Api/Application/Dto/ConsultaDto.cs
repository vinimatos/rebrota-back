using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Um ponto marcado que ainda não virou consulta: "Marcado 3 de dezembro, às 10:42 · precisão de 8 m", a situação e as
/// coordenadas prontas ("-11,23456, -40,56789").
/// </summary>
public sealed record PontoNaListaDto(Guid Id, string Quando, SituacaoLocal Situacao, string NomeSituacao, string? Nota, string Link, string Coordenadas);

/// <summary>Uma resposta de produtor (últimos 7 dias): "Aceitou o relatório do CAR de Camamu" e "(75) 99999-1234 · ontem, às 10:42".</summary>
public sealed record RespostaNaListaDto(string Texto, string De, bool Aceito, string Link);

/// <summary>Um filtro de "Minhas consultas": a chave do endereço (<c>?filtro=</c>), o nome e se é o escolhido.</summary>
public sealed record FiltroDaConsultaDto(string Chave, string Nome, bool Ativo);

/// <summary>
/// Uma linha de "Minhas consultas": "Jacobina/BA · 26,30 ha (21,0 tarefas)", o número, quando, a marca à esquerda
/// (<c>alerta</c> vermelho, <c>atencao</c>, <c>faltou</c> ou <c>ok</c>) e os selos (<c>codigo</c> diz a cor; o texto diz a mesma coisa).
/// </summary>
public sealed record ConsultaNaListaDto(Guid Id, string Titulo, string Codigo, string Quando, string Marca, IReadOnlyList<SeloDto> Selos, string Link);

/// <summary>
/// A consulta por CAR (técnico, agente de crédito, administrador e suporte): os textos da tela (com os da localização,
/// das anotações, da busca e dos dados da fazenda), o que o relatório traz,
/// os pontos marcados à espera, as respostas dos produtores, a busca de "Minhas consultas" (com o total e "mostrando 50
/// de 80" quando passa do limite) e as consultas. <see cref="AgenteDeCredito"/> mostra o atalho para as fazendas que autorizaram.
/// </summary>
public sealed record ConsultasDto(FrasesConsultaCar Textos, IReadOnlyList<string> PartesDoRelatorio, bool AgenteDeCredito,
    bool Admin, IReadOnlyList<PontoNaListaDto> Pontos, IReadOnlyList<RespostaNaListaDto> Respostas, string? Busca, IReadOnlyList<FiltroDaConsultaDto> Filtros,
    int Total, string? Mostrando, IReadOnlyList<ConsultaNaListaDto> Consultas);

/// <summary>Um CAR achado em volta do ponto: "Jacobina · 26,30 ha (21,0 tarefas) · a 40 m" e a situação, quando não é o ativo.</summary>
public sealed record CarParaEscolherDto(string Codigo, string Linha, string? Situacao, bool Dentro);

/// <summary>
/// Um ponto da consulta pela localização: quando foi marcado, a situação (esperando a busca, escolher, nenhum CAR ou já
/// consultado, com o link da consulta), as coordenadas, o link para o mapa do celular, o motivo da espera, os CARs para
/// escolher e a frase do "nenhum". <see cref="PodeAgir"/>: só quem marcou busca e escolhe (o administrador só vê).
/// </summary>
public sealed record PontoDaConsultaDto(Guid Id, string Quando, SituacaoLocal Situacao, string NomeSituacao, string? Nota, double Lat, double Lon,
    string Coordenadas, string LinkMapa, string? Motivo, IReadOnlyList<CarParaEscolherDto> Escolher, string? Nenhum, string? Consulta, bool PodeAgir);

/// <summary>
/// Um ponto marcado no local que virou (ou reaproveitou) esta consulta: "3 de dezembro, às 10:42 · dentro do imóvel ·
/// precisão de 8 m" e as coordenadas prontas.
/// </summary>
public sealed record LocalDaVisitaDto(string Linha, string? ChegouDepois, string? Nota, string Coordenadas);

/// <summary>Uma anotação da visita (não se altera nem se apaga): quando, o texto e a foto pelo link da API.</summary>
public sealed record NotaDaVisitaDto(long Id, string Quando, string? Texto, string? Foto);

/// <summary>
/// Um envio do relatório ao produtor: para quem ("Pelo celular (75) 99999-1234", "Pela fazenda Boa Vista"), o selo
/// (<c>codigo</c>: aguardando, aceito, recusado, retirado), "Esperando a resposta desde 3 de dezembro" e se ainda dá para retirar.
/// </summary>
public sealed record EnvioDoRelatorioDto(long Id, string Para, SeloDto Selo, string Andamento, bool PodeRetirar);

/// <summary>Uma fazenda em que quem consultou está na equipe, para enviar por ela: "já tem este CAR" ou "o desenho cruza o deste CAR".</summary>
public sealed record FazendaDaEquipeDto(Guid Id, string Nome, string? DonoNome, string? Reconhecida);

/// <summary>Um pedido para ver os dados que saiu desta consulta: a fazenda (ou o celular), a situação e o andamento com a data.</summary>
public sealed record PedidoDosDadosDto(long Id, string Para, SituacaoAutorizacao Situacao, string Andamento);

/// <summary>
/// O relatório de uma consulta por CAR (porta do <c>Consulta/Relatorio</c>): o relatório montado (o titular de pessoa
/// física da mineração vem oculto; os desenhos ficam só nos mapas), o mapa com os rótulos do profissional e os das seções
/// (o que o CAR declara, uso do solo, declividade), onde fica cada auto e foco (<see cref="Lugares"/>, pelo
/// <c>idExterno</c>), os pontos marcados no local, as anotações, e, para quem consultou, os envios ao produtor, as fazendas
/// da equipe e (agente de crédito) os pedidos para ver os dados.
/// </summary>
public sealed record RelatorioDaConsultaDto(RelatorioCar Relatorio, System.Text.Json.Nodes.JsonNode? Mapa, System.Text.Json.Nodes.JsonNode? MapaCar,
    System.Text.Json.Nodes.JsonNode? MapaCobertura, System.Text.Json.Nodes.JsonNode? MapaDeclividade, IReadOnlyDictionary<string, string> Lugares,
    IReadOnlyList<LocalDaVisitaDto> Locais, IReadOnlyList<NotaDaVisitaDto> Notas, bool PodeEnviar, IReadOnlyList<EnvioDoRelatorioDto> Envios,
    IReadOnlyList<FazendaDaEquipeDto> FazendasDaEquipe, bool PodePedirDados, IReadOnlyList<PedidoDosDadosDto> PedidosDados, string Voltar);

/// <summary>
/// Uma autorização (ou pedido) do agente de crédito: a fazenda, o município e o produtor, o andamento com a data, as
/// partes, de onde veio, o aviso quando faltam 15 dias, o retrato (só valendo) e o que dá para fazer.
/// </summary>
public sealed record AutorizacaoDoAgenteDto(long Id, string? Fazenda, string? Municipio, string Produtor, SituacaoAutorizacao Situacao, string Andamento,
    string Partes, string? Origem, string? AvisoDePrazo, string? Retrato, bool PodeDesistir, bool PodePedirDeNovo);

/// <summary>"Fazendas que autorizaram": as que valem (pelo prazo) e, embaixo, os pedidos esperando, recusados e encerrados.</summary>
public sealed record FazendasQueAutorizaramDto(FrasesDadosDaFazenda Textos, IReadOnlyList<AutorizacaoDoAgenteDto> Valendo, IReadOnlyList<AutorizacaoDoAgenteDto> Outros);

/// <summary>Uma parte do retrato que o produtor autorizou: a chave (<c>identificacao</c>, <c>chuva</c>...) e o nome.</summary>
public sealed record ParteDoRetratoDto(ParteRetrato Parte, string Nome);

/// <summary>Quantas cabeças de cada tipo.</summary>
public sealed record CabecasPorTipoDto(string Tipo, int Cabecas);

/// <summary>O rebanho no retrato: cabeças (corte e leite), por tipo, as pesagens dos últimos 6 meses e as vendas dos últimos 12.</summary>
public sealed record RebanhoDoRetratoDto(int Cabecas, int Corte, int Leite, IReadOnlyList<CabecasPorTipoDto> PorTipo, IReadOnlyList<LinhaDoRetrato> Pesagens,
    IReadOnlyList<LinhaDoRetrato> Vendas, string? TotalVendas);

/// <summary>A chuva e o pasto mês a mês nos últimos 12 meses completos (o relatório de seca), com o resumo em frases.</summary>
public sealed record ChuvaDoRetratoDto(int AnoInicio, int MesInicio, int AnoFim, int MesFim, IReadOnlyList<string> Areas, IReadOnlyList<MesDoRelatorioDto> Meses,
    IReadOnlyList<string> Resumo);

/// <summary>
/// O retrato da fazenda para o agente de crédito (porta do <c>Consulta/Fazenda</c>): só as partes que o produtor
/// autorizou, ao vivo enquanto a autorização vale, só para leitura. As partes não autorizadas vêm nulas.
/// <see cref="PeloAdministrador"/>: aberto pelo administrador, não grava leitura em nome do agente.
/// </summary>
public sealed record RetratoDaFazendaDto(string Autorizado, string AoVivo, bool PeloAdministrador, FazendaDoRetrato Fazenda, IReadOnlyList<ParteDoRetratoDto> Partes,
    IdentificacaoNoRetrato? Identificacao, ChuvaDoRetratoDto? Chuva, RebanhoDoRetratoDto? Rebanho, IReadOnlyList<PastoNoRetrato>? Pasto,
    DinheiroNoRetrato? Dinheiro, FrasesDadosDaFazenda Textos, string Voltar, DateOnly Hoje);
