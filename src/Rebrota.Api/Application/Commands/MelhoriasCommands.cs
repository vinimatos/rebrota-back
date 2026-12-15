using System.Text.Json.Nodes;
using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>Planeja uma melhoria: só o tipo é exigido (sem nome, fica o do tipo; a limpeza leva o nome da represa).</summary>
public sealed record NovaMelhoriaCommand(TipoMelhoria? Tipo, string? Nome, Guid? Represa, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Salva o desenho (as peças em GeoJSON) com a versão que o editor abriu: outra gravação no meio-tempo é recusada (409).</summary>
public sealed record DesenhoDaMelhoriaCommand(long Melhoria, JsonNode? Desenho, DateTimeOffset? Versao) : IRequest<BaseResult<AvisoDto>>;

/// <summary>O nome, a situação, a previsão ("2027-03"), a descrição e, na limpeza, a represa.</summary>
public sealed record SituacaoDaMelhoriaCommand(long Melhoria, string? Nome, SituacaoMelhoria? Situacao, string? Previsao, string? Descricao, Guid? Represa)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Põe um item no orçamento (com o <see cref="Envio"/>).</summary>
public sealed record ItemDaMelhoriaCommand(long Melhoria, string? Item, string? Quantidade, string? Unidade, string? ValorUnitario, Guid? Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira um item do orçamento.</summary>
public sealed record TirarItemDaMelhoriaCommand(long Melhoria, long Item) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Guarda uma foto da obra, com legenda opcional.</summary>
public sealed record FotoDaMelhoriaCommand(long Melhoria, string? Legenda, Guid? Envio, FotoEnviada? Foto) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira uma foto da obra.</summary>
public sealed record TirarFotoDaMelhoriaCommand(long Melhoria, long Foto) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Leva a obra pronta para a manutenção (vira uma estrutura).</summary>
public sealed record LevarMelhoriaCommand(long Melhoria) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Arquiva a obra ou a volta para a lista.</summary>
public sealed record ArquivarMelhoriaCommand(long Melhoria, bool Arquivar) : IRequest<BaseResult<AvisoDto>>;

/// <summary>O arquivo da planta como chegou: o tipo, o tamanho, o conteúdo (nulo quando passou do tamanho) e o nome.</summary>
public sealed record PlantaEnviada(string? Tipo, long Tamanho, byte[]? Conteudo, string? Nome);

/// <summary>Manda a planta do projeto da obra de curral para ler (troca a que valia; com o <see cref="Envio"/>).</summary>
public sealed record PlantaDaObraCommand(long Melhoria, Guid? Envio, PlantaEnviada? Arquivo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>O produtor conferiu a leitura da planta ("Está certo").</summary>
public sealed record ConferirPlantaCommand(long Melhoria) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Lê a mesma planta de novo (depois de uma falha, ou para tentar uma leitura melhor).</summary>
public sealed record LerPlantaDeNovoCommand(long Melhoria) : IRequest<BaseResult<AvisoDto>>;
