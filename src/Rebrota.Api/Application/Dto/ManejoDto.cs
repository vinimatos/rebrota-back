using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma semana do protocolo com a faixa em texto ("0,3% a 0,5%").</summary>
public sealed record SemanaDoProtocoloDto(int Semana, decimal PctMin, decimal PctMax, string Faixa);

/// <summary>Um protocolo da fazenda: a fase com o texto, as semanas, os lotes que seguem hoje e o link da tela dele.</summary>
public sealed record ProtocoloNaListaDto(long Id, string Nome, FaseProtocolo Fase, string FaseNome, IReadOnlyList<SemanaDoProtocoloDto> Semanas,
    IReadOnlyList<string> LotesHoje, string Link);

/// <summary>Um modelo do catálogo (ou orientação, sem semanas), com para quem serve em texto ("Gado de corte · Recria").</summary>
public sealed record ModeloDoCatalogoDto(long Id, string Nome, string ParaQuem, IReadOnlyList<SemanaDoProtocoloDto> Semanas, string ComoDar, string? Cuidados,
    string? AvisoRegiao, string Fonte, string? FonteLink, bool AValidar, string? Nota);

/// <summary>
/// Manejo e protocolos: os protocolos (com os lotes de hoje), os modelos que a fazenda ainda não tem e as orientações (do
/// que o dono cria; <see cref="CriaPeloRebanho"/>: veio dos lotes), o que ele cria em texto e as últimas 30 correções.
/// </summary>
public sealed record ProtocolosDto(bool SoLeitura, IReadOnlyList<ProtocoloNaListaDto> Protocolos, IReadOnlyList<ModeloDoCatalogoDto> Modelos,
    IReadOnlyList<ModeloDoCatalogoDto> Orientacoes, string? Cria, bool CriaPeloRebanho, IReadOnlyList<AlteracaoDto> Alteracoes);

/// <summary>Uma fase com o texto.</summary>
public sealed record FaseDto(FaseProtocolo Fase, string Nome);

/// <summary>
/// Um protocolo: o título, o que vem preenchido (o mínimo e o máximo de cada semana como o produtor digita; máximo vazio
/// quando é igual ao mínimo), quantas linhas mostrar, a versão, os lotes que seguem hoje, se algum lote já usou (aí não se
/// exclui), se só consulta, o rastro, as fases, para onde voltar e hoje.
/// </summary>
public sealed record ProtocoloFormDto(string Titulo, long? Id, string? Nome, FaseProtocolo Fase, IReadOnlyList<string?> Minimo, IReadOnlyList<string?> Maximo,
    int Linhas, DateTimeOffset? Versao, Rastro? Rastro, IReadOnlyList<string> LotesHoje, bool JaUsado, bool SoConsulta, IReadOnlyList<AlteracaoDto> Historico,
    IReadOnlyList<FaseDto> Fases, string Voltar, DateOnly Hoje);
