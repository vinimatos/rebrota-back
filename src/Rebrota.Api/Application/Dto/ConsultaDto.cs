using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Um ponto marcado que ainda não virou consulta: "Marcado 3 de dezembro, às 10:42 · precisão de 8 m" e a situação.</summary>
public sealed record PontoNaListaDto(Guid Id, string Quando, SituacaoLocal Situacao, string NomeSituacao, string? Nota, string Link);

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
