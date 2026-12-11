using System.Text.Json.Nodes;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma ficha da Água: a situação, o texto do selo, o mesmo mês do ano anterior, se a marca ficou no meio do
/// pasto (pede para marcar) e a limpeza planejada ou feita (abre a obra).</summary>
public sealed record RepresaNaAguaDto(SituacaoRepresa Represa, string Selo, string? Comparacao, bool NoMeioDoPasto, Melhoria? Limpeza);

/// <summary>A tela Água: as represas (a que pede mais atenção primeiro), os lotes que bebem nelas, as tiradas da lista.</summary>
public sealed record AguaDto(DateOnly Hoje, AcessoDto Acesso, bool VeGado, int PedemAtencao, IReadOnlyList<RepresaNaAguaDto> Represas,
    IReadOnlyList<LoteNaRepresa> Lotes, IReadOnlyList<RepresaTirada> Tiradas, bool AguaSalobra);

/// <summary>Um pasto onde a represa nova pode ficar.</summary>
public sealed record PastoDaRepresaDto(Guid Id, string Nome, int? Numero);

/// <summary>O formulário de represa nova: os pastos, o mapa de marcar o ponto e o código do envio (sem sinal).</summary>
public sealed record NovaRepresaDto(IReadOnlyList<PastoDaRepresaDto> Pastos, JsonObject Mapa, Guid Envio, string? EmNomeDe);

/// <summary>"Marcar no mapa" da represa cadastrada pelo produtor: o nome, a marca de hoje e o mapa.</summary>
public sealed record MarcarRepresaDto(Guid Represa, string Nome, PontoNoMapa Ponto, JsonObject Mapa, string? EmNomeDe);

/// <summary>Uma fonte de água para a análise: "r:{área}" para represa, "e:{estrutura}" para a fonte da manutenção.</summary>
public sealed record FonteDeAguaDto(string Valor, string Nome);

/// <summary>Qualidade da água: as análises guardadas e as fontes que podem ter análise.</summary>
public sealed record QualidadeAguaDto(DateOnly Hoje, bool SoLeitura, IReadOnlyList<AnaliseAgua> Analises, IReadOnlyList<FonteDeAguaDto> Fontes, Guid Envio);

/// <summary>Uma área no "Mapa para enviar": nome, tamanho em tarefas, tipo e onde vai o rótulo.</summary>
public sealed record AreaNoMapaParaEnviarDto(Guid Id, string Nome, string Tamanho, string Tipo, string TipoNome, JsonNode? Geometria,
    RotuloNoMapaDto? Rotulo);

public sealed record RotuloNoMapaDto(double Lon, double Lat, double Raio);

/// <summary>"Mapa para enviar": a fazenda como está dividida hoje, para a imagem e o PDF montados no aparelho.</summary>
public sealed record MapaParaEnviarDto(string Fazenda, string Subtitulo, string Data, JsonNode? Contorno, IReadOnlyList<AreaNoMapaParaEnviarDto> Areas,
    string NomeDoArquivo);
