using System.Text.Json.Nodes;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Um relatório do CAR aceito, como aparece no item "Recibo do CAR": o título, quem mandou e o endereço.</summary>
public sealed record RelatorioCarNoDocumentoDto(long Id, string Titulo, string De, string Link, string Ver);

/// <summary>Uma parte dos dados da fazenda que o agente pode ver (a chave, o nome, a explicação) e se vem marcada.</summary>
public sealed record ParteDosDadosDto(string Chave, string Nome, string Texto, bool Marcada);

/// <summary>
/// Um agente de crédito autorizado na fazenda: quem, o celular, a situação e o andamento em palavras, o que vê, a última
/// abertura, se o dono pode tirar e o link do que ele abriu.
/// </summary>
public sealed record AutorizacaoNaFazendaDto(long Id, string Quem, string Celular, SituacaoAutorizacao Situacao, string Andamento, string Ve,
    string UltimaAbertura, bool PodeTirar, string LinkAberturas);

/// <summary>Um pedido de dados esperando a resposta do dono: o texto e o link do sino para responder.</summary>
public sealed record PedidoDeDadosDto(long Id, string Texto, string Link);

/// <summary>Os endereços das três partes da tela, com a escolha do produtor (perfil e objetivo) junto.</summary>
public sealed record LinksDoCreditoDto(string Linhas, string Documentos, string NoBanco);

/// <summary>
/// Crédito rural: o guia (documentos de todas as linhas, as linhas filtradas pelo perfil e pelo objetivo, os documentos a
/// mais), a lista "Já tenho" / "Não preciso" da fazenda, os relatórios do CAR aceitos (item "Recibo do CAR"), o conteúdo do
/// arquivo de frases (passos no banco, dicas, perfis, objetivos) e, na parte "No banco", quem vê os dados da fazenda: os
/// agentes autorizados, os pedidos esperando o dono e o formulário para deixar um agente ver (<see cref="EnvioDados"/>).
/// <see cref="PodeAutorizar"/>: só o dono (ou o suporte por ele) deixa ver e tira.
/// </summary>
public sealed record CreditoDto(GuiaCredito Guia, ListaDeDocumentos Lista, string Escolha, bool Filtrado, LinksDoCreditoDto Links,
    IReadOnlyList<RelatorioCarNoDocumentoDto> RelatoriosCar, FrasesCredito Textos, IReadOnlyList<AutorizacaoNaFazendaDto> Autorizacoes,
    IReadOnlyList<PedidoDeDadosDto> PedidosDados, IReadOnlyList<ParteDosDadosDto> Partes, Guid EnvioDados, bool PodeAutorizar, DateOnly Hoje,
    bool SoLeitura, string? EmNomeDe);

/// <summary>O relatório do CAR em linguagem de campo, o relatório de base, o mapa pronto para o Leaflet e quem mandou.</summary>
public sealed record RelatorioCarNaTelaDto(RelatorioCarNaFazenda Relatorio, RelatorioCar Base, JsonNode? Mapa, string EnviadoPor);

/// <summary>Um relatório do CAR aceito na fazenda; <see cref="PodeTirar"/>: só o dono (ou o suporte por ele) tira da fazenda.</summary>
public sealed record RelatorioCarDaFazendaDto(long Id, string Codigo, RelatorioCarNaTelaDto Tela, bool PodeTirar, string Voltar, bool SoLeitura,
    string? EmNomeDe);

/// <summary>Uma abertura dos dados pelo agente: "8 de novembro, às 14h05" e as partes mostradas.</summary>
public sealed record AberturaDosDadosDto(DateTimeOffset Quando, string Texto, string Partes);

/// <summary>
/// O que o agente de crédito abriu dos dados da fazenda: quem (a frase e o <see cref="Nome"/> sozinho, para o título), a
/// situação, de quando a quando, o que vê e cada abertura.
/// </summary>
public sealed record AberturasDosDadosDto(long Id, string Quem, string Nome, SituacaoAutorizacao Situacao, string Andamento, string Periodo, string Ve,
    IReadOnlyList<AberturaDosDadosDto> Aberturas, string Voltar, bool SoLeitura, string? EmNomeDe);

/// <summary>Uma fazenda do produtor para guardar o relatório ou liberar os dados: reconhecida pelo mesmo CAR ou pelo desenho (o texto).</summary>
public sealed record FazendaParaResponderDto(Guid Id, string Nome, bool Reconhecida, string Reconhecimento);

/// <summary>
/// Um relatório do CAR que mandaram ao produtor (pelo sino): o relatório, as fazendas dele para guardar e a sugerida (a
/// escolhida por quem mandou, a reconhecida ou a única). Só o destinatário abre, e só enquanto espera a resposta.
/// <see cref="EnviadoPorNome"/>: o nome de quem mandou, sozinho ("Aceitar pela fazenda o relatório de {nome}").
/// </summary>
public sealed record RelatorioCarParaResponderDto(long Id, string Codigo, RelatorioCarNaTelaDto Tela, IReadOnlyList<FazendaParaResponderDto> Fazendas,
    Guid? FazendaId, bool PelaFazenda, string EnviadoPorNome);

/// <summary>
/// Um pedido do agente de crédito para ver os dados (pelo sino): quem pede, as fazendas do produtor, a sugerida e as
/// partes (todas marcadas, menos os gastos). Vale por <see cref="DiasDeValidade"/> dias depois do aceite.
/// <see cref="PedidoEm"/>: o dia do pedido, no horário oficial ("pediu em 8 de dezembro").
/// </summary>
public sealed record PedidoDeDadosParaResponderDto(long Id, string Quem, string Celular, IReadOnlyList<FazendaParaResponderDto> Fazendas, Guid? FazendaId,
    bool PelaFazenda, IReadOnlyList<ParteDosDadosDto> Partes, int DiasDeValidade, DateOnly PedidoEm, DateOnly Hoje);
